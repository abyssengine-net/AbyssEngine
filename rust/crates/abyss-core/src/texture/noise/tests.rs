//! A noise texture: read from its file, refused out of its ranges; the same for the same seed and
//! another for another; every kind seamless, its last texel running on into its first along each
//! axis; shaped by its black and white points and turned over; imported flat or as deep as it says,
//! and shown by its noise.

use std::path::{Path, PathBuf};

use bevy_image::CompressedImageFormats;

use super::{Fractal, Noise, NoiseKind};
use crate::error::AbyssError;
use crate::import::{ImportCompression, ImportSettings, ImportShape, ImportTextureType};
use crate::texture::{ImportedFormat, import, is_volume, read_volume, source};

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-noise-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// Writes `json` to a noise file `name` in `root`.
fn written(root: &Path, name: &str, json: &str) -> PathBuf {
    let path = root.join(format!("{name}.noise"));
    std::fs::write(&path, json).unwrap();
    path
}

/// The biggest step from one texel to the next along `axis` of `texels`, `size` wide, tall and
/// deep, within the texture; and the step from its last texel back to its first.
fn steps(texels: &[u8], size: [u32; 3], axis: usize) -> (u8, u8) {
    let at = |p: [u32; 3]| texels[((p[2] * size[1] + p[1]) * size[0] + p[0]) as usize];
    let (mut inside, mut across) = (0u8, 0u8);
    for z in 0..size[2] {
        for y in 0..size[1] {
            for x in 0..size[0] {
                let here = [x, y, z];
                let mut next = here;
                next[axis] = (here[axis] + 1) % size[axis];
                let step = at(here).abs_diff(at(next));
                if next[axis] == 0 {
                    across = across.max(step);
                } else {
                    inside = inside.max(step);
                }
            }
        }
    }
    (inside, across)
}

/// A file saying nothing but its version is the default noise; each setting out of its range is
/// refused, the message naming it.
#[test]
fn a_noise_file_is_read_and_refused_out_of_its_ranges() {
    let root = folder("read");
    let plain = written(&root, "plain", r#"{ "abyssNoise": 1 }"#);
    assert_eq!(Noise::read(&plain).unwrap(), Noise::default());

    for (json, said) in [
        (r#"{ "abyssNoise": 2 }"#, "version 2"),
        (r#"{ "abyssNoise": 1, "width": 0 }"#, "width"),
        (r#"{ "abyssNoise": 1, "height": 5000 }"#, "width and height"),
        (r#"{ "abyssNoise": 1, "depth": 1 }"#, "depth"),
        (r#"{ "abyssNoise": 1, "frequency": 65 }"#, "frequency"),
        (r#"{ "abyssNoise": 1, "octaves": 9 }"#, "octaves"),
        (r#"{ "abyssNoise": 1, "lacunarity": 5 }"#, "lacunarity"),
        (r#"{ "abyssNoise": 1, "gain": 1.5 }"#, "gain"),
        (r#"{ "abyssNoise": 1, "blackPoint": 0.8, "whitePoint": 0.2 }"#, "black and white"),
        (r#"{ "abyssNoise": 1, "kind": "simplex" }"#, "no noise file"),
        ("[ 1, 2 ]", "no noise file"),
    ] {
        let path = written(&root, "refused", json);
        match Noise::read(&path) {
            Err(AbyssError::InvalidImage(why)) => assert!(why.contains(said), "{json}: {why}"),
            other => panic!("{json}: refused, not {other:?}"),
        }
    }
}

/// The same settings make the same texels, another seed others; they reach from near black to
/// near white.
#[test]
fn a_seed_makes_its_own_noise() {
    let noise = Noise::default();
    let texels = noise.texels(64, 64, 1);
    assert_eq!(texels, noise.texels(64, 64, 1));
    assert_ne!(texels, Noise { seed: 7, ..Noise::default() }.texels(64, 64, 1));

    let (least, most) = (texels.iter().min().unwrap(), texels.iter().max().unwrap());
    assert!(*least < 70 && *most > 185, "from {least} to {most}");
}

/// Every kind, flat and deep, runs on from its last texel into its first along each axis as it
/// does from one texel to the next.
#[test]
fn every_kind_is_seamless() {
    for kind in
        [NoiseKind::Perlin, NoiseKind::Value, NoiseKind::Cellular, NoiseKind::PerlinCellular]
    {
        for fractal in [Fractal::None, Fractal::Fbm, Fractal::Ridged, Fractal::Billow] {
            let noise = Noise { kind, fractal, frequency: 3, ..Noise::default() };
            for size in [[48, 32, 1], [24, 24, 24]] {
                let texels = noise.texels(size[0], size[1], size[2]);
                let axes = if size[2] > 1 { 3 } else { 2 };
                for axis in 0..axes {
                    let (inside, across) = steps(&texels, size, axis);
                    assert!(
                        across <= inside.saturating_add(2),
                        "{kind:?} {fractal:?} {size:?} axis {axis}: {across} across the seam, {inside} at most inside"
                    );
                }
            }
        }
    }
}

/// The kinds are each their own; turned over, each texel is white's other side; and black and
/// white points that meet leave black and white alone.
#[test]
fn a_noise_is_shaped_by_its_settings() {
    let of = |kind| Noise { kind, ..Noise::default() }.texels(32, 32, 1);
    let kinds = [
        of(NoiseKind::Perlin),
        of(NoiseKind::Value),
        of(NoiseKind::Cellular),
        of(NoiseKind::PerlinCellular),
    ];
    for (one, a) in kinds.iter().enumerate() {
        for b in &kinds[one + 1..] {
            assert_ne!(a, b);
        }
    }

    let plain = Noise::default().texels(32, 32, 1);
    let inverted = Noise { invert: true, ..Noise::default() }.texels(32, 32, 1);
    assert!(plain.iter().zip(&inverted).all(|(&a, &b)| (a as i32 + b as i32 - 255).abs() <= 1));

    let cut = Noise { black_point: 0.5, white_point: 0.5, ..Noise::default() }.texels(32, 32, 1);
    assert!(cut.iter().all(|&value| value == 0 || value == 255));
    assert!(cut.contains(&0) && cut.contains(&255));
}

/// A noise file is imported flat as an image of its texels is, mipmaps and all; or as a 3D texture
/// as deep as it says where its Texture Shape is 3D, which reads back as one; and its picture is its
/// noise at the size asked.
#[test]
fn a_noise_file_is_imported_flat_or_deep() {
    let root = folder("import");
    let file = written(
        &root,
        "mist",
        r#"{ "abyssNoise": 1, "width": 32, "height": 32, "depth": 16, "frequency": 2 }"#,
    );
    let single = ImportSettings {
        texture_type: ImportTextureType::SingleChannel as u32,
        compression: ImportCompression::Uncompressed as u32,
        ..Default::default()
    };

    let flat = import(&file, &single, &root.join("flat.ktx2")).unwrap();
    assert_eq!(
        (flat.width, flat.height, flat.depth, flat.levels, flat.format),
        (32, 32, 1, 6, ImportedFormat::R8 as u32)
    );

    let volume = ImportSettings { shape: ImportShape::Volume as u32, ..single };
    let artifact = root.join("deep.ktx2");
    let deep = import(&file, &volume, &artifact).unwrap();
    assert_eq!((deep.width, deep.height, deep.depth, deep.levels), (32, 32, 16, 1));
    let sampler = volume.image().unwrap().sampler();
    let read = read_volume(&artifact, false, sampler, CompressedImageFormats::all()).unwrap();
    assert!(is_volume(&read));

    let too_wide = written(&root, "wide", r#"{ "abyssNoise": 1, "width": 512, "height": 32 }"#);
    match import(&too_wide, &volume, &root.join("wide.ktx2")) {
        Err(AbyssError::InvalidImage(why)) => assert!(why.contains("256"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }

    let picture = source(&file, 16).unwrap();
    assert_eq!((picture.width, picture.height, picture.source_width), (16, 16, 32));
    assert!(picture.pixels.chunks(4).all(|pixel| pixel[0] == pixel[1] && pixel[3] == 255));
}

/// A 3D noise texture holds as many cells along its depth as across it, whatever its texels, as
/// the box it fills stretches it to its own shape: it changes as much through a thin depth as
/// across its width.
#[test]
fn a_3d_noise_has_its_cells_along_every_axis() {
    let noise = Noise { fractal: Fractal::None, frequency: 4, ..Noise::default() };
    let size = [64u32, 64, 16];
    let texels = noise.texels(size[0], size[1], size[2]);
    let at = |p: [u32; 3]| f32::from(texels[((p[2] * size[1] + p[1]) * size[0] + p[0]) as usize]);

    // How much it changes along a whole line of each axis, on average: as many hills and hollows
    // as cells along it, however many texels they take.
    let along = |axis: usize| {
        let (mut total, mut lines) = (0.0, 0.0);
        for z in 0..size[2] {
            for y in 0..size[1] {
                for x in 0..size[0] {
                    let here = [x, y, z];
                    if here[axis] != 0 {
                        continue;
                    }
                    let mut point = here;
                    for _ in 0..size[axis] {
                        let mut next = point;
                        next[axis] = (point[axis] + 1) % size[axis];
                        total += (at(next) - at(point)).abs();
                        point = next;
                    }
                    lines += 1.0;
                }
            }
        }
        total / lines
    };

    let (across, deep) = (along(0), along(2));
    assert!(
        deep > across * 0.6 && deep < across * 1.6,
        "{across} across, {deep} through its depth"
    );
}

