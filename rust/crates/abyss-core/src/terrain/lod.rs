//! Which squares of a terrain are drawn, and how finely: its levels of detail.
//!
//! # Patches
//!
//! A terrain is drawn as patches, each the same grid of [`PATCH`] by [`PATCH`] squares stretched
//! over a square of the terrain's cells: at level 0 one sample a step, at each level up twice as
//! many, so a patch of level `l` covers `PATCH << l` cells a side. Level 0's patches are the
//! leaves of a quadtree whose root, the coarsest level, covers the whole terrain.
//!
//! # Which, by distance
//!
//! Level `l` is drawn out to [`RANGE`] times its patch's width from the nearest of up to
//! [`CENTERS`] places - the cameras drawing it - and a patch is split into its four children
//! where any part of it is nearer than its children's range ([`select`]). The ranges double with
//! the levels, as the patches do, so about as many patches are drawn at each level, and a terrain
//! a thousand times larger costs a few levels more.
//!
//! # Without cracks or pops
//!
//! Over the last [`1.0 - MORPH`](MORPH) of its range, each point of a patch slides toward where
//! its parent's grid has it, all the way at the range's end, so a level fades into the next with
//! nothing popping, and a patch meets a coarser neighbor exactly: the shader does it, from the same
//! places and ranges as [`select`] (`TERRAIN_SHADER`, after Strugar's continuous distance-dependent
//! level of detail). A coarser neighbor is never split, so it is wholly past the finer one's range,
//! where the finer one has slid all the way; and its own points have not begun to slide while the
//! side they share is nearer than `MORPH` of its range, which a range of six patch widths keeps for
//! any side whose ground climbs less than about its width across the parent.

use bevy_math::{Vec2, Vec3};

use super::data::{Region, TerrainData};

/// How many squares a side a patch's grid has.
pub const PATCH: u32 = 16;

/// How far each level is drawn, in its patch's widths.
pub const RANGE: f32 = 6.0;

/// Where, along its range, a level begins to slide toward the next.
pub const MORPH: f32 = 0.8;

/// The most places a terrain is drawn finely around: one for each camera drawing it, the nearest
/// counting.
pub const CENTERS: usize = 4;

/// The most levels a terrain has, its largest's: `2048 / PATCH` leaves a side is eight.
pub const MAX_LEVELS: usize = 16;

/// A square of a terrain drawn as one patch: its level, and which of that level's squares it is,
/// counted from the `(0, 0)` corner along X and along Z.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash, PartialOrd, Ord)]
pub struct Patch {
    /// Its level, 0 the finest.
    pub level: u32,
    /// Which square along X.
    pub x: u32,
    /// Which square along Z.
    pub z: u32,
}

impl Patch {
    /// The patch as its shader reads it from the entity drawing it (Bevy's `MeshTag`): its level in
    /// the lowest four bits, then its square along X and along Z in twelve each.
    pub fn tag(self) -> u32 {
        self.level | (self.x << 4) | (self.z << 16)
    }

    /// The patch a tag says, as [`tag`](Self::tag) makes one.
    pub fn of_tag(tag: u32) -> Self {
        Self { level: tag & 0xF, x: (tag >> 4) & 0xFFF, z: (tag >> 16) & 0xFFF }
    }

    /// Its first cell along X and along Z, and how many cells a side it covers.
    pub fn cells(self) -> (u32, u32, u32) {
        let side = PATCH << self.level;
        (self.x * side, self.z * side, side)
    }
}

/// How many levels a terrain of `resolution` samples a side has: down from one patch over it all
/// to patches one sample a step.
pub fn levels(resolution: u32) -> u32 {
    let leaves = ((resolution - 1) / PATCH).max(1);
    leaves.ilog2() + 1
}

/// The lowest and highest heights under each square of each level, so a patch's box holds what it
/// draws, however its points slide, and is known without reading its samples.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct Bounds {
    /// Level by level, finest first, each square's lowest and highest heights, row by row.
    levels: Vec<Vec<(u16, u16)>>,
}

impl Bounds {
    /// The bounds of `data`'s squares.
    pub fn of(data: &TerrainData) -> Self {
        let count = levels(data.resolution());
        let leaves = (data.cells() / PATCH) as usize;
        let mut finest = Vec::with_capacity(leaves * leaves);
        for z in 0..leaves {
            for x in 0..leaves {
                finest.push(leaf(data, x, z));
            }
        }
        let mut all = vec![finest];
        let mut side = leaves;
        for _ in 1..count {
            let below = all.last().expect("the finest level is there");
            let next_side = (side / 2).max(1);
            let mut next = Vec::with_capacity(next_side * next_side);
            for z in 0..next_side {
                for x in 0..next_side {
                    next.push(parent(below, side, x, z));
                }
            }
            all.push(next);
            side = next_side;
        }
        Self { levels: all }
    }

    /// Makes the bounds of the squares holding a sample of `region` again from `data`, which
    /// changed there and nowhere else, at every level: a brush's step, with nothing else read.
    pub fn update(&mut self, data: &TerrainData, region: Region) {
        let leaves = (data.cells() / PATCH) as usize;
        if self.levels.first().is_none_or(|finest| finest.len() != leaves * leaves) {
            *self = Self::of(data);
            return;
        }
        // A leaf holds its PATCH + 1 samples a side, the last shared with the next leaf, so a
        // sample on a leaf's edge is in both.
        let first = |sample: u32| (sample.saturating_sub(1) / PATCH) as usize;
        let last = |sample: u32| ((sample / PATCH) as usize).min(leaves - 1);
        let (mut low_x, mut high_x) = (first(region.from.x), last(region.to.x));
        let (mut low_z, mut high_z) = (first(region.from.y), last(region.to.y));
        for z in low_z..=high_z {
            for x in low_x..=high_x {
                self.levels[0][z * leaves + x] = leaf(data, x, z);
            }
        }
        let mut side = leaves;
        for level in 1..self.levels.len() {
            let next_side = (side / 2).max(1);
            (low_x, high_x) = ((low_x / 2).min(next_side - 1), (high_x / 2).min(next_side - 1));
            (low_z, high_z) = ((low_z / 2).min(next_side - 1), (high_z / 2).min(next_side - 1));
            let (below, above) = self.levels.split_at_mut(level);
            let below = &below[level - 1];
            for z in low_z..=high_z {
                for x in low_x..=high_x {
                    above[0][z * next_side + x] = parent(below, side, x, z);
                }
            }
            side = next_side;
        }
    }

    /// How many levels it has.
    pub fn level_count(&self) -> u32 {
        self.levels.len() as u32
    }

    /// The lowest and highest heights under `patch`, 0 to 65535.
    pub fn of_patch(&self, patch: Patch) -> (u16, u16) {
        let level = &self.levels[patch.level as usize];
        let side = (level.len() as f64).sqrt().round() as u32;
        level[(patch.z * side + patch.x) as usize]
    }
}

/// The lowest and highest heights of leaf `(x, z)`'s samples.
fn leaf(data: &TerrainData, x: usize, z: usize) -> (u16, u16) {
    let (first_x, first_z) = (x * PATCH as usize, z * PATCH as usize);
    let mut low = u16::MAX;
    let mut high = 0;
    for j in first_z..=first_z + PATCH as usize {
        for i in first_x..=first_x + PATCH as usize {
            let height = data.height(i as i64, j as i64);
            low = low.min(height);
            high = high.max(height);
        }
    }
    (low, high)
}

/// The lowest and highest heights under square `(x, z)` of a level, from its children's on the
/// level `below` it, `side` squares a side.
fn parent(below: &[(u16, u16)], side: usize, x: usize, z: usize) -> (u16, u16) {
    let mut low = u16::MAX;
    let mut high = 0;
    for (dx, dz) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
        let (cx, cz) = ((x * 2 + dx).min(side - 1), (z * 2 + dz).min(side - 1));
        let (child_low, child_high) = below[cz * side + cx];
        low = low.min(child_low);
        high = high.max(child_high);
    }
    (low, high)
}

/// Where a terrain is, as its patches are placed and boxed: `size` across, high and long, its
/// middle at its origin, `cells` cells a side.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Ground {
    /// Its width along X, its full height and its length along Z.
    pub size: Vec3,
    /// How many cells a side it has.
    pub cells: u32,
}

impl Ground {
    /// The width of a cell along X and along Z.
    pub fn step(self) -> Vec2 {
        Vec2::new(self.size.x, self.size.z) / self.cells as f32
    }

    /// The box `patch` draws inside, in the terrain's own space: its square, from its lowest to
    /// its highest heights.
    pub fn patch_box(self, patch: Patch, bounds: &Bounds) -> (Vec3, Vec3) {
        let (first_x, first_z, side) = patch.cells();
        let step = self.step();
        let (low, high) = bounds.of_patch(patch);
        let corner = Vec2::new(-self.size.x, -self.size.z) / 2.0;
        let min = corner + Vec2::new(first_x as f32, first_z as f32) * step;
        let max = min + Vec2::splat(side as f32) * step;
        let height = |h: u16| f32::from(h) / f32::from(u16::MAX) * self.size.y;
        (Vec3::new(min.x, height(low), min.y), Vec3::new(max.x, height(high), max.y))
    }

    /// How far each level is drawn, finest first, in the terrain's own lengths; the coarsest's has
    /// no end.
    pub fn ranges(self, levels: u32) -> [f32; MAX_LEVELS] {
        let widest = self.step().max_element() * PATCH as f32;
        std::array::from_fn(|level| {
            if level + 1 >= levels as usize {
                f32::MAX
            } else {
                RANGE * widest * (1u32 << level) as f32
            }
        })
    }
}

/// The patches to draw of a terrain `ground` whose squares are `bounds`, around `centers` in its
/// own space: split where any part of a square is nearer the nearest of them than its children's
/// range. None of the places, the whole terrain at its coarsest.
pub fn select(ground: Ground, bounds: &Bounds, centers: &[Vec3]) -> Vec<Patch> {
    let levels = bounds.level_count();
    let ranges = ground.ranges(levels);
    let mut chosen = Vec::new();
    let root = Patch { level: levels - 1, x: 0, z: 0 };
    split(ground, bounds, centers, &ranges, root, &mut chosen);
    chosen
}

/// [`select`], from `patch` down.
fn split(
    ground: Ground,
    bounds: &Bounds,
    centers: &[Vec3],
    ranges: &[f32; MAX_LEVELS],
    patch: Patch,
    chosen: &mut Vec<Patch>,
) {
    if patch.level == 0 {
        chosen.push(patch);
        return;
    }
    let (min, max) = ground.patch_box(patch, bounds);
    let nearest = centers
        .iter()
        .map(|center| center.clamp(min, max).distance(*center))
        .fold(f32::INFINITY, f32::min);
    if nearest >= ranges[patch.level as usize - 1] {
        chosen.push(patch);
        return;
    }
    let level = patch.level - 1;
    for (dx, dz) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
        let child = Patch { level, x: patch.x * 2 + dx, z: patch.z * 2 + dz };
        split(ground, bounds, centers, ranges, child, chosen);
    }
}
