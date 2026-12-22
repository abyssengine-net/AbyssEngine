//! A terrain's heights and its layers' weights, as its file keeps them and as they are read.
//!
//! # The grid
//!
//! A terrain is a square grid of samples, as many a side as its resolution says, one of
//! [`RESOLUTIONS`]: one more than a power of two, so its cells halve evenly into the squares its
//! levels of detail draw. Sample `(i, j)` is `i` along X and `j` along Z, `(0, 0)` at the terrain's
//! corner toward -X and -Z, so a picture of its heights, its top row first, is the terrain seen
//! from above with -Z up. Each holds a height, 0 to 65535 for the terrain's ground to its full
//! height, and a weight for each of its layers ([`MAX_LAYERS`]), 0 to 255, together 255.
//!
//! Between samples, a cell is two triangles parted by the diagonal from its `(i, j)` corner to its
//! `(i + 1, j + 1)` one: what [`TerrainData::height_at`] reads, what is drawn up close, and what
//! Jolt's height field makes of the same samples (Jolt 5.6.0,
//! `Jolt/Physics/Collision/Shape/HeightFieldShape.cpp`, the picture in `CalculateActiveEdges`).
//!
//! # Its file
//!
//! [`TerrainData::written`] and [`TerrainData::read`]: [`MAGIC`], the format's version, the
//! resolution and how many weight maps follow, each a little-endian `u32`, then, compressed as one
//! LZ4 block with its length before it, every height as a little-endian `u16`, row by row from
//! `(0, 0)`, then one map of four layers' weights a sample, or two where any of layers 5 to 8 has
//! weight anywhere. LZ4 because every build reads it, as a pack's entries are read (`crate::pack`).

use bevy_math::{UVec2, Vec2, Vec3};

use crate::{AbyssError, AbyssResult};

/// A terrain file's extension.
pub const EXTENSION: &str = "abyterrain";

/// What a terrain file starts with.
pub const MAGIC: &[u8; 8] = b"ABYTERRN";

/// The version of the file's format this engine writes and reads.
pub const VERSION: u32 = 1;

/// The samples a side a terrain may have.
pub const RESOLUTIONS: [u32; 5] = [129, 257, 513, 1025, 2049];

/// The samples a side of a terrain with no file yet, and of one made.
pub const DEFAULT_RESOLUTION: u32 = 513;

/// The most layers a terrain blends: two maps of four weights a sample.
pub const MAX_LAYERS: usize = 8;

/// A full weight.
pub const FULL: u8 = 255;

/// The bytes before the compressed part.
const HEADER: usize = 8 + 4 * 3;

/// A rectangle of a terrain's samples, from its corner nearest `(0, 0)` to its farthest, both in
/// it: what an edit changes, and what is drawn again of it.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct Region {
    /// Its first sample along X and along Z.
    pub from: UVec2,
    /// Its last sample along X and along Z.
    pub to: UVec2,
}

impl Region {
    /// Every sample of a terrain of `resolution` samples a side.
    pub fn whole(resolution: u32) -> Self {
        Self { from: UVec2::ZERO, to: UVec2::splat(resolution - 1) }
    }

    /// How many samples along X.
    pub fn width(self) -> u32 {
        self.to.x - self.from.x + 1
    }

    /// How many samples along Z.
    pub fn length(self) -> u32 {
        self.to.y - self.from.y + 1
    }

    /// The smallest rectangle holding both.
    #[must_use]
    pub fn union(self, other: Self) -> Self {
        Self { from: self.from.min(other.from), to: self.to.max(other.to) }
    }

    /// It and `by` samples more on each side, kept within a grid of `resolution` samples a side.
    #[must_use]
    pub fn grown(self, by: u32, resolution: u32) -> Self {
        Self {
            from: self.from.saturating_sub(UVec2::splat(by)),
            to: (self.to + by).min(UVec2::splat(resolution - 1)),
        }
    }

    /// Its samples' places in a grid `resolution` samples a side, row by row along X.
    pub fn indices(self, resolution: u32) -> impl Iterator<Item = usize> {
        let res = resolution as usize;
        (self.from.y as usize..=self.to.y as usize).flat_map(move |j| {
            (self.from.x as usize..=self.to.x as usize).map(move |i| j * res + i)
        })
    }
}

/// A terrain's heights and its layers' weights. See the module's notes.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct TerrainData {
    resolution: u32,
    heights: Vec<u16>,
    weights: Vec<[u8; MAX_LAYERS]>,
}

impl TerrainData {
    /// A flat terrain of `resolution` samples a side, at its lowest, all of it its first layer.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a resolution not among [`RESOLUTIONS`].
    pub fn flat(resolution: u32) -> AbyssResult<Self> {
        check_resolution(resolution)?;
        let samples = (resolution as usize).pow(2);
        let mut first = [0; MAX_LAYERS];
        first[0] = FULL;
        Ok(Self { resolution, heights: vec![0; samples], weights: vec![first; samples] })
    }

    /// A terrain of `resolution` samples a side holding `heights` and `weights`, row by row.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a resolution not among [`RESOLUTIONS`], or lists of
    /// another length than it has samples.
    pub fn new(
        resolution: u32,
        heights: Vec<u16>,
        weights: Vec<[u8; MAX_LAYERS]>,
    ) -> AbyssResult<Self> {
        check_resolution(resolution)?;
        let samples = (resolution as usize).pow(2);
        if heights.len() != samples || weights.len() != samples {
            return Err(AbyssError::InvalidTerrain(format!(
                "{resolution} samples a side are {samples} samples, and {} heights and {} weights \
                 were given",
                heights.len(),
                weights.len()
            )));
        }
        Ok(Self { resolution, heights, weights })
    }

    /// How many samples a side it has.
    pub fn resolution(&self) -> u32 {
        self.resolution
    }

    /// How many cells a side it has: one less than its samples.
    pub fn cells(&self) -> u32 {
        self.resolution - 1
    }

    /// Its heights, row by row from `(0, 0)`.
    pub fn heights(&self) -> &[u16] {
        &self.heights
    }

    /// Its weights, a layer's each, row by row from `(0, 0)`.
    pub fn weights(&self) -> &[[u8; MAX_LAYERS]] {
        &self.weights
    }

    /// The height of sample `(i, j)`, each kept within the grid.
    pub fn height(&self, i: i64, j: i64) -> u16 {
        let last = i64::from(self.resolution) - 1;
        let (i, j) = (i.clamp(0, last) as usize, j.clamp(0, last) as usize);
        self.heights[j * self.resolution as usize + i]
    }

    /// Its heights and weights to change in place, row by row from `(0, 0)`: what a brush does.
    #[cfg(feature = "editor")]
    pub(crate) fn parts_mut(&mut self) -> (&mut [u16], &mut [[u8; MAX_LAYERS]]) {
        (&mut self.heights, &mut self.weights)
    }

    /// Whether any of layers 5 to 8 has weight anywhere, which takes a second map of weights.
    pub fn uses_second_map(&self) -> bool {
        self.weights.iter().any(|weights| weights[4..].iter().any(|&weight| weight != 0))
    }

    /// Whether any of layers 5 to 8 has weight in `region`.
    pub fn uses_second_map_in(&self, region: Region) -> bool {
        region
            .indices(self.resolution)
            .any(|at| self.weights[at][4..].iter().any(|&weight| weight != 0))
    }

    /// The height at `at`, in cells from the `(0, 0)` corner, 0 at the ground and 1 at the
    /// terrain's full height: on the cell's triangles, as it is drawn up close (the module's
    /// notes). A place off the grid reads the edge's nearest height.
    pub fn height_at(&self, at: Vec2) -> f32 {
        let cells = self.cells() as f32;
        let at = at.clamp(Vec2::ZERO, Vec2::splat(cells));
        let corner = at.floor().min(Vec2::splat(cells - 1.0));
        let (fx, fz) = (at.x - corner.x, at.y - corner.y);
        let (i, j) = (corner.x as i64, corner.y as i64);
        let h = |di: i64, dj: i64| f32::from(self.height(i + di, j + dj)) / f32::from(u16::MAX);
        if fx >= fz {
            // The triangle (i, j), (i + 1, j), (i + 1, j + 1).
            h(0, 0) + fx * (h(1, 0) - h(0, 0)) + fz * (h(1, 1) - h(1, 0))
        } else {
            // The triangle (i, j), (i, j + 1), (i + 1, j + 1).
            h(0, 0) + fz * (h(0, 1) - h(0, 0)) + fx * (h(1, 1) - h(0, 1))
        }
    }

    /// Which way is up at sample `(i, j)` of a terrain `size` across, high and long, in its own
    /// space: from the slope between its neighbors on each side, as its normals are drawn.
    pub fn sample_normal(&self, i: i64, j: i64, size: Vec3) -> Vec3 {
        let cells = self.cells() as f32;
        let step = Vec2::new(size.x / cells, size.z / cells);
        let h = |i: i64, j: i64| f32::from(self.height(i, j)) / f32::from(u16::MAX) * size.y;
        let last = i64::from(self.resolution) - 1;
        let (left, right) = ((i - 1).max(0), (i + 1).min(last));
        let (near, far) = ((j - 1).max(0), (j + 1).min(last));
        let along_x = (h(right, j) - h(left, j)) / (step.x * (right - left).max(1) as f32);
        let along_z = (h(i, far) - h(i, near)) / (step.y * (far - near).max(1) as f32);
        Vec3::new(-along_x, 1.0, -along_z).normalize()
    }

    /// Which way is up at `at`, in cells from the `(0, 0)` corner, of a terrain `size` across,
    /// high and long, in its own space: its four samples' normals blended.
    pub fn normal_at(&self, at: Vec2, size: Vec3) -> Vec3 {
        let (corner, f) = self.bilinear(at);
        let n = |di: i64, dj: i64| self.sample_normal(corner.0 + di, corner.1 + dj, size);
        let near = n(0, 0).lerp(n(1, 0), f.x);
        let far = n(0, 1).lerp(n(1, 1), f.x);
        near.lerp(far, f.y).normalize_or(Vec3::Y)
    }

    /// Each layer's weight at `at`, in cells from the `(0, 0)` corner, 0 to 1: its four samples'
    /// blended.
    pub fn weights_at(&self, at: Vec2) -> [f32; MAX_LAYERS] {
        let (corner, f) = self.bilinear(at);
        let res = self.resolution as usize;
        let last = i64::from(self.resolution) - 1;
        let w = |di: i64, dj: i64| {
            let (i, j) =
                ((corner.0 + di).clamp(0, last) as usize, (corner.1 + dj).clamp(0, last) as usize);
            self.weights[j * res + i]
        };
        let (a, b, c, d) = (w(0, 0), w(1, 0), w(0, 1), w(1, 1));
        std::array::from_fn(|layer| {
            let near = f32::from(a[layer]) * (1.0 - f.x) + f32::from(b[layer]) * f.x;
            let far = f32::from(c[layer]) * (1.0 - f.x) + f32::from(d[layer]) * f.x;
            (near * (1.0 - f.y) + far * f.y) / f32::from(FULL)
        })
    }

    /// The cell `at` is in, and how far into it, each way, kept within the grid.
    fn bilinear(&self, at: Vec2) -> ((i64, i64), Vec2) {
        let cells = self.cells() as f32;
        let at = at.clamp(Vec2::ZERO, Vec2::splat(cells));
        let corner = at.floor().min(Vec2::splat(cells - 1.0));
        ((corner.x as i64, corner.y as i64), at - corner)
    }

    /// The same ground at `resolution` samples a side: each new sample's height and weights read
    /// where it falls on the old grid, heights on its triangles and weights blended.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a resolution not among [`RESOLUTIONS`].
    pub fn resampled(&self, resolution: u32) -> AbyssResult<Self> {
        check_resolution(resolution)?;
        if resolution == self.resolution {
            return Ok(self.clone());
        }
        let scale = self.cells() as f32 / (resolution - 1) as f32;
        let res = resolution as usize;
        let mut heights = Vec::with_capacity(res * res);
        let mut weights = Vec::with_capacity(res * res);
        for j in 0..res {
            for i in 0..res {
                let at = Vec2::new(i as f32, j as f32) * scale;
                heights.push((self.height_at(at) * f32::from(u16::MAX)).round() as u16);
                weights.push(normalized(self.weights_at(at)));
            }
        }
        Ok(Self { resolution, heights, weights })
    }

    /// The same weights with `heights` in place of these, as many as it has samples.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for another count of heights than it has samples.
    pub fn with_heights(&self, heights: Vec<u16>) -> AbyssResult<Self> {
        Self::new(self.resolution, heights, self.weights.clone())
    }

    /// The same, with layer `layer`'s weight given to the layers left, each in proportion to what
    /// it had, and the layers after it a place earlier; all of it the first layer's where none of
    /// the others had any.
    pub fn without_layer(&self, layer: usize) -> Self {
        let weights = self
            .weights
            .iter()
            .map(|held| {
                let mut kept = [0.0f32; MAX_LAYERS];
                let mut place = 0;
                for (index, &weight) in held.iter().enumerate() {
                    if index != layer {
                        kept[place] = f32::from(weight);
                        place += 1;
                    }
                }
                if kept.iter().all(|&weight| weight == 0.0) {
                    kept[0] = 1.0;
                }
                normalized(kept)
            })
            .collect();
        Self { resolution: self.resolution, heights: self.heights.clone(), weights }
    }

    /// Where a ray from `origin` going `direction` first meets the ground of a terrain `size`
    /// across, high and long, all in its own space, whose middle is its origin: how far along the
    /// direction, in its lengths. `None` where it misses, and where it starts below the ground.
    pub fn ray_hit(&self, origin: Vec3, direction: Vec3, size: Vec3) -> Option<f32> {
        let cells = self.cells() as f32;
        let half = Vec3::new(size.x, 0.0, size.z) / 2.0;
        // In cells across, and in the terrain's heights, 0 to 1, up.
        let scale = Vec3::new(cells / size.x, 1.0 / size.y.max(f32::EPSILON), cells / size.z);
        let way = direction * scale;
        let bounds = Vec3::new(cells, 1.0, cells);
        let far = (origin + half) * scale;
        // Measured from where the ray enters the grid's box rather than from its origin, which can
        // be millions of lengths away: the Scene view's orthographic camera casts its rays from as
        // far behind it as its far plane is in front. At such distances an f32 keeps too little for
        // the cells' tests to meet ground lying on the box's floor.
        let (into, _) = slab(far, way, bounds)?;
        let skip = into.max(0.0);
        let start = far + way * skip;
        let (enter, leave) = slab(start, way, bounds)?;

        // Cell by cell along the ray's way across, from where it enters the grid's box to where
        // it leaves, each cell's two triangles tested.
        let mut t = enter.max(0.0);
        let flat = Vec2::new(way.x, way.z);
        let at = start + way * t;
        let mut cell = (
            (at.x.floor().clamp(0.0, cells - 1.0)) as i64,
            (at.z.floor().clamp(0.0, cells - 1.0)) as i64,
        );
        let step = (if flat.x >= 0.0 { 1 } else { -1 }, if flat.y >= 0.0 { 1 } else { -1 });
        let last = cells as i64 - 1;
        loop {
            if let Some(hit) = self.cell_hit(cell, start, way, t, leave) {
                return Some(skip + hit);
            }
            // The next cell the ray goes into, by which of its sides it leaves through first.
            let next_x = if flat.x.abs() > f32::EPSILON {
                ((cell.0 + i64::from(step.0 > 0)) as f32 - start.x) / way.x
            } else {
                f32::INFINITY
            };
            let next_z = if flat.y.abs() > f32::EPSILON {
                ((cell.1 + i64::from(step.1 > 0)) as f32 - start.z) / way.z
            } else {
                f32::INFINITY
            };
            t = next_x.min(next_z);
            if t > leave || !t.is_finite() {
                return None;
            }
            if next_x <= next_z {
                cell.0 += step.0;
            } else {
                cell.1 += step.1;
            }
            if cell.0 < 0 || cell.1 < 0 || cell.0 > last || cell.1 > last {
                return None;
            }
        }
    }

    /// Where a ray from `start` going `way`, in cells and heights, meets cell `cell`'s triangles,
    /// between `from` and `to` along it.
    fn cell_hit(
        &self,
        cell: (i64, i64),
        start: Vec3,
        way: Vec3,
        from: f32,
        to: f32,
    ) -> Option<f32> {
        let (i, j) = cell;
        let point = |di: i64, dj: i64| {
            Vec3::new(
                (i + di) as f32,
                f32::from(self.height(i + di, j + dj)) / f32::from(u16::MAX),
                (j + dj) as f32,
            )
        };
        let (a, b, c, d) = (point(0, 0), point(1, 0), point(0, 1), point(1, 1));
        [triangle_hit(start, way, a, b, d), triangle_hit(start, way, a, c, d)]
            .into_iter()
            .flatten()
            .filter(|&t| t >= from - 1e-4 && t <= to + 1e-4)
            .reduce(f32::min)
    }

    /// The file this is: see the module's notes.
    pub fn written(&self) -> Vec<u8> {
        let maps = if self.uses_second_map() { 2 } else { 1 };
        let samples = self.heights.len();
        let mut body = Vec::with_capacity(samples * (2 + 4 * maps));
        for height in &self.heights {
            body.extend_from_slice(&height.to_le_bytes());
        }
        for map in 0..maps {
            for weights in &self.weights {
                body.extend_from_slice(&weights[map * 4..map * 4 + 4]);
            }
        }
        let mut written = Vec::with_capacity(HEADER + body.len() / 4);
        written.extend_from_slice(MAGIC);
        written.extend_from_slice(&VERSION.to_le_bytes());
        written.extend_from_slice(&self.resolution.to_le_bytes());
        written.extend_from_slice(&(maps as u32).to_le_bytes());
        written.extend_from_slice(&lz4_flex::block::compress_prepend_size(&body));
        written
    }

    /// The terrain a file holds, as [`written`](Self::written) writes one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for bytes that are no terrain's, of a version this engine
    /// does not read, or cut short.
    pub fn read(bytes: &[u8]) -> AbyssResult<Self> {
        let invalid = |why: &str| AbyssError::InvalidTerrain(format!("the file {why}"));
        if bytes.len() < HEADER || &bytes[..8] != MAGIC {
            return Err(invalid("is not a terrain's"));
        }
        let word = |at: usize| {
            u32::from_le_bytes([bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]])
        };
        let version = word(8);
        if version != VERSION {
            return Err(invalid(&format!(
                "is of version {version}, and this engine reads version {VERSION}"
            )));
        }
        let resolution = word(12);
        check_resolution(resolution)?;
        let maps = word(16) as usize;
        if !(1..=2).contains(&maps) {
            return Err(invalid(&format!("has {maps} weight maps, and holds 1 or 2")));
        }
        let body = lz4_flex::block::decompress_size_prepended(&bytes[HEADER..])
            .map_err(|error| invalid(&format!("cannot be read: {error}")))?;
        let samples = (resolution as usize).pow(2);
        if body.len() != samples * (2 + 4 * maps) {
            return Err(invalid("is cut short"));
        }
        let (height_bytes, weight_bytes) = body.split_at(samples * 2);
        let heights =
            height_bytes.as_chunks::<2>().0.iter().map(|&pair| u16::from_le_bytes(pair)).collect();
        let mut weights = vec![[0u8; MAX_LAYERS]; samples];
        for (map, part) in weight_bytes.chunks_exact(samples * 4).enumerate() {
            for (held, four) in weights.iter_mut().zip(part.as_chunks::<4>().0) {
                held[map * 4..map * 4 + 4].copy_from_slice(four);
            }
        }
        Ok(Self { resolution, heights, weights })
    }
}

/// Whether `resolution` is one a terrain may have.
///
/// # Errors
///
/// [`AbyssError::InvalidTerrain`] where it is not.
pub fn check_resolution(resolution: u32) -> AbyssResult<()> {
    if RESOLUTIONS.contains(&resolution) {
        Ok(())
    } else {
        Err(AbyssError::InvalidTerrain(format!(
            "{resolution} samples a side is none of {RESOLUTIONS:?}"
        )))
    }
}

/// Weights as bytes that together make [`FULL`], from any that are not all zero: rounded, what
/// rounding left over given to the heaviest.
pub fn normalized(weights: [f32; MAX_LAYERS]) -> [u8; MAX_LAYERS] {
    let total: f32 = weights.iter().map(|weight| weight.max(0.0)).sum();
    if total <= 0.0 {
        let mut first = [0; MAX_LAYERS];
        first[0] = FULL;
        return first;
    }
    let mut bytes = weights.map(|weight| (weight.max(0.0) / total * f32::from(FULL)).round() as u8);
    let sum: i32 = bytes.iter().map(|&byte| i32::from(byte)).sum();
    let heaviest = (0..MAX_LAYERS).max_by_key(|&layer| bytes[layer]).unwrap_or(0);
    bytes[heaviest] = (i32::from(bytes[heaviest]) + i32::from(FULL) - sum).clamp(0, 255) as u8;
    bytes
}

/// Where a ray from `start` going `way` is inside the box from zero to `size`: from and to, along
/// it; `None` where it never is, or only behind its start.
fn slab(start: Vec3, way: Vec3, size: Vec3) -> Option<(f32, f32)> {
    let mut enter = f32::NEG_INFINITY;
    let mut leave = f32::INFINITY;
    for axis in 0..3 {
        let (from, along, top) = (start[axis], way[axis], size[axis]);
        if along.abs() < f32::EPSILON {
            if from < 0.0 || from > top {
                return None;
            }
            continue;
        }
        let (a, b) = ((0.0 - from) / along, (top - from) / along);
        enter = enter.max(a.min(b));
        leave = leave.min(a.max(b));
    }
    (enter <= leave && leave >= 0.0).then_some((enter, leave))
}

/// Where a ray from `start` going `way` crosses the triangle `a`, `b`, `c` from above, along it;
/// Moller and Trumbore's test.
fn triangle_hit(start: Vec3, way: Vec3, a: Vec3, b: Vec3, c: Vec3) -> Option<f32> {
    let (ab, ac) = (b - a, c - a);
    let p = way.cross(ac);
    let det = ab.dot(p);
    if det.abs() < 1e-12 {
        return None;
    }
    let inverse = 1.0 / det;
    let s = start - a;
    let u = s.dot(p) * inverse;
    if !(-1e-5..=1.0 + 1e-5).contains(&u) {
        return None;
    }
    let q = s.cross(ab);
    let v = way.dot(q) * inverse;
    if v < -1e-5 || u + v > 1.0 + 1e-5 {
        return None;
    }
    let t = ac.dot(q) * inverse;
    (t >= 0.0).then_some(t)
}

#[cfg(feature = "editor")]
pub use heights_files::{HeightsFormat, export_heights, import_heights};

/// Heights read from and written to the files other tools make: in the editor alone.
#[cfg(feature = "editor")]
mod heights_files {
    use super::{RESOLUTIONS, TerrainData};
    use crate::{AbyssError, AbyssResult};

    /// A file of heights other tools read and write. `#[repr(u32)]`, as the ABI numbers it.
    #[repr(u32)]
    #[derive(Clone, Copy, Debug, PartialEq, Eq)]
    pub enum HeightsFormat {
        /// A grayscale PNG, 16 bits a pixel; one of 8 bits, or in color, is read by its red.
        Png = 0,
        /// Raw 16-bit heights, little-endian, row by row: a square of them, no header.
        Raw = 1,
    }

    impl HeightsFormat {
        /// The format the ABI numbers `code`, if it numbers one.
        pub fn from_code(code: u32) -> Option<Self> {
            [Self::Png, Self::Raw].into_iter().find(|format| *format as u32 == code)
        }
    }

    /// `data` with the heights `bytes` holds in `format` in place of its own: at the file's
    /// resolution where that is one a terrain may have, its weights resampled to it, and otherwise
    /// resampled to `data`'s.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a file that is not a picture, a raw file that is not a
    /// square of heights, or a picture that is not square.
    pub fn import_heights(
        data: &TerrainData,
        bytes: &[u8],
        format: HeightsFormat,
    ) -> AbyssResult<TerrainData> {
        let (side, heights) = match format {
            HeightsFormat::Png => {
                let picture = image::load_from_memory_with_format(bytes, image::ImageFormat::Png)
                    .map_err(|error| {
                    AbyssError::InvalidTerrain(format!("the picture cannot be read: {error}"))
                })?;
                if picture.width() != picture.height() {
                    return Err(AbyssError::InvalidTerrain(format!(
                        "the picture is {} by {}, and a terrain's heights are square",
                        picture.width(),
                        picture.height()
                    )));
                }
                (picture.width(), picture.to_luma16().into_raw())
            }
            HeightsFormat::Raw => {
                let count = bytes.len() / 2;
                let side = (count as f64).sqrt().round() as usize;
                if !bytes.len().is_multiple_of(2) || side * side != count || side < 2 {
                    return Err(AbyssError::InvalidTerrain(format!(
                        "{} bytes are no square of 16-bit heights",
                        bytes.len()
                    )));
                }
                let heights =
                    bytes.as_chunks::<2>().0.iter().map(|&pair| u16::from_le_bytes(pair)).collect();
                (side as u32, heights)
            }
        };

        let read = Read { side, heights };
        let resolution = if RESOLUTIONS.contains(&side) { side } else { data.resolution() };
        let weighted = data.resampled(resolution)?;
        let res = resolution as usize;
        let scale = (side - 1) as f32 / (resolution - 1) as f32;
        let mut heights = Vec::with_capacity(res * res);
        for j in 0..res {
            for i in 0..res {
                heights.push(read.at(i as f32 * scale, j as f32 * scale));
            }
        }
        weighted.with_heights(heights)
    }

    /// Heights read from another tool's file, `side` a side.
    struct Read {
        side: u32,
        heights: Vec<u16>,
    }

    impl Read {
        /// The height at `(x, z)` samples from its corner, blended from the four around it.
        fn at(&self, x: f32, z: f32) -> u16 {
            let last = self.side - 1;
            let (i, j) = ((x.floor() as u32).min(last), (z.floor() as u32).min(last));
            let (fx, fz) = (x - i as f32, z - j as f32);
            let h = |i: u32, j: u32| {
                f32::from(self.heights[(j.min(last) * self.side + i.min(last)) as usize])
            };
            let near = h(i, j) * (1.0 - fx) + h(i + 1, j) * fx;
            let far = h(i, j + 1) * (1.0 - fx) + h(i + 1, j + 1) * fx;
            (near * (1.0 - fz) + far * fz).round().clamp(0.0, f32::from(u16::MAX)) as u16
        }
    }

    /// `data`'s heights as a file of `format`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] where the picture cannot be written.
    pub fn export_heights(data: &TerrainData, format: HeightsFormat) -> AbyssResult<Vec<u8>> {
        match format {
            HeightsFormat::Raw => {
                Ok(data.heights().iter().flat_map(|height| height.to_le_bytes()).collect())
            }
            HeightsFormat::Png => {
                let side = data.resolution();
                let picture: image::ImageBuffer<image::Luma<u16>, Vec<u16>> =
                    image::ImageBuffer::from_raw(side, side, data.heights().to_vec()).ok_or_else(
                        || AbyssError::InvalidTerrain("the heights are not a square".into()),
                    )?;
                let mut written = std::io::Cursor::new(Vec::new());
                picture.write_to(&mut written, image::ImageFormat::Png).map_err(|error| {
                    AbyssError::InvalidTerrain(format!("the picture cannot be written: {error}"))
                })?;
                Ok(written.into_inner())
            }
        }
    }
}
