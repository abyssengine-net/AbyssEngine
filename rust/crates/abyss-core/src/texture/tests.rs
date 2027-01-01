//! A texture imported into the project's cache: what the importer makes of a source, the file it
//! writes, a preview of it; and a world reading the import in place of its source.

use std::path::{Path, PathBuf};

use bevy_asset::{AssetEvent, Assets};
use bevy_ecs::message::Messages;
use bevy_image::{CompressedImageFormats, Image, ImageAddressMode, ImageFilterMode, ImageSampler};
use bevy_render::render_resource::{TextureDimension, TextureFormat, TextureUsages};

use super::resample::{Edges, Filter, Linear, Sides};
use super::{
    ImportedFormat, PreviewChannel, fit, import, import_bytes, import_for, mip_count, pixels_of,
    preview, read, source,
};
use crate::asset::{AssetState, MaterialSpec};
use crate::error::AbyssError;
use crate::import::{
    ImportColor, ImportCompression, ImportFilter, ImportFormat, ImportGpu, ImportMipFilter,
    ImportMipmaps, ImportSettings, ImportTarget, ImportTextureType, ImportWrap,
};
use crate::surface::SurfaceMaterial;
use crate::world::{AbyssWorld, WorldSetup};

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-texture-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// Writes a PNG `width` by `height`, each texel what `texel` says of it.
fn png(path: &Path, width: u32, height: u32, texel: impl Fn(u32, u32) -> [u8; 4]) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    image::RgbaImage::from_fn(width, height, |x, y| image::Rgba(texel(x, y))).save(path).unwrap();
}

/// An image 64 by 16, its left half red and its right half blue, both half transparent; a JPEG's
/// written without its alpha, which a JPEG cannot hold.
fn halves(path: &Path) {
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    let rgba = image::RgbaImage::from_fn(64, 16, |x, _| {
        if x < 32 { image::Rgba([255, 0, 0, 128]) } else { image::Rgba([0, 0, 255, 128]) }
    });
    let is_jpeg = path.extension().is_some_and(|extension| {
        extension.eq_ignore_ascii_case("jpg") || extension.eq_ignore_ascii_case("jpeg")
    });
    if is_jpeg {
        image::DynamicImage::ImageRgba8(rgba).to_rgb8().save(path).unwrap();
    } else {
        rgba.save(path).unwrap();
    }
}

/// Whether `texel` is within `within` of `want`, each channel.
fn near(texel: &[u8], want: [u8; 4], within: u8) -> bool {
    texel.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= within)
}

/// Settings that leave a texture uncompressed, so a test of its texels reads them as they were
/// made; compression has tests of its own.
fn settings() -> ImportSettings {
    ImportSettings { compression: ImportCompression::Uncompressed as u32, ..Default::default() }
}

/// Every format a GPU might take, as a world with no renderer reads.
const EVERY_FORMAT: CompressedImageFormats = CompressedImageFormats::all();

/// Each level's bytes, from an imported file: level 0 first.
fn levels(artifact: &Path) -> Vec<Vec<u8>> {
    let bytes = std::fs::read(artifact).unwrap();
    let reader = ktx2::Reader::new(&bytes[..]).unwrap();
    reader.levels().map(|level| level.data.to_vec()).collect()
}

/// A texture is imported with every mipmap down to one texel, as four bytes a texel in sRGB; read
/// back, it is one image holding them all, a texture of its own on every upload.
#[test]
fn a_texture_is_imported_with_its_mipmaps_down_to_one_texel() {
    let root = folder("mips");
    let source = root.join("wide.png");
    png(&source, 64, 32, |x, y| [(x * 4) as u8, (y * 8) as u8, 90, 255]);

    let artifact = root.join("cache/wide.ktx2");
    let made = import(&source, &settings(), &artifact).unwrap();

    assert_eq!((made.width, made.height), (64, 32));
    assert_eq!((made.source_width, made.source_height), (64, 32));
    assert_eq!(made.levels, 7, "64, 32, 16, 8, 4, 2, 1 wide");
    assert_eq!(made.format, ImportedFormat::Rgba8Srgb as u32);

    let expected: u64 =
        (0..7).map(|level| u64::from((64u32 >> level).max(1) * (32u32 >> level).max(1) * 4)).sum();
    assert_eq!(made.bytes, expected);

    let sizes: Vec<usize> = levels(&artifact).iter().map(Vec::len).collect();
    assert_eq!(sizes, [64 * 32 * 4, 32 * 16 * 4, 16 * 8 * 4, 8 * 4 * 4, 4 * 2 * 4, 2 * 4, 4]);

    let image = read(&artifact, true, settings().image().unwrap().sampler(), EVERY_FORMAT).unwrap();
    assert_eq!(image.texture_descriptor.mip_level_count, 7);
    assert_eq!((image.width(), image.height()), (64, 32));
    assert_eq!(image.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
    assert_eq!(image.data.as_ref().unwrap().len() as u64, made.bytes);
    assert_eq!(image.texture_descriptor.usage, TextureUsages::TEXTURE_BINDING, "made again whole");

    let linear =
        read(&artifact, false, settings().image().unwrap().sampler(), EVERY_FORMAT).unwrap();
    assert_eq!(
        linear.texture_descriptor.format,
        TextureFormat::Rgba8Unorm,
        "the same bytes as numbers"
    );
}

/// The file is KTX2 as its crate reads it: the format, the writer named, each level aligned, the
/// smallest stored first.
#[test]
fn the_file_is_ktx2_with_its_writer_said() {
    let root = folder("file");
    let source = root.join("a.png");
    png(&source, 8, 8, |_, _| [10, 20, 30, 40]);
    let artifact = root.join("a.ktx2");
    import(&source, &ImportSettings { color: ImportColor::Linear as u32, ..settings() }, &artifact)
        .unwrap();

    let bytes = std::fs::read(&artifact).unwrap();
    let reader = ktx2::Reader::new(&bytes[..]).unwrap();
    let header = reader.header();
    assert_eq!(header.format, Some(ktx2::Format::R8G8B8A8_UNORM));
    assert_eq!(header.level_count, 4);
    assert_eq!(header.face_count, 1);
    assert!(header.supercompression_scheme.is_none());

    let writer: Vec<(&str, &[u8])> = reader.key_value_data().collect();
    assert!(
        writer.iter().any(|(key, value)| *key == "KTXwriter" && value.starts_with(b"Abyss Engine")),
        "{writer:?}"
    );
    assert!(!reader.dfd_blocks().is_empty(), "a data format descriptor");

    let index: Vec<u64> = (0..4)
        .map(|level| {
            let at = 80 + level * 24;
            u64::from_le_bytes(bytes[at..at + 8].try_into().unwrap())
        })
        .collect();
    assert!(index.iter().all(|offset| offset % 4 == 0), "{index:?}");
    assert!(
        index[3] < index[2] && index[2] < index[1] && index[1] < index[0],
        "smallest first: {index:?}"
    );
    assert_eq!(levels(&artifact)[0][..4], [10, 20, 30, 40], "as numbers, untouched");
}

/// An image one texel tall, a line or a single dot, is read as a 2D texture, as everything drawing
/// an image binds one: KTX2 has it 1D, which a sprite drawn with it stopped the renderer over.
#[test]
fn an_image_one_texel_tall_is_read_as_a_2d_texture() {
    let root = folder("thin");
    for (name, width, height) in [("line", 3, 1), ("dot", 1, 1), ("column", 1, 3)] {
        let source = root.join(format!("{name}.png"));
        png(&source, width, height, |_, _| [217, 195, 92, 255]);
        let artifact = root.join(format!("{name}.ktx2"));
        import(&source, &settings(), &artifact).unwrap();

        let image =
            read(&artifact, true, settings().image().unwrap().sampler(), EVERY_FORMAT).unwrap();
        assert_eq!(image.texture_descriptor.dimension, TextureDimension::D2, "{name}");
        assert_eq!((image.width(), image.height()), (width, height), "{name}");
    }
}

/// Its longest side brought down to its Max Size, its shape kept; nothing smaller than one.
#[test]
fn max_size_brings_the_longest_side_down_keeping_its_shape() {
    assert_eq!(fit(4096, 2048, 2048), (2048, 1024));
    assert_eq!(fit(2048, 4096, 1024), (512, 1024));
    assert_eq!(fit(100, 3, 32), (32, 1));
    assert_eq!(fit(30, 10, 32), (30, 10), "smaller than its Max Size is left alone");
    assert_eq!(mip_count(64, 32), 7);
    assert_eq!(mip_count(1, 1), 1);
    assert_eq!(mip_count(100, 3), 7, "down to one texel along its longer side");

    let root = folder("max");
    let source = root.join("big.png");
    png(&source, 256, 64, |x, _| if x < 128 { [255, 0, 0, 255] } else { [0, 0, 255, 255] });
    let made =
        import(&source, &ImportSettings { max_size: 32, ..settings() }, &root.join("big.ktx2"))
            .unwrap();

    assert_eq!((made.width, made.height), (32, 8));
    assert_eq!((made.source_width, made.source_height), (256, 64));
    assert_eq!(made.levels, 6);

    let top = &levels(&root.join("big.ktx2"))[0];
    assert_eq!(&top[..4], &[255, 0, 0, 255], "the left still red");
    assert_eq!(&top[(31 * 4)..(32 * 4)], &[0, 0, 255, 255], "the right still blue");
}

/// Mipmaps off is the texture alone, one level.
#[test]
fn mipmaps_off_is_one_level() {
    let root = folder("one");
    let source = root.join("ui.png");
    png(&source, 16, 16, |_, _| [1, 2, 3, 4]);
    let made = import(
        &source,
        &ImportSettings { mipmaps: ImportMipmaps::Off as u32, ..settings() },
        &root.join("ui.ktx2"),
    )
    .unwrap();

    assert_eq!(made.levels, 1);
    assert_eq!(made.bytes, 16 * 16 * 4);
    assert_eq!(levels(&root.join("ui.ktx2")).len(), 1);
}

/// A single channel is its red alone, a byte a texel, read as numbers: a quarter of the memory, and
/// a preview of it gray, or as what its one channel holds.
#[test]
fn a_single_channel_is_its_red_a_byte_a_texel() {
    let root = folder("single");
    let source = root.join("mask.png");
    png(&source, 8, 4, |_, _| [200, 50, 10, 128]);
    let artifact = root.join("mask.ktx2");

    let single =
        ImportSettings { texture_type: ImportTextureType::SingleChannel as u32, ..settings() };
    let made = import(&source, &single, &artifact).unwrap();

    assert_eq!(made.format, ImportedFormat::R8 as u32);
    assert_eq!(made.bytes, 8 * 4 + 4 * 2 + 2 + 1);
    assert_eq!(levels(&artifact)[0], [200; 32], "its red, untouched by any color rule");

    let image = read(&artifact, false, single.image().unwrap().sampler(), EVERY_FORMAT).unwrap();
    assert_eq!(image.texture_descriptor.format, TextureFormat::R8Unorm);
    assert_eq!(image.texture_descriptor.mip_level_count, 4);

    assert_eq!(
        &preview(&artifact, 0, 0, PreviewChannel::Rgb, 8).unwrap().pixels[..4],
        &[200, 200, 200, 255]
    );
    assert_eq!(
        &preview(&artifact, 0, 0, PreviewChannel::Green, 8).unwrap().pixels[..4],
        &[0, 0, 0, 255]
    );
    assert_eq!(
        &preview(&artifact, 0, 0, PreviewChannel::Alpha, 8).unwrap().pixels[..4],
        &[255, 255, 255, 255]
    );
}

/// A normal map is numbers whatever its color setting says: averaged as numbers, and read as them.
#[test]
fn a_normal_map_is_numbers_whatever_its_color_says() {
    let root = folder("normal");
    let source = root.join("bumps.png");
    png(&source, 2, 2, |x, y| if (x + y) % 2 == 0 { [0, 0, 0, 255] } else { [255, 255, 255, 255] });

    let normal = ImportSettings {
        texture_type: ImportTextureType::NormalMap as u32,
        color: ImportColor::Srgb as u32,
        ..settings()
    };
    assert!(!normal.image().unwrap().srgb());
    let made = import(&source, &normal, &root.join("bumps.ktx2")).unwrap();

    assert_eq!(made.format, ImportedFormat::Rgba8 as u32);
    assert_eq!(levels(&root.join("bumps.ktx2"))[1], [128, 128, 128, 255]);

    let sprite = ImportSettings { texture_type: ImportTextureType::Sprite as u32, ..settings() };
    assert!(sprite.image().unwrap().srgb(), "a sprite is color");
}

/// A mipmap of color is an average of light: black and white make the gray that is half as
/// bright, 188 in sRGB, not 128; a texture of numbers averages its numbers.
#[test]
fn a_mipmap_of_color_averages_light_not_numbers() {
    let root = folder("light");
    let source = root.join("checker.png");
    png(&source, 2, 2, |x, y| if (x + y) % 2 == 0 { [0, 0, 0, 255] } else { [255, 255, 255, 255] });

    import(&source, &settings(), &root.join("color.ktx2")).unwrap();
    assert_eq!(levels(&root.join("color.ktx2"))[1], [188, 188, 188, 255]);

    import(
        &source,
        &ImportSettings { color: ImportColor::Linear as u32, ..settings() },
        &root.join("numbers.ktx2"),
    )
    .unwrap();
    assert_eq!(levels(&root.join("numbers.ktx2"))[1], [128, 128, 128, 255]);

    // One gray all over is that gray at every level: made linear on the way in and back on the way
    // out, not encoded twice - which black and white alone could not tell.
    let flat = root.join("gray.png");
    png(&flat, 4, 4, |_, _| [128, 128, 128, 255]);
    import(&flat, &settings(), &root.join("gray.ktx2")).unwrap();
    for level in levels(&root.join("gray.ktx2")) {
        assert!(
            level.as_chunks::<4>().0.iter().all(|texel| *texel == [128, 128, 128, 255]),
            "{level:?}"
        );
    }
}

/// A cut-out's clear texels take the color of what shows nearest them - green beside the green,
/// blue nearer the blue - never the white they were saved with, their alpha kept and what shows
/// untouched; a texture of numbers keeps its clear texels as they were.
#[test]
fn a_cut_out_s_clear_texels_take_the_color_beside_them() {
    let root = folder("cut-out");
    let source = root.join("leaves.png");
    png(&source, 8, 4, |x, _| match x {
        0..3 => [0, 200, 0, 255],
        6.. => [0, 0, 200, 255],
        _ => [255, 255, 255, 0],
    });
    let one = ImportSettings { mipmaps: ImportMipmaps::Off as u32, ..settings() };

    import(&source, &one, &root.join("color.ktx2")).unwrap();
    let color = &levels(&root.join("color.ktx2"))[0];
    let texel =
        |level: &[u8], x: usize, y: usize| level[(y * 8 + x) * 4..(y * 8 + x) * 4 + 4].to_vec();
    for y in 0..4 {
        assert_eq!(texel(color, 0, y), [0, 200, 0, 255], "what shows is untouched");
        assert_eq!(texel(color, 3, y), [0, 200, 0, 0], "beside the green");
        assert_eq!(texel(color, 4, y), [0, 0, 200, 0], "nearer the blue");
        assert_eq!(texel(color, 5, y), [0, 0, 200, 0], "beside the blue");
    }

    import(
        &source,
        &ImportSettings { color: ImportColor::Linear as u32, ..one },
        &root.join("numbers.ktx2"),
    )
    .unwrap();
    assert_eq!(texel(&levels(&root.join("numbers.ktx2"))[0], 4, 0), [255, 255, 255, 0]);
}

/// A cut-out's clear texels are filled however far they are from what shows, and an image with
/// nothing that shows is left as it is.
#[test]
fn a_cut_out_is_filled_however_far_from_what_shows() {
    let mut image = Linear {
        width: 37,
        height: 5,
        data: (0..37 * 5)
            .flat_map(|at| if at == 0 { [0.5, 0.25, 0.0, 1.0] } else { [1.0, 1.0, 1.0, 0.0] })
            .collect(),
    };
    image.fill_clear();
    assert!(image.data.as_chunks::<4>().0.iter().all(|texel| texel[..3] == [0.5, 0.25, 0.0]));
    assert!(image.data.as_chunks::<4>().0.iter().skip(1).all(|texel| texel[3] == 0.0));

    let mut none = Linear { width: 3, height: 3, data: [1.0, 1.0, 1.0, 0.0].repeat(9) };
    none.fill_clear();
    assert_eq!(none.data, [1.0, 1.0, 1.0, 0.0].repeat(9));
}

/// A cut-out's mipmap weighs each texel's color by how much of it shows: red that shows whole and
/// blue a fifth of which shows make a red with a sixth of blue in its light, showing three tenths.
#[test]
fn a_cut_out_s_mipmaps_weigh_color_by_how_much_shows() {
    let root = folder("cut-out-mips");
    let source = root.join("edge.png");
    png(&source, 2, 2, |x, y| match (x, y) {
        (0, 0) => [255, 0, 0, 255],
        (1, 0) => [0, 0, 255, 51],
        _ => [255, 255, 255, 0],
    });

    import(&source, &settings(), &root.join("edge.ktx2")).unwrap();
    let smaller = &levels(&root.join("edge.ktx2"))[1];
    assert!(near(smaller, [235, 0, 113, 77], 1), "{smaller:?}");
}

/// The box filter averages each two by two, exactly.
#[test]
fn the_box_filter_averages_each_two_by_two() {
    let values = [0.0, 0.2, 0.4, 0.6, 0.1, 0.3, 0.5, 0.7, 1.0, 1.0, 0.0, 0.0, 0.5, 0.5, 0.0, 1.0];
    let image = Linear {
        width: 4,
        height: 4,
        data: values.iter().flat_map(|&value| [value, value, value, 1.0]).collect(),
    };

    let half = image.resize(2, 2, Filter::Box, Sides::all(Edges::Clamp));
    let red: Vec<f32> = half.data.as_chunks::<4>().0.iter().map(|texel| texel[0]).collect();
    let expected = [0.15, 0.55, 0.75, 0.25];

    for (got, want) in red.iter().zip(expected) {
        assert!((got - want).abs() < 1e-5, "{red:?}");
    }
}

/// The filters as NVIDIA Texture Tools defines them: the box one over its half texel, the Kaiser
/// one interpolating - one at its center, nothing at each whole texel - and gone three texels out,
/// Mitchell's cubic with B and C a third each; and each keeps a flat image flat.
#[test]
fn the_filters_are_nvidia_texture_tools_own() {
    assert_eq!(Filter::Box.evaluate(0.5), 1.0);
    assert_eq!(Filter::Box.evaluate(0.51), 0.0);

    assert!((Filter::Kaiser.evaluate(0.0) - 1.0).abs() < 1e-6);
    assert!(Filter::Kaiser.evaluate(1.0).abs() < 1e-6);
    assert!(Filter::Kaiser.evaluate(2.0).abs() < 1e-6);
    assert_eq!(Filter::Kaiser.evaluate(3.01), 0.0);
    assert!(Filter::Kaiser.evaluate(1.5) < 0.0, "a negative lobe, which is what sharpens");

    assert!((Filter::Mitchell.evaluate(0.0) - 8.0 / 9.0).abs() < 1e-6);
    assert!((Filter::Mitchell.evaluate(1.0) - 1.0 / 18.0).abs() < 1e-6);
    assert_eq!(Filter::Mitchell.evaluate(2.0), 0.0);

    let flat = Linear { width: 16, height: 16, data: [0.25, 0.5, 0.75, 1.0].repeat(256) };
    for filter in [Filter::Box, Filter::Kaiser, Filter::Mitchell] {
        let smaller = flat.resize(5, 3, filter, Sides::all(Edges::Repeat));
        assert!(
            smaller.data.as_chunks::<4>().0.iter().all(|texel| texel
                .iter()
                .zip([0.25, 0.5, 0.75, 1.0])
                .all(|(a, b)| (a - b).abs() < 1e-4)),
            "{filter:?} kept it flat: {:?}",
            &smaller.data[..4]
        );
    }
}

/// A tiling texture's mipmaps wrap at its edges as it does: a white column on the left reaches
/// the right edge of a smaller level under a wide filter, and does not when the texture clamps.
#[test]
fn a_tiling_texture_s_mipmaps_wrap_at_its_edges() {
    let root = folder("wrap");
    let source = root.join("stripe.png");
    png(&source, 16, 16, |x, _| if x == 0 { [255, 255, 255, 255] } else { [0, 0, 0, 255] });

    let kaiser = |wrap: ImportWrap, name: &str| {
        let artifact = root.join(name);
        let wanted = ImportSettings {
            color: ImportColor::Linear as u32,
            wrap: wrap as u32,
            mip_filter: ImportMipFilter::Kaiser as u32,
            ..settings()
        };
        import(&source, &wanted, &artifact).unwrap();
        let level = levels(&artifact)[1].clone();
        level[7 * 4] // the right-most texel of the first row of 8
    };

    assert!(kaiser(ImportWrap::Repeat, "repeat.ktx2") > 0, "the left edge reached round");
    assert_eq!(kaiser(ImportWrap::Clamp, "clamp.ktx2"), 0, "the right edge's own black");
}

/// Each direction's mipmaps wrap as it does: a white top row reaches the bottom of a smaller level
/// only where the texture repeats down, and a white left column its right edge only where it
/// repeats across.
#[test]
fn a_texture_s_mipmaps_wrap_each_way_as_it_does() {
    let root = folder("wrap-v");
    let source = root.join("corner.png");
    png(
        &source,
        16,
        16,
        |x, y| {
            if x == 0 || y == 0 { [255, 255, 255, 255] } else { [0, 0, 0, 255] }
        },
    );

    // The right-most texel of the middle row, and the bottom-most of the middle column, of the
    // level of 8 by 8: each far enough from the other white line for a filter not to reach it.
    let kaiser = |wrap: ImportWrap, wrap_v: ImportWrap, name: &str| {
        let artifact = root.join(name);
        let wanted = ImportSettings {
            color: ImportColor::Linear as u32,
            wrap: wrap as u32,
            wrap_v: wrap_v as u32,
            mip_filter: ImportMipFilter::Kaiser as u32,
            ..settings()
        };
        import(&source, &wanted, &artifact).unwrap();
        let level = levels(&artifact)[1].clone();
        (level[(3 * 8 + 7) * 4], level[(7 * 8 + 3) * 4])
    };

    let (right, bottom) = kaiser(ImportWrap::Clamp, ImportWrap::Repeat, "down.ktx2");
    assert_eq!(right, 0, "clamped across: the right edge's own black");
    assert!(bottom > 0, "repeated down: the top row reached round");

    let (right, bottom) = kaiser(ImportWrap::Repeat, ImportWrap::Clamp, "across.ktx2");
    assert!(right > 0, "repeated across: the left column reached round");
    assert_eq!(bottom, 0, "clamped down: the bottom edge's own black");
}

/// What cannot be imported is refused, naming the file and why; settings this build does not name
/// are refused before anything is read.
#[test]
fn what_cannot_be_imported_is_refused_by_name() {
    let root = folder("refused");

    let Err(AbyssError::InvalidImage(why)) =
        import(&root.join("none.png"), &settings(), &root.join("none.ktx2"))
    else {
        panic!("a file that is not there is refused");
    };
    assert!(why.contains("none.png") && why.contains("could not be imported"), "{why}");

    std::fs::write(root.join("broken.png"), b"not a picture").unwrap();
    let Err(AbyssError::InvalidImage(why)) =
        import(&root.join("broken.png"), &settings(), &root.join("broken.ktx2"))
    else {
        panic!("a file that is no picture is refused");
    };
    assert!(why.contains("broken.png"), "{why}");
    assert!(!root.join("broken.ktx2").exists(), "nothing written for it");

    assert!(matches!(
        import(
            &root.join("none.png"),
            &ImportSettings { max_size: 100, ..settings() },
            &root.join("x.ktx2")
        ),
        Err(AbyssError::InvalidImportSettings(_))
    ));
}

/// An import replaces the file it is written over, whole, and leaves nothing half-written beside it.
#[test]
fn an_import_is_written_whole() {
    let root = folder("whole");
    let source = root.join("a.png");
    let artifact = root.join("cache/a/a.ktx2");

    png(&source, 4, 4, |_, _| [255, 0, 0, 255]);
    import(&source, &settings(), &artifact).unwrap();
    png(&source, 8, 8, |_, _| [0, 255, 0, 255]);
    let made = import(&source, &settings(), &artifact).unwrap();

    assert_eq!(made.width, 8);
    assert_eq!(levels(&artifact)[0][..4], [0, 255, 0, 255]);
    let beside: Vec<_> = std::fs::read_dir(root.join("cache/a"))
        .unwrap()
        .map(|entry| entry.unwrap().file_name())
        .collect();
    assert_eq!(beside, ["a.ktx2"]);
}

/// A preview is one level, one channel or all three, opaque, averaged down to fit: a level
/// smaller than that is left its size.
#[test]
fn a_preview_shows_one_level_and_one_channel() {
    let root = folder("preview");
    let source = root.join("a.png");
    png(&source, 64, 32, |x, _| [200, 100, if x < 32 { 0 } else { 250 }, 50]);
    let artifact = root.join("a.ktx2");
    import(&source, &ImportSettings { color: ImportColor::Linear as u32, ..settings() }, &artifact)
        .unwrap();

    let fitted = preview(&artifact, 0, 0, PreviewChannel::Rgb, 16).unwrap();
    assert_eq!((fitted.width, fitted.height), (16, 8));
    assert_eq!(&fitted.pixels[..4], &[200, 100, 0, 255], "opaque");
    assert_eq!(&fitted.pixels[15 * 4..16 * 4], &[200, 100, 250, 255]);

    // A level smaller than the preview is drawn texel by texel, each a square of pixels.
    let small = preview(&artifact, 3, 0, PreviewChannel::Red, 256).unwrap();
    assert_eq!((small.width, small.height), (256, 128), "8 by 4, each texel 32 pixels square");
    assert_eq!(&small.pixels[..4], &[200, 200, 200, 255]);
    let texel = |x: usize, y: usize| &small.pixels[(y * 256 + x) * 4..(y * 256 + x) * 4 + 4];
    assert_eq!(texel(31, 31), texel(0, 0), "one texel");
    let tiny = preview(&artifact, 6, 0, PreviewChannel::Rgb, 256).unwrap();
    assert_eq!((tiny.width, tiny.height), (256, 256), "the one texel left, the whole preview");

    let alpha = preview(&artifact, 0, 0, PreviewChannel::Alpha, 64).unwrap();
    assert_eq!(&alpha.pixels[..4], &[50, 50, 50, 255]);

    let Err(AbyssError::InvalidImage(why)) = preview(&artifact, 7, 0, PreviewChannel::Rgb, 64)
    else {
        panic!("a level it does not have is refused");
    };
    assert!(why.contains("no mipmap 7"), "{why}");
    assert!(preview(&artifact, 0, 0, PreviewChannel::Rgb, 0).is_err());
    assert!(PreviewChannel::from_u32(5).is_err());
    assert_eq!(PreviewChannel::from_u32(4).unwrap(), PreviewChannel::Alpha);
}

/// The format an import of `texel` all over takes, as `wanted` says.
fn format_of(name: &str, texel: [u8; 4], wanted: ImportSettings) -> ImportedFormat {
    format_for(name, texel, wanted, ImportTarget::DESKTOP)
}

/// The format an import of `texel` all over takes for `target`, as `wanted` says.
fn format_for(
    name: &str,
    texel: [u8; 4],
    wanted: ImportSettings,
    target: ImportTarget,
) -> ImportedFormat {
    let root = folder(name);
    let source = root.join("a.png");
    png(&source, 8, 8, |_, _| texel);
    let made = import_for(&source, &wanted, &target, &root.join("a.ktx2")).unwrap();
    [
        ImportedFormat::Rgba8Srgb,
        ImportedFormat::Rgba8,
        ImportedFormat::R8,
        ImportedFormat::Bc1Srgb,
        ImportedFormat::Bc1,
        ImportedFormat::Bc3Srgb,
        ImportedFormat::Bc3,
        ImportedFormat::Bc4,
        ImportedFormat::Bc5,
        ImportedFormat::Bc7Srgb,
        ImportedFormat::Bc7,
        ImportedFormat::Astc4x4Srgb,
        ImportedFormat::Astc4x4,
        ImportedFormat::Astc5x5Srgb,
        ImportedFormat::Astc5x5,
        ImportedFormat::Astc6x6Srgb,
        ImportedFormat::Astc6x6,
        ImportedFormat::Astc8x8Srgb,
        ImportedFormat::Astc8x8,
    ]
    .into_iter()
    .find(|format| *format as u32 == made.format)
    .unwrap()
}

/// A phone's GPU, the format its platform's settings name.
fn phone(format: ImportFormat) -> ImportTarget {
    ImportTarget { gpu: ImportGpu::Mobile as u32, format: format as u32 }
}

/// Imported for a phone, a texture is ASTC, alpha or none: 6x6 at normal quality, 8x8 at low, 4x4 at
/// high; 4x4 at normal for a normal map, a sprite and a texture drawn by its nearest texel, whose
/// sizes are kept; sRGB as its color is; the block its platform's Format names over its
/// Compression's; and uncompressed as for a desktop. A desktop's target is the desktop's formats.
#[test]
fn a_texture_for_a_phone_takes_the_astc_block_its_settings_pick() {
    let opaque = [200, 100, 50, 255];
    let seen_through = [200, 100, 50, 128];
    let automatic = phone(ImportFormat::Automatic);
    let said = |compression: ImportCompression, texture_type: ImportTextureType| ImportSettings {
        compression: compression as u32,
        texture_type: texture_type as u32,
        ..ImportSettings::default()
    };
    let default = ImportSettings::default();
    let low = said(ImportCompression::LowQuality, ImportTextureType::Default);
    let high = said(ImportCompression::HighQuality, ImportTextureType::Default);

    for (name, texel, wanted, target, made) in [
        ("astc-color", opaque, default, automatic, ImportedFormat::Astc6x6Srgb),
        ("astc-alpha", seen_through, default, automatic, ImportedFormat::Astc6x6Srgb),
        (
            "astc-numbers",
            opaque,
            ImportSettings { color: ImportColor::Linear as u32, ..default },
            automatic,
            ImportedFormat::Astc6x6,
        ),
        ("astc-low", opaque, low, automatic, ImportedFormat::Astc8x8Srgb),
        ("astc-high", seen_through, high, automatic, ImportedFormat::Astc4x4Srgb),
        (
            "astc-normal",
            opaque,
            said(ImportCompression::Default, ImportTextureType::NormalMap),
            automatic,
            ImportedFormat::Astc4x4,
        ),
        (
            "astc-normal-low",
            opaque,
            said(ImportCompression::LowQuality, ImportTextureType::NormalMap),
            automatic,
            ImportedFormat::Astc8x8,
        ),
        (
            "astc-sprite",
            seen_through,
            said(ImportCompression::Default, ImportTextureType::Sprite),
            automatic,
            ImportedFormat::Astc4x4Srgb,
        ),
        (
            "astc-point",
            opaque,
            ImportSettings { filter: ImportFilter::Point as u32, ..default },
            automatic,
            ImportedFormat::Astc4x4Srgb,
        ),
        (
            "astc-single",
            opaque,
            said(ImportCompression::Default, ImportTextureType::SingleChannel),
            automatic,
            ImportedFormat::Astc6x6,
        ),
        ("astc-5x5", opaque, high, phone(ImportFormat::Astc5x5), ImportedFormat::Astc5x5Srgb),
        ("astc-8x8", opaque, default, phone(ImportFormat::Astc8x8), ImportedFormat::Astc8x8Srgb),
        (
            "astc-none",
            opaque,
            said(ImportCompression::Uncompressed, ImportTextureType::Default),
            phone(ImportFormat::Astc4x4),
            ImportedFormat::Rgba8Srgb,
        ),
        ("astc-desktop", opaque, default, ImportTarget::DESKTOP, ImportedFormat::Bc1Srgb),
    ] {
        assert_eq!(format_for(name, texel, wanted, target), made, "{name}");
    }

    let root = folder("astc-unknown");
    let source = root.join("a.png");
    png(&source, 8, 8, |_, _| opaque);
    for unknown in [ImportTarget { gpu: 2, format: 0 }, ImportTarget { gpu: 1, format: 9 }] {
        let refused = import_for(&source, &default, &unknown, &root.join("a.ktx2"));
        assert!(matches!(refused, Err(AbyssError::InvalidImportSettings(_))), "{unknown:?}");
    }
}

/// A phone's import is whole blocks of its own: each side grown to a multiple of its block, or cut
/// to the one before where growing would pass its Max Size; every level a whole number of sixteen
/// bytes blocks, the smallest one block; and read back as the GPU's ASTC, as a phone's game reads
/// it, and decoded into texels for a GPU without it.
#[test]
fn a_texture_for_a_phone_is_whole_blocks_of_its_own() {
    let root = folder("astc-blocks");
    let source = root.join("square.png");
    png(&source, 64, 64, |x, y| [(x * 4) as u8, (y * 4) as u8, 90, 255]);
    let normal = phone(ImportFormat::Automatic);

    let artifact = root.join("grown.ktx2");
    let made = import_for(&source, &ImportSettings::default(), &normal, &artifact).unwrap();
    assert_eq!((made.width, made.height, made.levels), (66, 66, 7), "66, 33, 16, 8, 4, 2, 1");
    // 11 by 11 blocks, 6 by 6, 3 by 3, 2 by 2, then one each.
    let sizes: Vec<usize> = levels(&artifact).iter().map(Vec::len).collect();
    assert_eq!(sizes, [121 * 16, 36 * 16, 9 * 16, 4 * 16, 16, 16, 16]);
    assert_eq!(made.bytes, sizes.iter().sum::<usize>() as u64);

    let capped = ImportSettings { max_size: 64, ..ImportSettings::default() };
    let cut = import_for(&source, &capped, &normal, &root.join("cut.ktx2")).unwrap();
    assert_eq!((cut.width, cut.height), (60, 60), "66 would pass its Max Size of 64");

    let odd = root.join("odd.png");
    png(&odd, 30, 10, |x, _| [(x * 8) as u8, 60, 90, 255]);
    let low = ImportSettings {
        compression: ImportCompression::LowQuality as u32,
        ..ImportSettings::default()
    };
    let eights = import_for(&odd, &low, &normal, &root.join("eights.ktx2")).unwrap();
    assert_eq!((eights.width, eights.height), (32, 16));

    let wanted = ImportSettings::default().image().unwrap();
    let image = read(&artifact, true, wanted.sampler(), CompressedImageFormats::ASTC_LDR).unwrap();
    assert_eq!(
        image.texture_descriptor.format,
        TextureFormat::Astc {
            block: bevy_render::render_resource::AstcBlock::B6x6,
            channel: bevy_render::render_resource::AstcChannel::UnormSrgb,
        }
    );
    assert_eq!(image.texture_descriptor.mip_level_count, 7);

    // A GPU without ASTC is given its texels, every level, the first as the blocks decode.
    let decoded = read(&artifact, true, wanted.sampler(), CompressedImageFormats::BC).unwrap();
    assert_eq!(decoded.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
    assert_eq!(decoded.texture_descriptor.mip_level_count, 7);
    assert_eq!((decoded.width(), decoded.height()), (66, 66));
    let texels: usize = [66, 33, 16, 8, 4, 2, 1].iter().map(|side| side * side * 4).sum();
    assert_eq!(decoded.data.as_ref().map(Vec::len), Some(texels));
    assert_eq!(pixels_of(&decoded), pixels_of(&image));
}

/// What a phone's import is read back as - its preview, its pixels and its alpha, a game on a phone
/// reading them too - is what was imported, near enough: each block size's, a see-through texel's
/// alpha kept, a single channel gray. And the blocks decode, a band at a time, as ARM's own
/// decoder decodes them, the one a GPU's is made to.
#[test]
fn a_phone_s_import_is_read_back_as_it_draws() {
    use bevy_image::ImageSamplerDescriptor;

    let root = folder("astc-read");
    let source = root.join("a.png");
    let painted = |x: u32, y: u32| [100 + x as u8, 80 + y as u8, 60, if x < 8 { 255 } else { 0 }];
    png(&source, 16, 12, painted);
    let only_its_own = |compression: ImportCompression, format: ImportFormat| {
        let settings = ImportSettings {
            compression: compression as u32,
            mipmaps: ImportMipmaps::Off as u32,
            ..ImportSettings::default()
        };
        let artifact = root.join(format!("{compression:?}-{format:?}.ktx2"));
        import_for(&source, &settings, &phone(format), &artifact).unwrap();
        artifact
    };

    for format in [ImportFormat::Astc4x4, ImportFormat::Astc5x5, ImportFormat::Astc8x8] {
        let artifact = only_its_own(ImportCompression::Default, format);
        let image = read(&artifact, true, ImageSamplerDescriptor::default(), EVERY_FORMAT).unwrap();
        let (width, height, pixels) = super::pixels_of(&image).unwrap();
        let (_, _, alpha) = super::alpha_of(&image).unwrap();
        assert_eq!(pixels.len(), width as usize * height as usize * 4, "{format:?}");
        for (at, texel) in pixels.as_chunks::<4>().0.iter().enumerate() {
            // Where it was painted: 5x5's import is 20 by 15, the others' 16 by 12 and 16 by 16.
            let (x, y) = ((at as u32) % width * 16 / width, (at as u32) / width * 12 / height);
            // A block across the edge into the clear half, eight wide, keeps less of it.
            let within = if format == ImportFormat::Astc8x8 { 24 } else { 12 };
            let wanted = painted(x, y);
            if x < 6 {
                assert!(near(texel, wanted, within), "{format:?} ({x}, {y}): {texel:?}");
            }
            if x >= 10 {
                assert!(texel[3] <= 16, "{format:?} ({x}, {y}): {texel:?}");
            }
            assert_eq!(alpha[at], texel[3]);
        }

        let shown = preview(&artifact, 0, 0, PreviewChannel::Rgb, width.max(height)).unwrap();
        assert_eq!((shown.width, shown.height), (width, height), "{format:?}");
        assert!(
            near(&shown.pixels[..4], painted(0, 0), 12),
            "{format:?}: {:?}",
            &shown.pixels[..4]
        );
    }

    let single = root.join("single.png");
    png(&single, 12, 12, |x, _| [(x * 20) as u8, 255, 0, 255]);
    let gray = ImportSettings {
        texture_type: ImportTextureType::SingleChannel as u32,
        mipmaps: ImportMipmaps::Off as u32,
        ..ImportSettings::default()
    };
    let artifact = root.join("single.ktx2");
    import_for(&single, &gray, &phone(ImportFormat::Automatic), &artifact).unwrap();
    let shown = preview(&artifact, 0, 0, PreviewChannel::Rgb, 12).unwrap();
    for texel in shown.pixels.as_chunks::<4>().0 {
        assert!(texel[0].abs_diff(texel[1]) <= 2 && texel[0].abs_diff(texel[2]) <= 2, "{texel:?}");
    }

    // Numbers, which astc-decode and astcenc both decode as ASTC's LDR profile does.
    let numbers = ImportSettings {
        color: ImportColor::Linear as u32,
        mipmaps: ImportMipmaps::Off as u32,
        ..ImportSettings::default()
    };
    let busy = root.join("busy.png");
    png(&busy, 24, 18, |x, y| [(x * 11) as u8, (y * 13) as u8, ((x ^ y) * 9) as u8, 255 - x as u8]);
    let artifact = root.join("busy.ktx2");
    import_for(&busy, &numbers, &phone(ImportFormat::Astc6x6), &artifact).unwrap();
    let blocks = levels(&artifact).remove(0);
    let arm = abyss_astcenc::decode(&blocks, 6, 6, false, 24, 18).unwrap();
    for rows in [0..18, 0..7, 5..13, 17..18] {
        let ours = ImportedFormat::Astc6x6.decode_rows(&blocks, 24, rows.clone());
        let theirs = &arm[rows.start as usize * 24 * 4..rows.end as usize * 24 * 4];
        assert_eq!(ours.len() * 4, theirs.len(), "{rows:?}");
        for (ours, theirs) in ours.iter().zip(theirs.as_chunks::<4>().0) {
            assert!(near(ours, *theirs, 1), "{rows:?}: {ours:?} and ARM's {theirs:?}");
        }
    }
}

/// A texture nobody configured is compressed at normal quality: BC1 opaque, BC3 with any alpha at
/// all; BC7 at high quality, BC5 for a normal map, BC4 for a single channel, each sRGB as its
/// color is; low quality the formats normal quality takes, and none the texels as they were.
#[test]
fn a_texture_is_compressed_in_the_format_its_kind_takes() {
    let opaque = [200, 100, 50, 255];
    let seen_through = [200, 100, 50, 254];
    let said = |compression: ImportCompression, texture_type: ImportTextureType| ImportSettings {
        compression: compression as u32,
        texture_type: texture_type as u32,
        ..ImportSettings::default()
    };

    assert_eq!(format_of("bc1", opaque, ImportSettings::default()), ImportedFormat::Bc1Srgb);
    assert_eq!(format_of("bc3", seen_through, ImportSettings::default()), ImportedFormat::Bc3Srgb);
    assert_eq!(
        format_of(
            "bc1-numbers",
            opaque,
            ImportSettings { color: ImportColor::Linear as u32, ..ImportSettings::default() }
        ),
        ImportedFormat::Bc1
    );

    let high = said(ImportCompression::HighQuality, ImportTextureType::Default);
    assert_eq!(format_of("bc7", opaque, high), ImportedFormat::Bc7Srgb);
    assert_eq!(format_of("bc7-alpha", seen_through, high), ImportedFormat::Bc7Srgb);
    assert_eq!(
        format_of(
            "bc5",
            opaque,
            said(ImportCompression::HighQuality, ImportTextureType::NormalMap)
        ),
        ImportedFormat::Bc5
    );
    assert_eq!(
        format_of(
            "bc4",
            opaque,
            said(ImportCompression::Default, ImportTextureType::SingleChannel)
        ),
        ImportedFormat::Bc4
    );
    assert_eq!(
        format_of(
            "sprite",
            seen_through,
            said(ImportCompression::Default, ImportTextureType::Sprite)
        ),
        ImportedFormat::Bc3Srgb
    );
    assert_eq!(
        format_of("low", opaque, said(ImportCompression::LowQuality, ImportTextureType::Default)),
        ImportedFormat::Bc1Srgb
    );
    assert_eq!(
        format_of(
            "none",
            opaque,
            said(ImportCompression::Uncompressed, ImportTextureType::Default)
        ),
        ImportedFormat::Rgba8Srgb
    );
}

/// A compressed texture is whole blocks: its sides brought up to a multiple of four, every level
/// a whole number of blocks, the smallest a block each; and the GPU's format when read.
#[test]
fn a_compressed_texture_is_whole_blocks() {
    let root = folder("blocks");
    let source = root.join("odd.png");
    png(&source, 30, 10, |x, _| [(x * 8) as u8, 60, 90, 255]);

    let artifact = root.join("odd.ktx2");
    let made = import(&source, &ImportSettings::default(), &artifact).unwrap();
    assert_eq!((made.width, made.height), (32, 12));
    assert_eq!((made.source_width, made.source_height), (30, 10));
    assert_eq!(made.levels, 6, "32, 16, 8, 4, 2, 1 wide");

    // 8 by 3 blocks, 4 by 2, 2 by 1, then one each, eight bytes a block.
    let sizes: Vec<usize> = levels(&artifact).iter().map(Vec::len).collect();
    assert_eq!(sizes, [8 * 3 * 8, 4 * 2 * 8, 2 * 8, 8, 8, 8]);
    assert_eq!(made.bytes, sizes.iter().sum::<usize>() as u64);

    let uncompressed = import(&source, &settings(), &root.join("as-is.ktx2")).unwrap();
    assert_eq!((uncompressed.width, uncompressed.height), (30, 10), "texels need no blocks");

    let wanted = ImportSettings::default().image().unwrap();
    let image = read(&artifact, true, wanted.sampler(), EVERY_FORMAT).unwrap();
    assert_eq!(image.texture_descriptor.format, TextureFormat::Bc1RgbaUnormSrgb);
    assert_eq!(image.texture_descriptor.mip_level_count, 6);
    assert_eq!((image.width(), image.height()), (32, 12));

    // A GPU without BC, a phone's browser's, is given the texels of every level.
    let decoded = read(&artifact, true, wanted.sampler(), CompressedImageFormats::NONE).unwrap();
    assert_eq!(decoded.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
    assert_eq!(decoded.texture_descriptor.mip_level_count, 6);
    let levels = [(32, 12), (16, 6), (8, 3), (4, 1), (2, 1), (1, 1)];
    let texels: usize = levels.iter().map(|(wide, tall)| wide * tall * 4).sum();
    assert_eq!(decoded.data.as_ref().map(Vec::len), Some(texels));
    assert_eq!(pixels_of(&decoded), pixels_of(&image));
}

/// A single channel's blocks and a normal map's, decoded for a GPU without BC, keep the channels
/// they hold, one and two, so a shader reads them as it reads the blocks: the normal map's Z still
/// made from its X and Y.
#[test]
fn a_single_channel_and_a_normal_map_decode_to_their_own_channels() {
    let root = folder("decoded-channels");
    let wanted = ImportSettings::default().image().unwrap();

    let gray = root.join("gray.png");
    png(&gray, 16, 16, |_, _| [200, 200, 200, 255]);
    let single = ImportSettings {
        texture_type: ImportTextureType::SingleChannel as u32,
        ..ImportSettings::default()
    };
    import(&gray, &single, &root.join("bc4.ktx2")).unwrap();
    let blocks = read(&root.join("bc4.ktx2"), false, wanted.sampler(), EVERY_FORMAT).unwrap();
    let one = read(&root.join("bc4.ktx2"), false, wanted.sampler(), CompressedImageFormats::NONE)
        .unwrap();
    assert_eq!(one.texture_descriptor.format, TextureFormat::R8Unorm);
    let (_, _, decoded) = pixels_of(&blocks).unwrap();
    assert_eq!(
        one.data.as_ref().unwrap()[..16 * 16],
        decoded.iter().step_by(4).copied().collect::<Vec<_>>()[..]
    );

    let leaning = root.join("normal.png");
    png(&leaning, 16, 16, |_, _| [200, 60, 0, 255]);
    let normal = ImportSettings {
        texture_type: ImportTextureType::NormalMap as u32,
        ..ImportSettings::default()
    };
    import(&leaning, &normal, &root.join("bc5.ktx2")).unwrap();
    let two = read(&root.join("bc5.ktx2"), false, wanted.sampler(), CompressedImageFormats::NONE)
        .unwrap();
    assert_eq!(two.texture_descriptor.format, TextureFormat::Rg8Unorm);
    let first = &two.data.as_ref().unwrap()[..2];
    assert!(first[0].abs_diff(200) <= 1 && first[1].abs_diff(60) <= 1, "{first:?}");
}

/// A preview of a compressed texture is what the GPU decodes: a flat color near what it was -
/// BC1's five, six and five bits, BC7 nearer, its alpha kept - a single channel gray, and a normal
/// map's X and Y with its Z made from them, whatever its blue was.
#[test]
fn a_compressed_preview_shows_what_the_gpu_draws() {
    let root = folder("decoded");
    let source = root.join("flat.png");
    png(&source, 16, 16, |_, _| [200, 100, 50, 255]);
    let near = |shown: &[u8], want: [u8; 4], within: u8| {
        assert!(
            shown.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= within),
            "{shown:?} is within {within} of {want:?}"
        );
    };

    let compressed = |name: &str, wanted: ImportSettings| {
        let artifact = root.join(name);
        import(&source, &wanted, &artifact).unwrap();
        preview(&artifact, 0, 0, PreviewChannel::Rgb, 16).unwrap().pixels
    };

    near(&compressed("bc1.ktx2", ImportSettings::default())[..4], [200, 100, 50, 255], 4);
    let high = ImportSettings {
        compression: ImportCompression::HighQuality as u32,
        ..ImportSettings::default()
    };
    near(&compressed("bc7.ktx2", high)[..4], [200, 100, 50, 255], 1);

    // BC7 and BC3 keep alpha where there is some, BC3 its color beside it.
    let seen_through = root.join("glass.png");
    png(&seen_through, 16, 16, |_, _| [200, 100, 50, 128]);
    import(&seen_through, &high, &root.join("glass.ktx2")).unwrap();
    near(
        &preview(&root.join("glass.ktx2"), 0, 0, PreviewChannel::Alpha, 16).unwrap().pixels[..4],
        [128, 128, 128, 255],
        2,
    );
    import(&seen_through, &ImportSettings::default(), &root.join("bc3.ktx2")).unwrap();
    near(
        &preview(&root.join("bc3.ktx2"), 0, 0, PreviewChannel::Alpha, 16).unwrap().pixels[..4],
        [128, 128, 128, 255],
        1,
    );
    near(
        &preview(&root.join("bc3.ktx2"), 0, 0, PreviewChannel::Rgb, 16).unwrap().pixels[..4],
        [200, 100, 50, 255],
        4,
    );

    let single = ImportSettings {
        texture_type: ImportTextureType::SingleChannel as u32,
        ..ImportSettings::default()
    };
    near(&compressed("bc4.ktx2", single)[..4], [200, 200, 200, 255], 1);

    // A normal leaning right and down: X 0.569, Y -0.529, so Z is 0.630, which is 208.
    let leaning = root.join("normal.png");
    png(&leaning, 16, 16, |_, _| [200, 60, 0, 255]);
    let artifact = root.join("bc5.ktx2");
    let normal = ImportSettings {
        texture_type: ImportTextureType::NormalMap as u32,
        ..ImportSettings::default()
    };
    import(&leaning, &normal, &artifact).unwrap();
    near(
        &preview(&artifact, 0, 0, PreviewChannel::Rgb, 16).unwrap().pixels[..4],
        [200, 60, 208, 255],
        1,
    );
    near(
        &preview(&artifact, 0, 0, PreviewChannel::Blue, 16).unwrap().pixels[..4],
        [208, 208, 208, 255],
        1,
    );

    // A mipmap smaller than a block is decoded from the one block it is.
    let one = preview(&root.join("bc1.ktx2"), 4, 0, PreviewChannel::Rgb, 4).unwrap();
    assert_eq!((one.width, one.height), (4, 4));
    near(&one.pixels[..4], [200, 100, 50, 255], 4);
}

/// High quality keeps more of a picture than normal: BC7's decoded colors nearer the source's
/// than BC1's, over a texture with something in it.
#[test]
fn high_quality_keeps_more_of_the_picture() {
    let root = folder("quality");
    let source = root.join("busy.png");
    let texel = |x: u32, y: u32| {
        [(x * 13 % 256) as u8, (y * 29 % 256) as u8, ((x ^ y) * 7 % 256) as u8, 255]
    };
    png(&source, 32, 32, texel);

    let error = |compression: ImportCompression| {
        let artifact = root.join(format!("{compression:?}.ktx2"));
        let wanted = ImportSettings {
            compression: compression as u32,
            color: ImportColor::Linear as u32,
            ..ImportSettings::default()
        };
        import(&source, &wanted, &artifact).unwrap();
        let shown = preview(&artifact, 0, 0, PreviewChannel::Rgb, 32).unwrap().pixels;
        (0..32u32)
            .flat_map(|y| (0..32u32).map(move |x| (x, y)))
            .zip(shown.as_chunks::<4>().0)
            .map(|((x, y), got)| {
                texel(x, y)[..3]
                    .iter()
                    .zip(got)
                    .map(|(a, b)| u32::from(a.abs_diff(*b)))
                    .sum::<u32>()
            })
            .sum::<u32>()
    };

    let (normal, high, none) = (
        error(ImportCompression::NormalQuality),
        error(ImportCompression::HighQuality),
        error(ImportCompression::Uncompressed),
    );
    assert_eq!(none, 0, "uncompressed is the picture");
    assert!(high < normal, "BC7 {high} against BC1 {normal}");
    assert!(high <= 32 * 32 * 3 * 4, "BC7 within four a channel on average: {high}");
}

/// A level that is not whole blocks is grown from its own last column and row: half red, half
/// blue, its blocks hold nothing else, which BC1 keeps exactly.
#[test]
fn a_level_short_of_whole_blocks_is_grown_from_its_own_edges() {
    let root = folder("grown");
    let source = root.join("halves.png");
    png(&source, 24, 24, |x, _| if x < 12 { [255, 0, 0, 255] } else { [0, 0, 255, 255] });
    let artifact = root.join("halves.ktx2");
    import(&source, &ImportSettings::default(), &artifact).unwrap();

    // Mipmap 2 is 6 by 6, half red and half blue, in blocks of 8 by 8.
    let shown = preview(&artifact, 2, 0, PreviewChannel::Rgb, 6).unwrap();
    assert_eq!((shown.width, shown.height), (6, 6));
    for (at, pixel) in shown.pixels.as_chunks::<4>().0.iter().enumerate() {
        let want = if at % 6 < 3 { [255, 0, 0, 255] } else { [0, 0, 255, 255] };
        assert!(
            pixel.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= 2),
            "texel {at} is {pixel:?}, not {want:?}"
        );
    }
}

/// A JPEG - `.jpg` or `.jpeg` - a BMP, a TGA and a lossless WebP are imported as a PNG is: their
/// size, every mipmap, and their texels, a JPEG's within what its compression loses and opaque, the
/// others' exact, their alpha kept.
#[test]
fn a_jpeg_a_bmp_a_tga_and_a_webp_are_imported_as_a_png_is() {
    let root = folder("formats");
    let linear = ImportSettings { color: ImportColor::Linear as u32, ..settings() };

    for (name, alpha, within) in [
        ("photo.jpg", 255, 24),
        ("photo.jpeg", 255, 24),
        ("flat.bmp", 128, 0),
        ("old.tga", 128, 0),
        ("web.webp", 128, 0),
    ] {
        let source = root.join(name);
        halves(&source);
        let artifact = root.join(format!("{name}.ktx2"));

        let made = import(&source, &linear, &artifact).unwrap();
        assert_eq!((made.width, made.height, made.levels), (64, 16, 7), "{name}");

        let top = &levels(&artifact)[0];
        let at = |x: usize, y: usize| &top[(y * 64 + x) * 4..(y * 64 + x) * 4 + 4];
        assert!(near(at(4, 8), [255, 0, 0, alpha], within), "{name}: left {:?}", at(4, 8));
        assert!(near(at(59, 8), [0, 0, 255, alpha], within), "{name}: right {:?}", at(59, 8));
    }
}

/// A GIF, which a package's README may show, is read as its first frame: an animated one's later
/// frames are not drawn.
#[test]
fn a_gif_is_read_as_its_first_frame() {
    let root = folder("gif");
    let path = root.join("blink.gif");
    let frame = |color| image::Frame::new(image::RgbaImage::from_pixel(32, 8, image::Rgba(color)));
    let mut encoder = image::codecs::gif::GifEncoder::new(std::fs::File::create(&path).unwrap());
    encoder.encode_frames([frame([255, 0, 0, 255]), frame([0, 0, 255, 255])]).unwrap();
    drop(encoder);

    let read = source(&path, 64).unwrap();
    assert_eq!((read.width, read.height, read.source_width, read.source_height), (32, 8, 32, 8));
    assert!(near(&read.pixels[..4], [255, 0, 0, 255], 8), "{:?}", &read.pixels[..4]);
}

/// A lossy WebP, as image tools and the web export one, is imported: its size, and its texels within
/// what its compression loses, the alpha its own plane keeps. Made by a browser's encoder, as the
/// `image` crate writes WebP only lossless.
#[test]
fn a_lossy_webp_is_imported() {
    let root = folder("lossy-webp");
    let source = root.join("halves-lossy.webp");
    std::fs::write(&source, include_bytes!("../../../../../assets/textures/halves-lossy.webp"))
        .unwrap();
    let linear = ImportSettings { color: ImportColor::Linear as u32, ..settings() };
    let artifact = root.join("halves-lossy.ktx2");

    let made = import(&source, &linear, &artifact).unwrap();
    assert_eq!((made.width, made.height, made.levels), (64, 16, 7));

    let top = &levels(&artifact)[0];
    let at = |x: usize, y: usize| &top[(y * 64 + x) * 4..(y * 64 + x) * 4 + 4];
    assert!(near(at(4, 8), [255, 0, 0, 128], 24), "left {:?}", at(4, 8));
    assert!(near(at(59, 8), [0, 0, 255, 128], 24), "right {:?}", at(59, 8));
}

/// A JPEG a model carries inside it - a glTF's base color, most often - is imported as one beside
/// it is.
#[test]
fn a_jpeg_a_model_carries_is_imported() {
    let root = folder("carried");
    let rgb = image::RgbImage::from_fn(32, 32, |_, _| image::Rgb([30, 160, 90]));
    let mut bytes = Vec::new();
    image::DynamicImage::ImageRgb8(rgb)
        .write_to(&mut std::io::Cursor::new(&mut bytes), image::ImageFormat::Jpeg)
        .unwrap();

    let artifact = root.join("carried.ktx2");
    let linear = ImportSettings { color: ImportColor::Linear as u32, ..settings() };
    let made = import_bytes(&bytes, "fox.glb#Textures/Texture0", &linear, &artifact).unwrap();
    assert_eq!((made.width, made.height), (32, 32));
    assert!(
        near(&levels(&artifact)[0][..4], [30, 160, 90, 255], 6),
        "{:?}",
        &levels(&artifact)[0][..4]
    );
}

/// A world reading `textures/a.png` out of a project's assets, and a cache beside them.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    let root = folder(name);
    let assets = root.join("assets");
    png(&assets.join("textures/a.png"), 32, 32, |x, y| [(x * 8) as u8, (y * 8) as u8, 0, 255]);
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// Runs frames until an image has arrived from its source.
fn landed(world: &mut AbyssWorld, image: u64) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline
        && world.asset_state(image).unwrap() != AssetState::Loaded
    {
        world.update_bevy().unwrap();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert_eq!(world.asset_state(image).unwrap(), AssetState::Loaded);
}

fn bevy_image(world: &AbyssWorld, image: u64) -> Image {
    let handle = world.assets().image(image).unwrap();
    world.bevy_world().resource::<Assets<Image>>().get(&handle).unwrap().clone()
}

/// A path with an import reads it the moment it is asked for, every mipmap, drawn with the
/// import's sampler; a slot of numbers reads the same import as numbers.
#[test]
fn a_path_with_an_import_reads_it_at_once() {
    let (mut world, root) = project("world-read");
    let artifact = root.join("cache/a.ktx2");
    let wanted = ImportSettings {
        filter: ImportFilter::Trilinear as u32,
        wrap: ImportWrap::Clamp as u32,
        ..settings()
    };
    import(&root.join("assets/textures/a.png"), &wanted, &artifact).unwrap();

    world.use_imported("textures/a.png", &artifact, wanted).unwrap();
    let image = world.load_image("textures/a.png").unwrap();

    assert_eq!(world.asset_state(image).unwrap(), AssetState::Loaded, "at once");
    assert_eq!(world.asset_path(image).unwrap(), "textures/a.png");
    let read = bevy_image(&world, image);
    assert_eq!(read.texture_descriptor.mip_level_count, 6);
    assert_eq!(read.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
    let ImageSampler::Descriptor(sampler) = read.sampler else { panic!("the import's sampler") };
    assert_eq!(sampler.mipmap_filter, ImageFilterMode::Linear);
    assert_eq!(sampler.address_mode_u, ImageAddressMode::ClampToEdge);
    assert_eq!(world.load_image("textures/a.png").unwrap(), image, "one path, one image");

    let (mut other, other_root) = project("world-numbers");
    import(
        &other_root.join("assets/textures/a.png"),
        &settings(),
        &other_root.join("cache/a.ktx2"),
    )
    .unwrap();
    other.use_imported("textures/a.png", &other_root.join("cache/a.ktx2"), settings()).unwrap();
    let numbers = other
        .load_image_with(
            "textures/a.png",
            ImportSettings { color: ImportColor::Linear as u32, ..settings() },
        )
        .unwrap();
    assert_eq!(bevy_image(&other, numbers).texture_descriptor.format, TextureFormat::Rgba8Unorm);
}

/// A compressed import is read as its blocks, which a world with no renderer has no GPU to refuse.
#[test]
fn a_world_reads_a_compressed_import_as_its_blocks() {
    let (mut world, root) = project("world-compressed");
    let artifact = root.join("cache/a.ktx2");
    import(&root.join("assets/textures/a.png"), &ImportSettings::default(), &artifact).unwrap();

    world.use_imported("textures/a.png", &artifact, ImportSettings::default()).unwrap();
    let image = world.load_image("textures/a.png").unwrap();

    let read = bevy_image(&world, image);
    assert_eq!(read.texture_descriptor.format, TextureFormat::Bc1RgbaUnormSrgb);
    assert_eq!(read.texture_descriptor.mip_level_count, 6);
}

/// An import landing for an image already drawn swaps it in place: the same id and handle, every
/// mipmap now, and every material drawn with it marked changed so it binds the new texture.
#[test]
fn an_import_landing_swaps_the_image_in_place() {
    let (mut world, root) = project("world-swap");
    let image = world.load_image("textures/a.png").unwrap();
    landed(&mut world, image);
    assert_eq!(
        bevy_image(&world, image).texture_descriptor.mip_level_count,
        1,
        "the source has one"
    );

    let material = world
        .create_material(&MaterialSpec { base_color_texture: image, ..Default::default() })
        .unwrap();
    let other = world.create_material(&MaterialSpec::default()).unwrap();
    world.update_bevy().unwrap();
    world.bevy_world_mut().resource_mut::<Messages<AssetEvent<SurfaceMaterial>>>().clear();

    let artifact = root.join("cache/a.ktx2");
    import(&root.join("assets/textures/a.png"), &settings(), &artifact).unwrap();
    world.use_imported("textures/a.png", &artifact, settings()).unwrap();

    assert_eq!(world.load_image("textures/a.png").unwrap(), image, "the same id");
    assert_eq!(bevy_image(&world, image).texture_descriptor.mip_level_count, 6);
    assert_eq!(world.asset_state(image).unwrap(), AssetState::Loaded);

    world.update_bevy().unwrap();
    let changed: Vec<_> = world
        .bevy_world()
        .resource::<Messages<AssetEvent<SurfaceMaterial>>>()
        .iter_current_update_messages()
        .filter_map(|event| match event {
            AssetEvent::Modified { id } => Some(*id),
            _ => None,
        })
        .collect();
    let id = |material| world.assets().material(material).unwrap().id();
    assert!(changed.contains(&id(material)), "the material drawn with it: {changed:?}");
    assert!(!changed.contains(&id(other)), "and not one that is not");

    // A change of sampler alone reads the same import again.
    let point = ImportSettings { filter: ImportFilter::Point as u32, ..settings() };
    world.use_imported("textures/a.png", &artifact, point).unwrap();
    let ImageSampler::Descriptor(sampler) = bevy_image(&world, image).sampler else { panic!() };
    assert_eq!(sampler.mag_filter, ImageFilterMode::Nearest);
}

/// An import landing while its source is still being read waits for it, so the source does not
/// land on top of it, and is swapped in at the first tick after.
#[test]
fn an_import_waits_for_its_source_to_land() {
    let (mut world, root) = project("world-wait");
    let artifact = root.join("cache/a.ktx2");
    import(&root.join("assets/textures/a.png"), &settings(), &artifact).unwrap();

    let image = world.load_image("textures/a.png").unwrap();
    world.use_imported("textures/a.png", &artifact, settings()).unwrap();
    landed(&mut world, image);
    assert_eq!(bevy_image(&world, image).texture_descriptor.mip_level_count, 1, "not yet");

    world.tick();
    assert_eq!(bevy_image(&world, image).texture_descriptor.mip_level_count, 6);
}

/// An import that cannot be read is refused, and the path reads its source as it did.
#[test]
fn an_import_that_cannot_be_read_leaves_the_source() {
    let (mut world, root) = project("world-lost");
    let image = world.load_image("textures/a.png").unwrap();
    landed(&mut world, image);

    let Err(AbyssError::InvalidImage(why)) =
        world.use_imported("textures/a.png", &root.join("cache/none.ktx2"), settings())
    else {
        panic!("an import that is not there is refused");
    };
    assert!(why.contains("none.ktx2"), "{why}");
    assert_eq!(bevy_image(&world, image).texture_descriptor.mip_level_count, 1);

    // Refused while its source is still on its way too, rather than at a tick nobody hears.
    let (mut loading, loading_root) = project("world-lost-loading");
    loading.load_image("textures/a.png").unwrap();
    assert!(matches!(
        loading.use_imported("textures/a.png", &loading_root.join("cache/none.ktx2"), settings()),
        Err(AbyssError::InvalidImage(_))
    ));

    world.use_imported("textures/b.png", &root.join("cache/none.ktx2"), settings()).unwrap();
    let source = world.load_image("textures/b.png").unwrap();
    assert_ne!(
        world.asset_state(source).unwrap(),
        AssetState::Loaded,
        "read from its source, which is not there"
    );
}

/// A JPEG, a BMP, a TGA and a WebP are read from their sources by a world, as a PNG is before its
/// import lands: Bevy's own loader, each format enabled for it.
#[test]
fn a_world_reads_a_jpeg_a_bmp_a_tga_and_a_webp_from_their_sources() {
    let root = folder("world-formats");
    let assets = root.join("assets");
    let names = ["photo.jpg", "photo.jpeg", "flat.bmp", "old.tga", "web.webp"];
    for name in names {
        halves(&assets.join("textures").join(name));
    }

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    for name in names {
        let image = world.load_image(&format!("textures/{name}")).unwrap();
        landed(&mut world, image);
        assert_eq!(
            (bevy_image(&world, image).width(), bevy_image(&world, image).height()),
            (64, 16),
            "{name}"
        );
    }
}

/// How much of each texel shows is read from an image however it was imported: as it was made,
/// and decoded from the blocks of a compressed one, half of it shown and half not, a texel's alpha
/// to within what compression loses; the texels' rows from the top. A single channel and a normal
/// map show all of themselves, and what holds no texels, too few of them or a format no import
/// makes, says nothing.
#[test]
fn how_much_of_each_texel_shows_is_read_however_it_was_imported() {
    use bevy_image::ImageSamplerDescriptor;

    let root = folder("alpha-of");
    let source = root.join("a.png");
    // Its top three rows and the left half of the rest shown, the right half of the rest clear.
    png(&source, 16, 8, |x, y| [90, 160, 220, if y < 3 || x < 8 { 255 } else { 0 }]);

    let alpha = |name: &str, settings: ImportSettings| {
        let artifact = root.join(format!("{name}.ktx2"));
        import(&source, &settings, &artifact).unwrap();
        let image = read(&artifact, true, ImageSamplerDescriptor::default(), EVERY_FORMAT).unwrap();
        super::alpha_of(&image).unwrap()
    };
    let compressed = |quality: ImportCompression| ImportSettings {
        compression: quality as u32,
        mipmaps: ImportMipmaps::Off as u32,
        ..ImportSettings::default()
    };

    for (name, settings) in [
        ("uncompressed", settings()),
        ("bc3", compressed(ImportCompression::Default)),
        ("bc7", compressed(ImportCompression::HighQuality)),
    ] {
        let (width, height, alpha) = alpha(name, settings);
        assert_eq!((width, height, alpha.len()), (16, 8, 128), "{name}");
        for (at, &shown) in alpha.iter().enumerate() {
            let (x, y) = (at % 16, at / 16);
            let wanted = if y < 3 || x < 8 { 255 } else { 0 };
            assert!(shown.abs_diff(wanted) <= 8, "{name} at ({x}, {y}): {shown}");
        }
    }

    for (name, texture_type) in
        [("single", ImportTextureType::SingleChannel), ("normal", ImportTextureType::NormalMap)]
    {
        let settings = ImportSettings {
            texture_type: texture_type as u32,
            ..compressed(ImportCompression::Default)
        };
        let (_, _, alpha) = alpha(name, settings);
        assert!(alpha.iter().all(|&shown| shown == u8::MAX), "{name} shows whole");
    }

    let mut short = Image::default();
    short.data.as_mut().unwrap().pop();
    assert_eq!(super::alpha_of(&short), None, "short of its texels");

    let none = Image { data: None, ..Image::default() };
    assert_eq!(super::alpha_of(&none), None, "no texels in the main world");

    let mut floats = Image::default();
    floats.texture_descriptor.format = TextureFormat::Rgba16Float;
    assert_eq!(super::alpha_of(&floats), None, "a format no import makes");
}

/// An image's pixels are read however it was imported: the very bytes painted when it was imported
/// uncompressed, rows from the top; decoded from the blocks of a compressed one to within what
/// compression loses; one channel as its red, opaque. What holds no texels, too few of them or a
/// format no import makes says nothing.
#[test]
fn an_image_s_pixels_are_read_however_it_was_imported() {
    use bevy_image::ImageSamplerDescriptor;

    let root = folder("pixels-of");
    let source = root.join("a.png");
    let painted =
        |x: u32, y: u32| [(x * 30) as u8, (y * 60) as u8, 200, if x == 7 { 0 } else { 255 }];
    png(&source, 8, 4, painted);

    let pixels = |name: &str, settings: ImportSettings| {
        let artifact = root.join(format!("{name}.ktx2"));
        import(&source, &settings, &artifact).unwrap();
        let image = read(&artifact, true, ImageSamplerDescriptor::default(), EVERY_FORMAT).unwrap();
        super::pixels_of(&image).unwrap()
    };
    let only_its_own = |settings: ImportSettings| ImportSettings {
        mipmaps: ImportMipmaps::Off as u32,
        ..settings
    };

    // What shows as painted; the clear column given the color of the one beside it, as a cut-out's
    // clear texels are.
    let (width, height, exact) = pixels("uncompressed", only_its_own(settings()));
    assert_eq!((width, height, exact.len()), (8, 4, 8 * 4 * 4));
    for (at, texel) in exact.as_chunks::<4>().0.iter().enumerate() {
        let (x, y) = ((at % 8) as u32, (at / 8) as u32);
        if x == 7 {
            assert_eq!([texel[0], texel[2], texel[3]], [180, 200, 0], "({x}, {y})");
        } else {
            assert_eq!(*texel, painted(x, y), "({x}, {y})");
        }
    }

    let high = ImportSettings {
        compression: ImportCompression::HighQuality as u32,
        ..ImportSettings::default()
    };
    let (_, _, blocks) = pixels("bc7", only_its_own(high));
    for (at, texel) in blocks.as_chunks::<4>().0.iter().enumerate() {
        let (x, y) = ((at % 8) as u32, (at / 8) as u32);
        // A clear texel's color is the encoder's to choose; only that it is clear counts.
        let wanted = painted(x, y);
        // And a block across a hard edge into the clear column loses up to about an eighth of a channel.
        let close = if wanted[3] == 0 { texel[3] <= 12 } else { near(texel, wanted, 40) };
        assert!(close, "({x}, {y}): {texel:?}");
    }

    let single = ImportSettings {
        texture_type: ImportTextureType::SingleChannel as u32,
        ..only_its_own(settings())
    };
    // Its red, opaque, rising across a row as the painted red does: what the import made of it.
    let (_, _, red) = pixels("single", single);
    let row: Vec<[u8; 4]> = red.as_chunks::<4>().0[..8].to_vec();
    assert!(row.iter().all(|texel| texel[1] == 0 && texel[2] == 0 && texel[3] == 255), "{row:?}");
    assert!(
        row.windows(2).all(|pair| pair[0][0] <= pair[1][0]) && row[0][0] < row[6][0],
        "{row:?}"
    );

    let mut short = Image::default();
    short.data.as_mut().unwrap().pop();
    assert_eq!(super::pixels_of(&short), None, "short of its texels");
    assert_eq!(super::pixels_of(&Image { data: None, ..Image::default() }), None);
    let mut floats = Image::default();
    floats.texture_descriptor.format = TextureFormat::Rgba16Float;
    assert_eq!(super::pixels_of(&floats), None, "a format no import makes");
}
