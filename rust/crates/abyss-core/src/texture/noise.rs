//! A noise texture: a `.noise` file of settings the editor creates, whose import generates its
//! texels from them (flat, or a 3D texture where its Texture Shape says so) and then imports them
//! like any image.
//!
//! # Seamless
//!
//! Every kind is generated on a wrapping lattice: each axis holds a whole number of cells across
//! the texture, and the cell past the last is the first. So the texture's last texel continues
//! into its first, and a tiled texture, or a fog volume's density scrolled through its box, shows
//! no seam. Each octave's lattice is the previous one times the lacunarity, also a whole number.
//!
//! # Editor only
//!
//! A game gets the import, never the file: the noise is generated once, on import, and a built
//! game carries no code to generate it.

#[cfg(test)]
mod tests;

use std::path::Path;

use serde::Deserialize;

use super::{ImportedTexture, TextureTarget, refused};
use crate::error::AbyssResult;
use crate::import::{ImageImport, ImportShape};

/// The version of the file this build reads.
pub const FORMAT: u32 = 1;

/// The most texels a flat noise texture may have along a side.
pub const MOST_FLAT_SIDE: u32 = 4096;

/// The most texels a 3D noise texture may have along a side: sixteen million of them, which
/// takes a moment to make.
pub const MOST_VOLUME_SIDE: u32 = 256;

/// The most cells across the texture its first octave's lattice may have.
pub const MOST_FREQUENCY: u32 = 64;

/// The most octaves a fractal may add up.
pub const MOST_OCTAVES: u32 = 8;

/// Where a flat texture is cut from the noise, in cells: between the lattice's planes, where
/// Perlin noise is never flat.
const FLAT_DEPTH: f32 = 0.37;

/// What the noise is made of: the kinds of the engine's runtime `Noise` that tile, by its names.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum NoiseKind {
    /// Smooth hills and hollows: gradients at the lattice's points, blended.
    #[default]
    Perlin,
    /// Softer, blockier: a number at each of the lattice's points, blended.
    Value,
    /// Cells: bright where a point scattered in each cell is near (Steven Worley's noise).
    Cellular,
    /// Perlin noise lifted by Cellular's cells: billows, as clouds have (Perlin-Worley noise).
    PerlinCellular,
    /// Ways that swirl and never gather or spread: the curl of three Perlin noises (Robert
    /// Bridson's curl noise), a way a texel - red, green and blue from 0 to 255 a way from -1 to
    /// 1 - which a Particle Force Field's Vector Field carries particles along. A flat one's ways
    /// lie in its plane, its blue none. Its black and white points and Invert do not shape it.
    Curl,
}

/// How its octaves add up.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum Fractal {
    /// One octave.
    None,
    /// Each octave finer and fainter than the last, summed: fractal Brownian motion.
    #[default]
    Fbm,
    /// As fBm, each octave folded into sharp ridges.
    Ridged,
    /// As fBm, each octave folded into round heaps: clouds, rolling dunes.
    Billow,
}

/// A `.noise` file: what its texels are made of, how large it is, and how they are shaped.
#[derive(Debug, Clone, PartialEq, Deserialize)]
#[serde(rename_all = "camelCase", default)]
pub struct Noise {
    /// The file's version, [`FORMAT`].
    pub abyss_noise: u32,
    /// What it is made of.
    pub kind: NoiseKind,
    /// How wide it is, in texels.
    pub width: u32,
    /// How tall it is, in texels.
    pub height: u32,
    /// How deep it is, in texels, imported as a 3D texture; a flat one is a slice of it.
    pub depth: u32,
    /// Which of the noise of this kind it is.
    pub seed: u32,
    /// How many cells of its first octave fit across its longest side; across every side of a 3D
    /// one.
    pub frequency: u32,
    /// How its octaves add up.
    pub fractal: Fractal,
    /// How many octaves add up, each finer than the last.
    pub octaves: u32,
    /// How many times finer each octave is than the last: a whole number, so that each still tiles.
    pub lacunarity: u32,
    /// How much fainter each octave is than the last, from 0 to 1.
    pub gain: f32,
    /// The value, from 0 to 1, at and below which a texel is black.
    pub black_point: f32,
    /// The value, from 0 to 1, at and above which a texel is white.
    pub white_point: f32,
    /// Whether it is turned over, black for white.
    pub invert: bool,
}

impl Default for Noise {
    fn default() -> Self {
        Self {
            abyss_noise: FORMAT,
            kind: NoiseKind::Perlin,
            width: 256,
            height: 256,
            depth: 64,
            seed: 0,
            frequency: 4,
            fractal: Fractal::Fbm,
            octaves: 4,
            lacunarity: 2,
            gain: 0.5,
            black_point: 0.0,
            white_point: 1.0,
            invert: false,
        }
    }
}

impl Noise {
    /// The noise file at `path`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`](crate::error::AbyssError::InvalidImage) for a file that cannot
    /// be read, is no noise file, is of a version this build does not read, or holds a setting out
    /// of its range, naming the file and why.
    pub fn read(path: &Path) -> AbyssResult<Self> {
        let text =
            std::fs::read_to_string(path).map_err(|error| refused(path, &error.to_string()))?;
        let noise: Self = serde_json::from_str(&text)
            .map_err(|error| refused(path, &format!("it is no noise file: {error}")))?;
        noise.check().map_err(|why| refused(path, &why))?;
        Ok(noise)
    }

    /// Why these settings make no noise; none where they do.
    fn check(&self) -> Result<(), String> {
        let between =
            |value: f32, low: f32, high: f32| value.is_finite() && (low..=high).contains(&value);
        if self.abyss_noise != FORMAT {
            Err(format!(
                "it is a noise file of version {}, which this build does not read",
                self.abyss_noise
            ))
        } else if !(1..=MOST_FLAT_SIDE).contains(&self.width)
            || !(1..=MOST_FLAT_SIDE).contains(&self.height)
        {
            Err(format!("its width and height are from 1 to {MOST_FLAT_SIDE}"))
        } else if !(2..=MOST_VOLUME_SIDE).contains(&self.depth) {
            Err(format!("its depth is from 2 to {MOST_VOLUME_SIDE}"))
        } else if !(1..=MOST_FREQUENCY).contains(&self.frequency) {
            Err(format!("its frequency is from 1 to {MOST_FREQUENCY}"))
        } else if !(1..=MOST_OCTAVES).contains(&self.octaves) {
            Err(format!("its octaves are from 1 to {MOST_OCTAVES}"))
        } else if !(2..=4).contains(&self.lacunarity) {
            Err("its lacunarity is 2, 3 or 4".into())
        } else if !between(self.gain, 0.0, 1.0) {
            Err("its gain is from 0 to 1".into())
        } else if !between(self.black_point, 0.0, 1.0)
            || !between(self.white_point, 0.0, 1.0)
            || self.black_point > self.white_point
        {
            Err("its black and white points are from 0 to 1, black at or below white".into())
        } else {
            Ok(())
        }
    }

    /// Its texels, `width` by `height` by `depth`, a byte each, row by row from the top left and
    /// slice by slice from the first: the noise as deep as `depth` where it is more than one, a
    /// flat slice of it where it is one.
    pub fn texels(&self, width: u32, height: u32, depth: u32) -> Vec<u8> {
        let deep = depth > 1;
        let lattice = self.lattice(width, height, deep);
        let mut texels = vec![0u8; (width * height * depth) as usize];
        let rows = (height * depth) as usize;
        let threads = std::thread::available_parallelism().map_or(1, usize::from).min(rows);
        let band = rows.div_ceil(threads);
        std::thread::scope(|scope| {
            for (first, out) in texels.chunks_mut(band * width as usize).enumerate() {
                scope.spawn(move || {
                    for (row, line) in out.chunks_mut(width as usize).enumerate() {
                        let row = (first * band + row) as u32;
                        let (y, z) = (row % height, row / height);
                        let at_z = if deep { (z as f32 + 0.5) / depth as f32 } else { FLAT_DEPTH };
                        for (x, texel) in line.iter_mut().enumerate() {
                            let at = [
                                (x as f32 + 0.5) / width as f32,
                                (y as f32 + 0.5) / height as f32,
                                at_z,
                            ];
                            *texel = (self.value(at, lattice, deep) * 255.0).round() as u8;
                        }
                    }
                });
            }
        });
        texels
    }

    /// Its texels as Curl noise's ways, four bytes each - red, green and blue from 0 to 255 a way
    /// from -1 to 1, the strongest a unit long - in the order [`texels`](Self::texels) gives them:
    /// the curl of three of its octaves' Perlin noises, as deep as `depth` where it is more than
    /// one; a flat one's the curl of one, in its plane.
    pub fn ways(&self, width: u32, height: u32, depth: u32) -> Vec<u8> {
        let deep = depth > 1;
        let lattice = self.lattice(width, height, deep);
        // A quarter of a texel either way, across which the noise is smooth.
        let step = 0.25 / width.max(height).max(depth) as f32;
        let mut ways = vec![[0.0f32; 3]; (width * height * depth) as usize];
        let rows = (height * depth) as usize;
        let threads = std::thread::available_parallelism().map_or(1, usize::from).min(rows);
        let band = rows.div_ceil(threads);
        std::thread::scope(|scope| {
            for (first, out) in ways.chunks_mut(band * width as usize).enumerate() {
                scope.spawn(move || {
                    for (row, line) in out.chunks_mut(width as usize).enumerate() {
                        let row = (first * band + row) as u32;
                        let (y, z) = (row % height, row / height);
                        let at_z = if deep { (z as f32 + 0.5) / depth as f32 } else { FLAT_DEPTH };
                        for (x, way) in line.iter_mut().enumerate() {
                            let at = [
                                (x as f32 + 0.5) / width as f32,
                                (y as f32 + 0.5) / height as f32,
                                at_z,
                            ];
                            // How potential `which` slopes along `axis`, from either side.
                            let slope = |which: u32, axis: usize| {
                                let (mut ahead, mut behind) = (at, at);
                                ahead[axis] += step;
                                behind[axis] -= step;
                                (self.potential(ahead, lattice, deep, which)
                                    - self.potential(behind, lattice, deep, which))
                                    / (2.0 * step)
                            };
                            *way = if deep {
                                [
                                    slope(2, 1) - slope(1, 2),
                                    slope(0, 2) - slope(2, 0),
                                    slope(1, 0) - slope(0, 1),
                                ]
                            } else {
                                [slope(0, 1), -slope(0, 0), 0.0]
                            };
                        }
                    }
                });
            }
        });

        let length = |way: &[f32; 3]| way.iter().map(|part| part * part).sum::<f32>().sqrt();
        let longest = ways.iter().map(length).fold(0.0, f32::max);
        let scale = if longest > 0.0 { 1.0 / longest } else { 0.0 };
        let byte = |part: f32| ((part * scale).clamp(-1.0, 1.0) * 127.5 + 127.5).round() as u8;
        ways.iter().flat_map(|way| [byte(way[0]), byte(way[1]), byte(way[2]), u8::MAX]).collect()
    }

    /// How many cells of its first octave lie across a texture `width` by `height`, and as deep as
    /// it is where `deep`. A flat texture's texels are square, so its cells are as wide along its
    /// shorter side; a 3D one fills a box, which stretches it to the box's own shape, so each of its
    /// sides holds as many cells whatever its texels.
    fn lattice(&self, width: u32, height: u32, deep: bool) -> [u32; 3] {
        let longest = width.max(height);
        let cells = |side: u32| {
            ((self.frequency as f32 * side as f32 / longest as f32).round() as u32).max(1)
        };
        if deep { [self.frequency; 3] } else { [cells(width), cells(height), 1] }
    }

    /// Curl noise's potential `which`, of three, at `at`: its octaves' Perlin noise summed as fBm,
    /// each potential of its own seed, not shaped or clamped, so it slopes everywhere.
    fn potential(&self, at: [f32; 3], lattice: [u32; 3], deep: bool, which: u32) -> f32 {
        let octaves = if self.fractal == Fractal::None { 1 } else { self.octaves };
        let (mut sum, mut amplitude) = (0.0, 1.0);
        let mut cells = lattice;
        for octave in 0..octaves {
            let seed = self
                .seed
                .wrapping_add(octave.wrapping_mul(0x9E37_79B9))
                .wrapping_add(which.wrapping_mul(0x632B_E5AB));
            let point = core::array::from_fn(|axis| {
                if axis == 2 && !deep { at[axis] } else { at[axis] * cells[axis] as f32 }
            });
            sum += amplitude * gradients(point, cells, seed);
            amplitude *= self.gain;
            cells = core::array::from_fn(|axis| {
                if axis == 2 && !deep { 1 } else { cells[axis].saturating_mul(self.lacunarity) }
            });
        }
        sum
    }

    /// Its value at `at`, each side from 0 to 1 across the texture, on a first lattice of
    /// `lattice` cells: its octaves added up, shaped by its black and white points, turned over
    /// where it says. From 0 to 1.
    fn value(&self, at: [f32; 3], lattice: [u32; 3], deep: bool) -> f32 {
        let octaves = if self.fractal == Fractal::None { 1 } else { self.octaves };
        let (mut sum, mut weight, mut amplitude) = (0.0, 0.0, 1.0);
        let mut cells = lattice;
        for octave in 0..octaves {
            let seed = self.seed.wrapping_add(octave.wrapping_mul(0x9E37_79B9));
            let point = core::array::from_fn(|axis| {
                if axis == 2 && !deep { at[axis] } else { at[axis] * cells[axis] as f32 }
            });
            let mut here = match self.kind {
                NoiseKind::Perlin | NoiseKind::Curl => perlin(point, cells, seed),
                NoiseKind::Value => value(point, cells, seed),
                NoiseKind::Cellular => cellular(point, cells, seed),
                NoiseKind::PerlinCellular => {
                    // Perlin's hills lifted to the cells: from the cells' value to white.
                    let cell = cellular(point, cells, seed ^ 0x5BD1_E995);
                    cell + perlin(point, cells, seed) * (1.0 - cell)
                }
            };
            here = match self.fractal {
                Fractal::Ridged => 1.0 - (2.0 * here - 1.0).abs(),
                Fractal::Billow => (2.0 * here - 1.0).abs(),
                Fractal::None | Fractal::Fbm => here,
            };
            sum += amplitude * here;
            weight += amplitude;
            amplitude *= self.gain;
            cells = core::array::from_fn(|axis| {
                if axis == 2 && !deep { 1 } else { cells[axis].saturating_mul(self.lacunarity) }
            });
        }

        let mut shaped = if weight > 0.0 { sum / weight } else { 0.0 };
        shaped = if self.white_point > self.black_point {
            let t = ((shaped - self.black_point) / (self.white_point - self.black_point))
                .clamp(0.0, 1.0);
            t * t * (3.0 - 2.0 * t)
        } else if shaped >= self.white_point {
            1.0
        } else {
            0.0
        };
        if self.invert { 1.0 - shaped } else { shaped }
    }
}

/// Steps 2 to 5 of [`import`](super::import) for a noise file: its texels made as its settings
/// say - a 3D texture as deep as it says, where its Texture Shape is 3D - then imported as an image
/// of them is, a flat one given its mipmaps and compressed as any other.
///
/// # Errors
///
/// As [`Noise::read`]; [`AbyssError::InvalidImage`](crate::error::AbyssError::InvalidImage) for a
/// 3D one wider or taller than [`MOST_VOLUME_SIDE`]; and as importing an image of its texels says.
pub(super) fn made(
    source: &Path,
    wanted: &ImageImport,
    target: TextureTarget,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let noise = Noise::read(source)?;
    let (width, height) = (noise.width, noise.height);
    if wanted.shape == ImportShape::Volume {
        if width.max(height) > MOST_VOLUME_SIDE {
            return Err(refused(
                source,
                &format!("a 3D noise texture is at most {MOST_VOLUME_SIDE} texels a side"),
            ));
        }
        let size = [width, height, noise.depth];
        if noise.kind == NoiseKind::Curl {
            let ways = noise.ways(width, height, noise.depth);
            return super::volume::made_of_colors(ways, size, wanted, artifact);
        }
        let gray = noise.texels(width, height, noise.depth);
        return super::volume::made_of_gray(gray, size, wanted, artifact);
    }

    if noise.kind == NoiseKind::Curl {
        let colors = image::RgbaImage::from_raw(width, height, noise.ways(width, height, 1))
            .ok_or_else(|| refused(source, "its texels are not as many as its size says"))?;
        return super::made(image::DynamicImage::ImageRgba8(colors), wanted, target, artifact);
    }

    let gray = image::GrayImage::from_raw(width, height, noise.texels(width, height, 1))
        .ok_or_else(|| refused(source, "its texels are not as many as its size says"))?;
    super::made(image::DynamicImage::ImageLuma8(gray), wanted, target, artifact)
}

/// The twelve directions from a cube's middle to the middles of its edges: Perlin's own
/// gradients for 3D noise (Ken Perlin, "Improving Noise", 2002).
const GRADIENTS: [[f32; 3]; 12] = [
    [1.0, 1.0, 0.0],
    [-1.0, 1.0, 0.0],
    [1.0, -1.0, 0.0],
    [-1.0, -1.0, 0.0],
    [1.0, 0.0, 1.0],
    [-1.0, 0.0, 1.0],
    [1.0, 0.0, -1.0],
    [-1.0, 0.0, -1.0],
    [0.0, 1.0, 1.0],
    [0.0, -1.0, 1.0],
    [0.0, 1.0, -1.0],
    [0.0, -1.0, -1.0],
];

/// A number for a lattice point, the same every time for the same point and seed and scattered
/// for the next: each coordinate mixed in, then the bits stirred.
fn hash(point: [u32; 3], seed: u32) -> u32 {
    let mut mixed = seed.wrapping_mul(0x9E37_79B1)
        ^ point[0].wrapping_mul(0x85EB_CA6B)
        ^ point[1].wrapping_mul(0xC2B2_AE35)
        ^ point[2].wrapping_mul(0x27D4_EB2F);
    mixed ^= mixed >> 15;
    mixed = mixed.wrapping_mul(0x2C1B_3C6D);
    mixed ^= mixed >> 12;
    mixed = mixed.wrapping_mul(0x297A_2D39);
    mixed ^ (mixed >> 15)
}

/// A number from 0 to 1 a hash stands for.
fn unit(hashed: u32) -> f32 {
    (hashed >> 8) as f32 / (1u32 << 24) as f32
}

/// The lattice point `cell` names, wrapped round `cells`.
fn wrapped(cell: [i64; 3], cells: [u32; 3]) -> [u32; 3] {
    core::array::from_fn(|axis| cell[axis].rem_euclid(i64::from(cells[axis])) as u32)
}

/// Perlin's smootherstep, which blends the lattice's corners with no crease at its planes.
fn fade(t: f32) -> f32 {
    t * t * t * (t * (t * 6.0 - 15.0) + 10.0)
}

/// The cell `point` is in, and how far into it, on each axis.
fn split(point: [f32; 3]) -> ([i64; 3], [f32; 3]) {
    let floor = point.map(f32::floor);
    (floor.map(|side| side as i64), core::array::from_fn(|axis| point[axis] - floor[axis]))
}

/// Gradient noise at `point`, in cells, on a lattice wrapping round `cells`: from 0 to 1.
fn perlin(point: [f32; 3], cells: [u32; 3], seed: u32) -> f32 {
    // Most of it lies within +/-0.75, which is spread over the whole range.
    (0.5 + gradients(point, cells, seed) / 1.5).clamp(0.0, 1.0)
}

/// Perlin's gradient noise at `point`, in cells, on a lattice wrapping round `cells`, as it is:
/// about -1 to 1, and none at each lattice point.
fn gradients(point: [f32; 3], cells: [u32; 3], seed: u32) -> f32 {
    let (cell, into) = split(point);
    let blend = into.map(fade);
    let mut total = 0.0;
    for corner in 0..8u32 {
        let offset: [u32; 3] = core::array::from_fn(|axis| (corner >> axis) & 1);
        let lattice =
            wrapped(core::array::from_fn(|axis| cell[axis] + i64::from(offset[axis])), cells);
        let gradient = GRADIENTS[(hash(lattice, seed) % 12) as usize];
        let reach: f32 =
            (0..3).map(|axis| gradient[axis] * (into[axis] - offset[axis] as f32)).sum();
        let weight: f32 = (0..3)
            .map(|axis| if offset[axis] == 1 { blend[axis] } else { 1.0 - blend[axis] })
            .product();
        total += weight * reach;
    }
    total
}

/// Value noise at `point`, in cells, on a lattice wrapping round `cells`: from 0 to 1.
fn value(point: [f32; 3], cells: [u32; 3], seed: u32) -> f32 {
    let (cell, into) = split(point);
    let blend = into.map(fade);
    let mut total = 0.0;
    for corner in 0..8u32 {
        let offset: [u32; 3] = core::array::from_fn(|axis| (corner >> axis) & 1);
        let lattice =
            wrapped(core::array::from_fn(|axis| cell[axis] + i64::from(offset[axis])), cells);
        let weight: f32 = (0..3)
            .map(|axis| if offset[axis] == 1 { blend[axis] } else { 1.0 - blend[axis] })
            .product();
        total += weight * unit(hash(lattice, seed));
    }
    total
}

/// Cellular noise at `point`, in cells, on a lattice wrapping round `cells`: a point scattered in
/// each cell, and the texel the brighter the nearer the nearest is, 1 on it and 0 a cell away.
fn cellular(point: [f32; 3], cells: [u32; 3], seed: u32) -> f32 {
    let (cell, _) = split(point);
    let mut nearest = f32::MAX;
    for neighbor in 0..27i64 {
        let step = [neighbor % 3 - 1, neighbor / 3 % 3 - 1, neighbor / 9 - 1];
        let near: [i64; 3] = core::array::from_fn(|axis| cell[axis] + step[axis]);
        let hashed = hash(wrapped(near, cells), seed);
        let scattered =
            [unit(hashed), unit(hash([hashed, 1, 0], seed)), unit(hash([hashed, 2, 0], seed))];
        let distance: f32 = (0..3)
            .map(|axis| {
                let apart = near[axis] as f32 + scattered[axis] - point[axis];
                apart * apart
            })
            .sum::<f32>()
            .sqrt();
        nearest = nearest.min(distance);
    }
    1.0 - nearest.min(1.0)
}
