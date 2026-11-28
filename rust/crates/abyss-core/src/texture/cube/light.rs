//! The light a sky gives what it surrounds, made from its six faces as it is imported: the two cube
//! textures Bevy's `EnvironmentMapLight` lights a scene with, filtered as Bevy's own filter makes
//! them on the GPU (bevy_pbr 0.20.1, `src/light_probe/generate.rs`), here on the CPU so a game
//! needs no compute shader to have them, a browser's WebGL2 included.
//!
//! # Diffuse
//!
//! A cube [`DIFFUSE_SIZE`] texels a face, as Bevy's is (`generate.rs:952`). Each texel is the sky's
//! light round its direction, each part weighted by how squarely it falls, over pi: the cosine-weighted
//! average Bevy's filter takes (`src/light_probe/environment_filter.wesl:146-180`), which its
//! shader multiplies by a surface's color (`src/light_probe/environment_map.wesl:259-264`). Summed
//! over every texel of the sky brought down to [`DIFFUSE_SOURCE`] a face, each by the solid angle it
//! covers: exact for that sky, with no samples to be noisy.
//!
//! # Specular
//!
//! A cube as large as the sky's faces, no larger than [`SPECULAR_LARGEST`], mipmapped down to one
//! texel. Its level `i` of `n` is the sky as a surface of perceptual roughness `i / (n - 1)`
//! reflects it, as Bevy's shader picks the level (`environment_map.wesl:242`) and its filter makes
//! it (`generate.rs:614-617`): level 0 the sky itself, each other the GGX lobe of its roughness
//! round the texel's direction, the view along it. The lobe is importance-sampled as many times as
//! Bevy's filter samples it, each sample read from the sky's box-filtered levels at the one its
//! share of the lobe's solid angle calls for, so few samples blur as many would (Křivánek and
//! Colbert, "Real-time Shading with Filtered Importance Sampling", 2008).
//!
//! # No seams
//!
//! A sample is blended from the four texel centers round it, and one past a face's edge is read on
//! the face it falls on, so no seam shows down a rough reflection.

use std::f32::consts::PI;

use super::direction;
use crate::texture::resample::Linear;

/// How many texels across a face of the diffuse cube is.
pub const DIFFUSE_SIZE: u32 = 32;

/// How many texels across a face of the sky the diffuse cube is summed from.
pub const DIFFUSE_SOURCE: u32 = 16;

/// The largest the specular cube's faces are made.
pub const SPECULAR_LARGEST: u32 = 256;

/// One level of a cube: six faces `size` texels across, their light as linear RGB.
#[derive(Debug, Clone, PartialEq)]
pub struct Level {
    /// Texels across a face.
    pub size: u32,
    /// The faces, in a cube texture's order, row by row.
    pub faces: [Vec<[f32; 3]>; 6],
}

impl Level {
    /// The level of `faces` that is `size` texels across, each texel the average of those of
    /// `faces` it covers. `size` divides theirs.
    fn from_faces(faces: &[Linear; 6], size: u32) -> Self {
        let step = (faces[0].width / size).max(1);
        let size = faces[0].width / step;
        let area = (step * step) as f32;
        Self {
            size,
            faces: std::array::from_fn(|face| {
                let from = &faces[face];
                let mut texels = vec![[0.0; 3]; (size * size) as usize];
                for (at, texel) in texels.iter_mut().enumerate() {
                    let (x, y) = (at as u32 % size, at as u32 / size);
                    for dy in 0..step {
                        for dx in 0..step {
                            let i = (((y * step + dy) * from.width + x * step + dx) * 4) as usize;
                            for (value, from) in texel.iter_mut().zip(&from.data[i..i + 3]) {
                                *value += from / area;
                            }
                        }
                    }
                }
                texels
            }),
        }
    }

    /// This level boxed down to half its size.
    fn half(&self) -> Self {
        let size = (self.size / 2).max(1);
        let step = self.size / size;
        let area = (step * step) as f32;
        Self {
            size,
            faces: std::array::from_fn(|face| {
                let mut texels = vec![[0.0; 3]; (size * size) as usize];
                for (at, texel) in texels.iter_mut().enumerate() {
                    let (x, y) = (at as u32 % size, at as u32 / size);
                    for dy in 0..step {
                        for dx in 0..step {
                            let from = self.faces[face]
                                [((y * step + dy) * self.size + x * step + dx) as usize];
                            for (value, from) in texel.iter_mut().zip(from) {
                                *value += from / area;
                            }
                        }
                    }
                }
                texels
            }),
        }
    }

    /// Texel `(x, y)` of face `face`, one a texel past an edge read where it falls on the face
    /// beside.
    fn texel(&self, face: usize, x: i64, y: i64) -> [f32; 3] {
        let size = i64::from(self.size);
        if (0..size).contains(&x) && (0..size).contains(&y) {
            return self.faces[face][(y * size + x) as usize];
        }

        let toward = direction(face, x as f32 + 0.5, y as f32 + 0.5, self.size);
        let (face, s, t) = face_of(toward);
        let at = |c: f32| (((c + 1.0) * 0.5 * self.size as f32) as i64).clamp(0, size - 1);
        self.faces[face][(at(t) * size + at(s)) as usize]
    }

    /// The light along `toward`, blended from the four texel centers round it.
    fn sample(&self, toward: [f32; 3]) -> [f32; 3] {
        let (face, s, t) = face_of(toward);
        let x = (s + 1.0) * 0.5 * self.size as f32 - 0.5;
        let y = (t + 1.0) * 0.5 * self.size as f32 - 0.5;
        let (left, top) = (x.floor(), y.floor());
        let (fx, fy) = (x - left, y - top);
        let (left, top) = (left as i64, top as i64);
        let mut light = [0.0; 3];
        for (dx, dy, weight) in [
            (0, 0, (1.0 - fx) * (1.0 - fy)),
            (1, 0, fx * (1.0 - fy)),
            (0, 1, (1.0 - fx) * fy),
            (1, 1, fx * fy),
        ] {
            let texel = self.texel(face, left + dx, top + dy);
            for (value, texel) in light.iter_mut().zip(texel) {
                *value += texel * weight;
            }
        }
        light
    }
}

/// The face a direction falls on, and where on it: `s` to the right and `t` down, from -1 to 1, as
/// [`direction`] reads them backward.
pub fn face_of([x, y, z]: [f32; 3]) -> (usize, f32, f32) {
    let (ax, ay, az) = (x.abs(), y.abs(), z.abs());
    if ax >= ay && ax >= az {
        if x > 0.0 { (0, -z / ax, -y / ax) } else { (1, z / ax, -y / ax) }
    } else if ay >= az {
        if y > 0.0 { (2, x / ay, z / ay) } else { (3, x / ay, -z / ay) }
    } else if z > 0.0 {
        (4, x / az, -y / az)
    } else {
        (5, -x / az, -y / az)
    }
}

/// The diffuse cube and the specular cube's levels, largest first, for a sky of `faces`.
pub(in crate::texture) fn maps(faces: &[Linear; 6]) -> (Level, Vec<Level>) {
    let base = Level::from_faces(faces, faces[0].width.min(SPECULAR_LARGEST));
    let mut chain = vec![base];
    while chain.last().is_some_and(|level| level.size > 1) {
        let next = chain.last().map(Level::half).unwrap_or_else(|| unreachable!());
        chain.push(next);
    }

    let source = chain.iter().find(|level| level.size <= DIFFUSE_SOURCE).unwrap_or(&chain[0]);
    (diffuse(source), specular(&chain))
}

/// The diffuse cube, summed from `source`; see the module's notes.
fn diffuse(source: &Level) -> Level {
    let texels: Vec<([f32; 3], f32, [f32; 3])> = (0..6)
        .flat_map(|face| {
            (0..source.size * source.size).map(move |at| (face, at % source.size, at / source.size))
        })
        .map(|(face, x, y)| {
            let toward = normalized(direction(face, x as f32 + 0.5, y as f32 + 0.5, source.size));
            let light = source.faces[face][(y * source.size + x) as usize];
            (toward, solid_angle(x, y, source.size), light)
        })
        .collect();

    let faces = std::thread::scope(|scope| {
        let made: Vec<_> = (0..6)
            .map(|face| {
                let texels = &texels;
                scope.spawn(move || {
                    (0..DIFFUSE_SIZE * DIFFUSE_SIZE)
                        .map(|at| {
                            let (x, y) = (at % DIFFUSE_SIZE, at / DIFFUSE_SIZE);
                            let facing = normalized(direction(
                                face,
                                x as f32 + 0.5,
                                y as f32 + 0.5,
                                DIFFUSE_SIZE,
                            ));
                            let mut sum = [0.0f32; 3];
                            for (toward, angle, light) in texels {
                                let cosine = dot(facing, *toward);
                                if cosine > 0.0 {
                                    for (value, light) in sum.iter_mut().zip(light) {
                                        *value += light * cosine * angle;
                                    }
                                }
                            }
                            sum.map(|value| value / PI)
                        })
                        .collect::<Vec<_>>()
                })
            })
            .collect();
        made.into_iter().map(|face| face.join().unwrap_or_default()).collect::<Vec<_>>()
    });

    Level { size: DIFFUSE_SIZE, faces: std::array::from_fn(|face| faces[face].clone()) }
}

/// The specular cube's levels, from the sky's box-filtered `chain`; see the module's notes.
fn specular(chain: &[Level]) -> Vec<Level> {
    let count = chain.len();
    let mut levels = vec![chain[0].clone()];
    for index in 1..count {
        let roughness = index as f32 / (count - 1) as f32;
        let samples = lobe(roughness, chain[0].size, chain.len());
        let size = chain[index].size;
        let faces = std::thread::scope(|scope| {
            let made: Vec<_> = (0..6)
                .map(|face| {
                    let samples = &samples;
                    scope.spawn(move || {
                        (0..size * size)
                            .map(|at| {
                                let (x, y) = (at % size, at / size);
                                let normal = normalized(direction(
                                    face,
                                    x as f32 + 0.5,
                                    y as f32 + 0.5,
                                    size,
                                ));
                                reflected(chain, normal, samples)
                            })
                            .collect::<Vec<_>>()
                    })
                })
                .collect();
            made.into_iter().map(|face| face.join().unwrap_or_default()).collect::<Vec<_>>()
        });
        levels.push(Level { size, faces: std::array::from_fn(|face| faces[face].clone()) });
    }
    levels
}

/// One sample of a GGX lobe, round a normal along +Z: the way the light comes from, how much it
/// counts, and the level of the sky it is read from.
#[derive(Debug, Clone, Copy)]
struct Sample {
    toward: [f32; 3],
    weight: f32,
    level: f32,
}

/// The samples of the GGX lobe of perceptual `roughness`, as many as Bevy's filter takes at it
/// (`generate.rs:617`), each with the level of a sky `base` texels a face, `levels` deep, its share
/// of the lobe calls for.
fn lobe(roughness: f32, base: u32, levels: usize) -> Vec<Sample> {
    let count = 32u32 * 2u32.pow((roughness * 4.0) as u32);
    let alpha = roughness * roughness;
    let alpha2 = alpha * alpha;
    let texel = 4.0 * PI / (6.0 * (base * base) as f32);
    (0..count)
        .filter_map(|index| {
            let (u, v) = (index as f32 / count as f32, radical_inverse(index));
            let phi = 2.0 * PI * u;
            let cos_h = ((1.0 - v) / (1.0 + (alpha2 - 1.0) * v)).sqrt();
            let sin_h = (1.0 - cos_h * cos_h).max(0.0).sqrt();
            let half = [sin_h * phi.cos(), sin_h * phi.sin(), cos_h];
            // The view along the normal, so the light is the normal reflected about the half way.
            let toward = [2.0 * cos_h * half[0], 2.0 * cos_h * half[1], 2.0 * cos_h * cos_h - 1.0];
            let cos_l = toward[2];
            if cos_l <= 0.0 {
                return None;
            }

            let d = alpha2 / (PI * (cos_h * cos_h * (alpha2 - 1.0) + 1.0).powi(2));
            let pdf = d / 4.0;
            let share = 1.0 / (count as f32 * pdf);
            let level = (0.5 * (share / texel).log2()).clamp(0.0, (levels - 1) as f32);
            Some(Sample { toward, weight: cos_l, level })
        })
        .collect()
}

/// The sky round `normal` as `samples` of a lobe weigh it.
fn reflected(chain: &[Level], normal: [f32; 3], samples: &[Sample]) -> [f32; 3] {
    let up = if normal[2].abs() < 0.999 { [0.0, 0.0, 1.0] } else { [1.0, 0.0, 0.0] };
    let across = normalized(cross(up, normal));
    let along = cross(normal, across);

    let mut sum = [0.0f32; 3];
    let mut weights = 0.0;
    for sample in samples {
        let [x, y, z] = sample.toward;
        let toward = std::array::from_fn(|c| across[c] * x + along[c] * y + normal[c] * z);
        let light = sampled(chain, toward, sample.level);
        for (value, light) in sum.iter_mut().zip(light) {
            *value += light * sample.weight;
        }
        weights += sample.weight;
    }
    if weights > 0.0 { sum.map(|value| value / weights) } else { sum }
}

/// The light along `toward` at level `level` of `chain`, blended between the two levels round it.
fn sampled(chain: &[Level], toward: [f32; 3], level: f32) -> [f32; 3] {
    let low = (level.floor() as usize).min(chain.len() - 1);
    let high = (low + 1).min(chain.len() - 1);
    let between = level - low as f32;
    let (a, b) = (chain[low].sample(toward), chain[high].sample(toward));
    std::array::from_fn(|c| a[c] + (b[c] - a[c]) * between)
}

/// The solid angle texel `(x, y)` of a face `size` texels across covers, exactly.
pub fn solid_angle(x: u32, y: u32, size: u32) -> f32 {
    let edge = |i: u32| 2.0 * i as f32 / size as f32 - 1.0;
    let corner = |s: f32, t: f32| (s * t).atan2((s * s + t * t + 1.0).sqrt());
    let (s0, s1, t0, t1) = (edge(x), edge(x + 1), edge(y), edge(y + 1));
    corner(s1, t1) - corner(s0, t1) - corner(s1, t0) + corner(s0, t0)
}

/// `index`'s bits reversed after the binary point: the second number of a Hammersley point.
fn radical_inverse(index: u32) -> f32 {
    index.reverse_bits() as f32 * (1.0 / 4_294_967_296.0)
}

fn dot(a: [f32; 3], b: [f32; 3]) -> f32 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}

fn cross(a: [f32; 3], b: [f32; 3]) -> [f32; 3] {
    [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
}

fn normalized(v: [f32; 3]) -> [f32; 3] {
    let length = dot(v, v).sqrt();
    v.map(|c| c / length)
}

#[cfg(test)]
mod tests;
