//! A sky's light: where a direction falls on the cube, how much of the sphere each texel covers,
//! and the diffuse and specular cubes of skies whose light is known.

use std::f32::consts::PI;

use super::{DIFFUSE_SIZE, Level, face_of, maps, solid_angle};
use crate::texture::cube::direction;
use crate::texture::resample::Linear;

/// Six faces `size` texels across, each texel the light `light` gives along its direction.
fn sky(size: u32, light: impl Fn([f32; 3]) -> [f32; 3]) -> [Linear; 6] {
    std::array::from_fn(|face| {
        let mut data = Vec::with_capacity((size * size * 4) as usize);
        for y in 0..size {
            for x in 0..size {
                let toward = direction(face, x as f32 + 0.5, y as f32 + 0.5, size);
                let length = toward.iter().map(|c| c * c).sum::<f32>().sqrt();
                let [r, g, b] = light(toward.map(|c| c / length));
                data.extend([r, g, b, 1.0]);
            }
        }
        Linear { width: size, height: size, data }
    })
}

fn texel(level: &Level, face: usize, x: u32, y: u32) -> [f32; 3] {
    level.faces[face][(y * level.size + x) as usize]
}

/// Every texel of every face falls back on itself.
#[test]
fn a_direction_falls_on_the_texel_it_came_from() {
    let size = 8;
    for face in 0..6 {
        for y in 0..size {
            for x in 0..size {
                let (found, s, t) = face_of(direction(face, x as f32 + 0.5, y as f32 + 0.5, size));
                let back = (
                    ((s + 1.0) * 0.5 * size as f32) as u32,
                    ((t + 1.0) * 0.5 * size as f32) as u32,
                );
                assert_eq!((found, back), (face, (x, y)), "face {face} texel ({x}, {y})");
            }
        }
    }
}

/// The texels of the six faces cover the whole sphere, the ones at a face's corners less than
/// those at its middle.
#[test]
fn the_texels_cover_the_sphere() {
    let size = 8;
    let whole: f32 = (0..size * size).map(|at| solid_angle(at % size, at / size, size)).sum();
    assert!((whole * 6.0 - 4.0 * PI).abs() < 1e-4, "{}", whole * 6.0);
    assert!(solid_angle(0, 0, size) < solid_angle(3, 3, size));
}

/// A sky as bright everywhere gives that light back from every direction, rough or matte.
#[test]
fn an_even_sky_lights_every_way_alike() {
    let (diffuse, specular) = maps(&sky(64, |_| [0.5, 1.0, 2.0]));
    assert_eq!(diffuse.size, DIFFUSE_SIZE);
    assert_eq!(
        specular.iter().map(|level| level.size).collect::<Vec<_>>(),
        [64, 32, 16, 8, 4, 2, 1]
    );
    for level in std::iter::once(&diffuse).chain(&specular) {
        for face in &level.faces {
            for light in face {
                for (got, wanted) in light.iter().zip([0.5, 1.0, 2.0]) {
                    assert!((got - wanted).abs() < wanted * 0.01, "{light:?}");
                }
            }
        }
    }
}

/// A sky lit from above alone: a matte surface facing up gets the cosine-weighted half of it, one
/// facing down none, one facing sideways half of that; the specular cube's first level is the sky,
/// and each rougher one blurs the edge of the light down its sides.
#[test]
fn light_from_above_lights_what_faces_up() {
    let size = 64;
    let (diffuse, specular) =
        maps(&sky(size, |[_, y, _]| if y > 0.0 { [1.0; 3] } else { [0.0; 3] }));
    let middle = DIFFUSE_SIZE / 2;
    let up = texel(&diffuse, 2, middle, middle)[0];
    let down = texel(&diffuse, 3, middle, middle)[0];
    let side = texel(&diffuse, 0, middle, middle)[0];
    assert!((up - 1.0).abs() < 0.02, "facing up {up}");
    assert!(down.abs() < 0.02, "facing down {down}");
    assert!((side - 0.5).abs() < 0.02, "facing sideways {side}");

    // Down the side of +X, from just above the horizon to just below it.
    let column = |level: &Level| -> Vec<f32> {
        (0..level.size).map(|y| texel(level, 0, level.size / 2, y)[0]).collect()
    };
    assert_eq!(
        column(&specular[0]).iter().filter(|&&light| light > 0.5).count(),
        (size / 2) as usize
    );
    let blurred = |level: &Level| {
        column(level).iter().filter(|&&light| light > 0.05 && light < 0.95).count() as f32
            / level.size as f32
    };
    assert!(blurred(&specular[0]) < blurred(&specular[2]), "rougher blurs more");
    assert!(blurred(&specular[2]) < blurred(&specular[4]), "rougher blurs more");
}

/// A rough reflection of a sky that changes smoothly round it changes smoothly across the edges
/// of the faces: no seam where one face meets the next.
#[test]
fn a_rough_reflection_has_no_seams() {
    let (_, specular) = maps(&sky(64, |[x, y, z]| [1.0 + x, 1.0 + y, 1.0 + z]));
    let level = &specular[2];
    let last = level.size - 1;
    for y in 0..level.size {
        // The right edge of +Z against the left edge of +X.
        let (a, b) = (texel(level, 4, last, y), texel(level, 0, 0, y));
        for c in 0..3 {
            assert!((a[c] - b[c]).abs() < 0.08, "row {y}: {a:?} against {b:?}");
        }
    }
}

/// A direction on the edge where a lit face meets a dark one is read half from each: the texels
/// past a face's edge are the next face's, not the edge's own again.
#[test]
fn a_sample_on_an_edge_blends_both_faces() {
    let level = Level {
        size: 2,
        faces: std::array::from_fn(|face| vec![if face == 4 { [1.0; 3] } else { [0.0; 3] }; 4]),
    };
    let half = std::f32::consts::FRAC_1_SQRT_2;
    let [light, ..] = level.sample([half, 0.0, half]);
    assert!((light - 0.5).abs() < 1e-5, "{light}");
}
