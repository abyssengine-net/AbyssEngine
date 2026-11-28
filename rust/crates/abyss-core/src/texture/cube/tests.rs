//! A cubemap imported from one image: its faces each looking the way the GPU samples them, cut
//! from a panorama, a cross or a strip; kept as light; read as a cube and refused where a flat
//! image is wanted; and previewed as a cross.

use std::path::{Path, PathBuf};

use bevy_image::CompressedImageFormats;
use bevy_render::render_resource::TextureFormat;

use super::{CubeLayout, RGB9E5_MAX, direction, face_size, rgb9e5, seen};
use crate::error::AbyssError;
use crate::import::{ImportSettings, ImportTextureType};
use crate::texture::{
    ImportedFormat, PreviewChannel, from_rgb9e5, import, is_cube, mip_count, preview, read,
    read_any,
};

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-cubemap-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// Settings importing an image as a cubemap, `largest` its Max Size where it says one.
fn cubemap(largest: u32) -> ImportSettings {
    ImportSettings {
        texture_type: ImportTextureType::Cubemap as u32,
        max_size: largest,
        ..Default::default()
    }
}

/// Writes a PNG `width` by `height`, each texel what `texel` says of it.
fn png(path: &Path, width: u32, height: u32, texel: impl Fn(u32, u32) -> [u8; 3]) {
    image::RgbImage::from_fn(width, height, |x, y| image::Rgb(texel(x, y))).save(path).unwrap();
}

/// The six faces of level `level` of an imported cubemap, each as its texels' light.
fn faces_of(artifact: &Path, level: usize) -> (u32, Vec<Vec<[f32; 3]>>) {
    let bytes = std::fs::read(artifact).unwrap();
    let reader = ktx2::Reader::new(&bytes[..]).unwrap();
    let header = reader.header();
    assert_eq!(header.face_count, 6);
    assert_eq!(header.format, Some(ktx2::Format::E5B9G9R9_UFLOAT_PACK32));

    let size = (header.pixel_width >> level).max(1);
    let data = reader.levels().nth(level).unwrap().data;
    let face = (size * size * 4) as usize;
    assert_eq!(data.len(), face * 6, "six faces, one after another");
    let faces = (0..6)
        .map(|index| {
            data[index * face..(index + 1) * face]
                .as_chunks::<4>()
                .0
                .iter()
                .map(|texel| from_rgb9e5(u32::from_le_bytes(*texel)))
                .collect()
        })
        .collect();
    (size, faces)
}

/// Whether light is within `within` of `want`, each channel.
fn near(light: [f32; 3], want: [f32; 3], within: f32) -> bool {
    light.iter().zip(want).all(|(got, want)| (got - want).abs() <= within)
}

/// A color for each way along an axis: +X red, -X green, +Y blue, -Y yellow, +Z magenta, -Z
/// cyan.
const AXES: [[u8; 3]; 6] =
    [[255, 0, 0], [0, 255, 0], [0, 0, 255], [255, 255, 0], [255, 0, 255], [0, 255, 255]];

/// Which of +X, -X, +Y, -Y, +Z and -Z a direction is nearest.
fn axis_of(toward: [f32; 3]) -> usize {
    let [x, y, z] = toward;
    let (ax, ay, az) = (x.abs(), y.abs(), z.abs());
    if ax >= ay && ax >= az {
        if x > 0.0 { 0 } else { 1 }
    } else if ay >= az {
        if y > 0.0 { 2 } else { 3 }
    } else if z > 0.0 {
        4
    } else {
        5
    }
}

/// A color as the light a cubemap of it holds.
fn light(color: [u8; 3]) -> [f32; 3] {
    color.map(|value| f32::from(value) / 255.0)
}

/// Light brighter than white is kept, to nine bits under a shared exponent; nothing, what is not a
/// number and what is below zero are none; what is past the largest is held at it.
#[test]
fn rgb9e5_keeps_light_brighter_than_white() {
    assert_eq!(rgb9e5([0.0, 0.0, 0.0]), 0);
    assert_eq!(from_rgb9e5(rgb9e5([f32::NAN, -3.0, 0.0])), [0.0, 0.0, 0.0]);
    assert!(near(from_rgb9e5(rgb9e5([1.0, 0.5, 0.25])), [1.0, 0.5, 0.25], 1e-3));

    let sun = [12.5, 0.25, 3000.0];
    let kept = from_rgb9e5(rgb9e5(sun));
    for (got, want) in kept.iter().zip(sun) {
        assert!((got - want).abs() <= 3000.0 / 256.0, "{got} for {want}");
    }
    assert_eq!(from_rgb9e5(rgb9e5([1e9, 0.0, 0.0]))[0], RGB9E5_MAX);
}

/// Each face's middle looks along its axis, and its corners as the cube map face selection of the
/// Vulkan specification has them: a face's left and top edges toward the faces beside them.
#[test]
fn each_face_looks_the_way_the_gpu_samples_it() {
    let axes = [
        [1.0, 0.0, 0.0],
        [-1.0, 0.0, 0.0],
        [0.0, 1.0, 0.0],
        [0.0, -1.0, 0.0],
        [0.0, 0.0, 1.0],
        [0.0, 0.0, -1.0],
    ];
    for (face, axis) in axes.iter().enumerate() {
        assert_eq!(direction(face, 1.0, 1.0, 2), *axis, "face {face}'s middle");
    }

    // The top left corner of each.
    assert_eq!(direction(0, 0.0, 0.0, 2), [1.0, 1.0, 1.0]);
    assert_eq!(direction(1, 0.0, 0.0, 2), [-1.0, 1.0, -1.0]);
    assert_eq!(direction(2, 0.0, 0.0, 2), [-1.0, 1.0, -1.0]);
    assert_eq!(direction(3, 0.0, 0.0, 2), [-1.0, -1.0, 1.0]);
    assert_eq!(direction(4, 0.0, 0.0, 2), [-1.0, 1.0, 1.0]);
    assert_eq!(direction(5, 0.0, 0.0, 2), [1.0, 1.0, -1.0]);

    // What Bevy draws straight ahead, along -Z, is the +Z face's.
    assert_eq!(seen(direction(4, 1.0, 1.0, 2)), [0.0, 0.0, -1.0]);
}

/// A panorama's texels each show the way they face: imported, every texel of every face holds
/// the color of the way it shows in the world, as Bevy samples it, its middle straight ahead;
/// near the faces' diagonals, where two ways meet, it may hold either.
#[test]
fn a_panorama_becomes_six_faces_each_looking_its_way() {
    let root = folder("panorama");
    let source = root.join("sky.png");
    let (width, height) = (256u32, 128u32);
    png(&source, width, height, |x, y| {
        let longitude = ((x as f32 + 0.5) / width as f32 - 0.5) * 2.0 * std::f32::consts::PI;
        let latitude = (0.5 - (y as f32 + 0.5) / height as f32) * std::f32::consts::PI;
        let toward =
            [longitude.sin() * latitude.cos(), latitude.sin(), -longitude.cos() * latitude.cos()];
        AXES[axis_of(toward)]
    });

    let artifact = root.join("sky.ktx2");
    let made = import(&source, &cubemap(0), &artifact).unwrap();
    assert_eq!((made.width, made.height), (64, 64), "a quarter of its width");
    assert_eq!(made.format, ImportedFormat::Rgb9e5 as u32);
    assert_eq!(made.levels, mip_count(64, 64));

    let (size, faces) = faces_of(&artifact, 0);
    let mut wrong = 0;
    for (face, texels) in faces.iter().enumerate() {
        for (at, texel) in texels.iter().enumerate() {
            let (x, y) = ((at as u32 % size) as f32 + 0.5, (at as u32 / size) as f32 + 0.5);
            let toward = seen(direction(face, x, y, size));
            let [a, b, c] = toward.map(f32::abs);
            let clear = (a - b).abs() > 0.15 && (b - c).abs() > 0.15 && (a - c).abs() > 0.15;
            if clear && !near(*texel, light(AXES[axis_of(toward)]), 0.05) {
                wrong += 1;
            }
        }
    }
    assert_eq!(wrong, 0, "texels showing the wrong way");

    // Ahead is the +Z face's middle, cyan; behind, -Z's, magenta.
    let middle = (size / 2 * size + size / 2) as usize;
    assert!(near(faces[4][middle], light(AXES[5]), 0.05));
    assert!(near(faces[5][middle], light(AXES[4]), 0.05));
}

/// A cross four faces wide is cut as cubemap tools lay one out, each face in its place; three wide,
/// -Z is at the bottom upside down, its top row the bottom of the cell.
#[test]
fn a_cross_is_cut_into_its_faces() {
    let root = folder("cross");
    let side = 16u32;

    // Four by three: -X, +Z, +X, -Z across the middle, +Y over +Z, -Y under it.
    let across = [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (3, 1)];
    let source = root.join("across.png");
    png(&source, side * 4, side * 3, |x, y| {
        across
            .iter()
            .position(|&cell| cell == (x / side, y / side))
            .map_or([30, 30, 30], |face| AXES[face])
    });
    let artifact = root.join("across.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();
    let (size, faces) = faces_of(&artifact, 0);
    assert_eq!(size, side);
    for (face, texels) in faces.iter().enumerate() {
        assert!(texels.iter().all(|texel| near(*texel, light(AXES[face]), 0.01)), "face {face}");
    }

    // Three by four, -Z's cell darkening downward, so turned it darkens upward.
    let down = [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (1, 3)];
    let source = root.join("down.png");
    png(&source, side * 3, side * 4, |x, y| {
        match down.iter().position(|&cell| cell == (x / side, y / side)) {
            Some(5) => [0, 0, 255 - (y % side * 16) as u8],
            Some(face) => AXES[face],
            None => [30, 30, 30],
        }
    });
    let artifact = root.join("down.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();
    let (_, faces) = faces_of(&artifact, 0);
    for face in 0..5 {
        assert!(faces[face].iter().all(|texel| near(*texel, light(AXES[face]), 0.01)));
    }
    let top = faces[5][0][2];
    let bottom = faces[5][(side * (side - 1)) as usize][2];
    assert!(top < bottom, "−Z turned: its top {top} is the cell's darker bottom, under {bottom}");
}

/// A strip six faces long is cut in the order a cube texture holds them, across or down.
#[test]
fn a_strip_is_cut_in_order() {
    let root = folder("strip");
    let side = 8u32;
    for (name, width, height) in [("across", side * 6, side), ("down", side, side * 6)] {
        let source = root.join(format!("{name}.png"));
        png(&source, width, height, |x, y| AXES[(x / side + y / side) as usize]);
        let artifact = root.join(format!("{name}.ktx2"));
        import(&source, &cubemap(0), &artifact).unwrap();
        let (_, faces) = faces_of(&artifact, 0);
        for (face, texels) in faces.iter().enumerate() {
            assert!(
                texels.iter().all(|texel| near(*texel, light(AXES[face]), 0.01)),
                "{name} {face}"
            );
        }
    }
}

/// An image of no cubemap's shape is refused, saying the shapes there are and its size.
#[test]
fn an_image_of_no_cubemaps_shape_is_refused() {
    let root = folder("shape");
    let source = root.join("photo.png");
    png(&source, 100, 70, |_, _| [128, 128, 128]);

    match import(&source, &cubemap(0), &root.join("photo.ktx2")) {
        Err(AbyssError::InvalidImage(why)) => {
            assert!(why.contains("panorama") && why.contains("100 by 70"), "{why}");
        }
        other => panic!("refused, not {other:?}"),
    }
    assert_eq!(CubeLayout::of(4096, 2048), Ok(CubeLayout::Panorama));
    assert_eq!(CubeLayout::of(4096, 3072), Ok(CubeLayout::CrossAcross));
    assert_eq!(CubeLayout::of(3072, 4096), Ok(CubeLayout::CrossDown));
    assert_eq!(CubeLayout::of(6144, 1024), Ok(CubeLayout::StripAcross));
    assert_eq!(CubeLayout::of(1024, 6144), Ok(CubeLayout::StripDown));
}

/// A face is as large as the image holds one, no larger than its Max Size, and a power of two at
/// or below either, so each mipmap halves it; with mipmaps off it has the one level.
#[test]
fn a_face_is_no_larger_than_its_max_size_and_a_power_of_two() {
    assert_eq!(face_size(CubeLayout::Panorama, 400, 200, 2048), 64, "100 a face, 64 at most");
    assert_eq!(face_size(CubeLayout::Panorama, 8192, 4096, 1024), 1024);
    assert_eq!(face_size(CubeLayout::CrossAcross, 4096, 3072, 2048), 1024);
    assert_eq!(face_size(CubeLayout::StripAcross, 6, 1, 2048), 1);

    let root = folder("size");
    let source = root.join("sky.png");
    png(&source, 512, 256, |_, _| [90, 120, 200]);
    let made = import(&source, &cubemap(32), &root.join("small.ktx2")).unwrap();
    assert_eq!((made.width, made.height, made.levels), (32, 32, 6));
    assert_eq!(
        made.bytes,
        (0..6).map(|level| 6 * 4 * u64::from((32u32 >> level).max(1)).pow(2)).sum::<u64>()
    );

    let flat = ImportSettings { mipmaps: 2, ..cubemap(32) };
    assert_eq!(import(&source, &flat, &root.join("one.ktx2")).unwrap().levels, 1);
}

/// An HDR file's light is kept as it is, brighter than white and never taken for sRGB; an 8-bit
/// file's color is made linear first.
#[test]
fn an_hdr_files_light_is_kept_brighter_than_white() {
    let root = folder("hdr");
    let source = root.join("sun.hdr");
    let (width, height) = (64u32, 32u32);
    let texels = vec![image::Rgb([8.0f32, 2.0, 0.5]); (width * height) as usize];
    let file = std::io::BufWriter::new(std::fs::File::create(&source).unwrap());
    image::codecs::hdr::HdrEncoder::new(file)
        .encode(&texels, width as usize, height as usize)
        .unwrap();

    let artifact = root.join("sun.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();
    let (_, faces) = faces_of(&artifact, 0);
    assert!(
        faces.iter().flatten().all(|texel| near(*texel, [8.0, 2.0, 0.5], 0.05)),
        "{:?}",
        faces[0][0]
    );

    // An 8-bit file at half gray is a fifth of white's light, as sRGB says.
    let source = root.join("gray.png");
    png(&source, 64, 32, |_, _| [128, 128, 128]);
    let artifact = root.join("gray.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();
    let (_, faces) = faces_of(&artifact, 0);
    assert!(near(faces[0][0], [0.2158; 3], 0.01), "{:?}", faces[0][0]);
}

/// Read back, a cubemap is a cube texture of six layers in RGB9E5 with its mipmaps; what reads a
/// flat image refuses it, so a material set to draw it is never handed one.
#[test]
fn a_cubemap_is_read_as_a_cube_and_refused_where_a_flat_image_is() {
    let root = folder("read");
    let source = root.join("sky.png");
    png(&source, 128, 64, |x, _| [x as u8 * 2, 100, 160]);
    let artifact = root.join("sky.ktx2");
    let made = import(&source, &cubemap(0), &artifact).unwrap();
    let sampler = cubemap(0).image().unwrap().sampler();

    let bytes = std::fs::read(&artifact).unwrap();
    let cube =
        read_any(&artifact, &bytes, false, sampler.clone(), CompressedImageFormats::all()).unwrap();
    assert!(is_cube(&cube));
    assert_eq!(cube.texture_descriptor.format, TextureFormat::Rgb9e5Ufloat);
    assert_eq!(cube.texture_descriptor.size.depth_or_array_layers, 6);
    assert_eq!(cube.texture_descriptor.mip_level_count, made.levels);

    match read(&artifact, false, sampler, CompressedImageFormats::all()) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("Cubemap"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// A cubemap's import writes the light its sky gives beside it: the diffuse cube 32 texels a face,
/// one level, and the specular cube as large as the sky's faces, mipmapped to one texel, its first
/// level the sky; each readable as a cube. A sky brighter at the top lights what faces up more.
#[test]
fn a_cubemaps_import_writes_the_light_its_sky_gives() {
    let root = folder("light");
    let source = root.join("sky.png");
    png(&source, 128, 64, |_, y| if y < 32 { [255, 255, 255] } else { [20, 20, 20] });
    let artifact = root.join("sky.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();
    let [diffuse, specular] = crate::texture::light_maps_of(&artifact);
    assert_eq!(diffuse, root.join("sky.diffuse.ktx2"));
    assert_eq!(specular, root.join("sky.specular.ktx2"));

    let (size, faces) = faces_of(&diffuse, 0);
    assert_eq!(size, super::light::DIFFUSE_SIZE);
    let middle = (size / 2 * size + size / 2) as usize;
    assert!(
        faces[2][middle][0] > faces[3][middle][0] * 4.0,
        "up {:?}, down {:?}",
        faces[2][middle],
        faces[3][middle]
    );

    let (sky_size, sky) = faces_of(&artifact, 0);
    let (size, first) = faces_of(&specular, 0);
    assert_eq!((size, first), (sky_size, sky), "its first level is the sky");
    let bytes = std::fs::read(&specular).unwrap();
    assert_eq!(ktx2::Reader::new(&bytes[..]).unwrap().header().level_count, mip_count(size, size));

    let sampler = cubemap(0).image().unwrap().sampler();
    for map in [&diffuse, &specular] {
        let bytes = std::fs::read(map).unwrap();
        let read =
            read_any(map, &bytes, false, sampler.clone(), CompressedImageFormats::all()).unwrap();
        assert!(is_cube(&read));
    }
}

/// A cubemap's preview is a cross four faces wide and three tall, each face where a cross has it
/// and the cells none takes dark.
#[test]
fn a_cubemaps_preview_is_a_cross_of_its_faces() {
    let root = folder("preview");
    let side = 16u32;
    let across = [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (3, 1)];
    let source = root.join("cross.png");
    png(&source, side * 4, side * 3, |x, y| {
        across
            .iter()
            .position(|&cell| cell == (x / side, y / side))
            .map_or([30, 30, 30], |face| AXES[face])
    });
    let artifact = root.join("cross.ktx2");
    import(&source, &cubemap(0), &artifact).unwrap();

    let shown = preview(&artifact, 0, 0, PreviewChannel::Rgb, 256).unwrap();
    assert_eq!(shown.width * 3, shown.height * 4, "four faces wide, three tall");
    let cell = shown.width / 4;
    let at = |column: u32, row: u32| {
        let (x, y) = (column * cell + cell / 2, row * cell + cell / 2);
        let start = ((y * shown.width + x) * 4) as usize;
        [shown.pixels[start], shown.pixels[start + 1], shown.pixels[start + 2]]
    };
    for (face, &(column, row)) in across.iter().enumerate() {
        assert_eq!(at(column, row), AXES[face], "face {face}");
    }
    assert_eq!(at(0, 0), [24, 24, 28], "no face there");
}
