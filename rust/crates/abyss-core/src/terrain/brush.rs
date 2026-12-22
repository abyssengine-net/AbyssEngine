//! Sculpting and painting a terrain in the editor: a stroke of a brush changes the terrain its file
//! holds in place, a step at a time, and ends as what the editor keeps for its undo.
//!
//! # A stroke
//!
//! [`begin`] keeps the terrain's heights, or its weights for Paint, as they were, and from then on
//! what the stroke has done to each sample is kept apart from them as a float: how far Raise or
//! Lower has moved it, how much of Flatten's, Set Height's or Paint's target it has taken. Each
//! step makes the sample again from the two, so steps however small add up, which they would not
//! rounded to the file's 16-bit heights and 8-bit weights each time. Smooth reads the ground as it
//! is, its target moving as it works. [`end`] says what the stroke changed, before and after, as a
//! rectangle of the file each ([`Ended`]), which the editor's undo puts back with
//! [`apply_region`].
//!
//! # Its steps
//!
//! [`stroke`] moves the brush from one place to another over some seconds: dabs [`SPACING`] of
//! its radius apart along the way, sharing the time, so a fast stroke leaves no gaps. A dab changes
//! the samples within its radius, all of it at its middle and less toward its edge as its falloff
//! says ([`reach`]), by time, so a brush held still keeps working, as fast at any frame rate: Raise
//! and Lower by [`RAISE_PER_SECOND`] of the terrain's full height, the others toward their target
//! by [`RATE`].
//!
//! The editor's alone: a game reads its terrains and never changes them.

use bevy_ecs::prelude::*;
use bevy_math::{Affine3A, UVec2, Vec2, Vec3};
use bevy_platform::collections::HashMap;

use super::data::{FULL, MAX_LAYERS, Region, TerrainData, normalized};
use super::{Changed, TerrainFiles, file_of, file_text, held_of, placed};
use crate::{AbyssError, AbyssResult};

/// How much of a terrain's full height Raise and Lower move the ground at a brush's middle in a
/// second, at full strength.
pub const RAISE_PER_SECOND: f32 = 0.25;

/// How fast Smooth, Flatten, Set Height and Paint go toward their target at a brush's middle, at
/// full strength: in a second, all but `e^-RATE` of the way.
pub const RATE: f32 = 8.0;

/// How far apart the dabs along a stroke's way are, in its radius.
pub const SPACING: f32 = 0.25;

/// The most dabs one step of a stroke makes, however far it goes.
pub const MOST_DABS: u32 = 64;

/// What a brush does. `#[repr(u32)]`, as the ABI numbers it.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum BrushTool {
    /// Lifts the ground.
    Raise = 0,
    /// Lowers the ground.
    Lower = 1,
    /// Evens the ground out, each sample toward the average around it.
    Smooth = 2,
    /// Levels the ground at the height where the stroke began.
    Flatten = 3,
    /// Levels the ground at the brush's height.
    SetHeight = 4,
    /// Paints the brush's layer.
    Paint = 5,
}

impl BrushTool {
    /// The tool the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::Raise, Self::Lower, Self::Smooth, Self::Flatten, Self::SetHeight, Self::Paint]
            .into_iter()
            .find(|tool| *tool as u32 == code)
    }

    /// Whether it changes the weights rather than the heights.
    pub fn paints(self) -> bool {
        self == Self::Paint
    }
}

/// How a brush works, besides which tool it is.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Brush {
    /// How far it reaches from its middle, in the world's units.
    pub radius: f32,
    /// How hard it works, 0 to 1.
    pub strength: f32,
    /// How much of its radius it fades over toward its edge, 0 to 1: none is a hard edge, all
    /// fades from its middle.
    pub falloff: f32,
    /// Set Height's height, in the terrain's own units above its lowest ground.
    pub height: f32,
    /// The layer Paint paints, the first 0.
    pub layer: u32,
}

/// What a stroke changed, for the editor: the rectangle of the file it changed, as it was and as
/// it is ([`apply_region`] puts either back), and the whole file as it is, to write.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Ended {
    /// The rectangle as it was.
    pub before: Vec<u8>,
    /// The rectangle as it is.
    pub after: Vec<u8>,
    /// The terrain's file as it is.
    pub written: Vec<u8>,
}

/// The stroke under way on each terrain file, by its identity.
#[derive(Resource, Default)]
pub(crate) struct TerrainStrokes(HashMap<[u64; 2], Stroke>);

/// A stroke under way; see the module's notes.
struct Stroke {
    tool: BrushTool,
    resolution: u32,
    /// The heights as they were, but for Paint.
    heights: Vec<u16>,
    /// The weights as they were, for Paint.
    weights: Vec<[u8; MAX_LAYERS]>,
    /// What the stroke has done to each sample, but for Smooth.
    amount: Vec<f32>,
    /// Flatten's height, 0 to 1, taken where its first dab was.
    target: Option<f32>,
    /// The samples it has changed.
    touched: Option<Region>,
}

/// A dab of a brush: its middle, in cells from the terrain's `(0, 0)` corner, how far it reaches
/// each way, in cells, and for how long it works.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Dab {
    middle: Vec2,
    radius: Vec2,
    seconds: f32,
}

/// How much of a dab reaches a sample `distance` radii from its middle: all of it within the part
/// of its radius that does not fade, then less along a smooth step, to none at its edge.
pub fn reach(distance: f32, falloff: f32) -> f32 {
    if distance >= 1.0 {
        return 0.0;
    }
    let hard = 1.0 - falloff.clamp(0.0, 1.0);
    if distance <= hard {
        return 1.0;
    }
    let t = (distance - hard) / (1.0 - hard);
    1.0 - t * t * (3.0 - 2.0 * t)
}

/// Begins a stroke of `tool` on the Terrain on `entity`, keeping what it changes as it was; one
/// under way on its file is left as it is, and replaced.
///
/// # Errors
///
/// Those of [`held_of`], and [`AbyssError::InvalidTerrain`] for a terrain that names no file of
/// its own yet: the editor makes it one first.
pub fn begin(world: &mut World, entity: Entity, tool: BrushTool) -> AbyssResult<()> {
    let file = file_of(world, entity)?;
    if file == [0; 2] {
        return Err(AbyssError::InvalidTerrain("it names no file to change yet".into()));
    }
    let held = held_of(world, entity)?;
    let data = &held.data;
    let stroke = Stroke {
        tool,
        resolution: data.resolution(),
        heights: if tool.paints() { Vec::new() } else { data.heights().to_vec() },
        weights: if tool.paints() { data.weights().to_vec() } else { Vec::new() },
        amount: if tool == BrushTool::Smooth {
            Vec::new()
        } else {
            vec![0.0; data.heights().len()]
        },
        target: None,
        touched: None,
    };
    world.get_resource_or_insert_with(TerrainStrokes::default).0.insert(file, stroke);
    Ok(())
}

/// Moves the stroke under way on the Terrain on `entity` from `from` to `to` in the world, over
/// `seconds`, the brush working as `brush` says; see the module's notes.
///
/// # Errors
///
/// [`AbyssError::InvalidTerrain`] for no stroke under way on its file, a brush of no size or a
/// layer past the most a terrain blends, and those of [`held_of`].
pub fn stroke(
    world: &mut World,
    entity: Entity,
    brush: Brush,
    from: Vec3,
    to: Vec3,
    seconds: f32,
) -> AbyssResult<()> {
    let (affine, size, file) = placed(world, entity)?;
    if !(brush.radius > 0.0 && brush.radius.is_finite()) {
        return Err(AbyssError::InvalidTerrain(format!(
            "a brush reaches some way, and {} is none",
            brush.radius
        )));
    }
    if brush.layer as usize >= MAX_LAYERS {
        return Err(AbyssError::InvalidTerrain(format!(
            "a terrain blends layers 0 to {}, and {} is none of them",
            MAX_LAYERS - 1,
            brush.layer
        )));
    }
    if !from.is_finite() || !to.is_finite() {
        return Err(AbyssError::InvalidTerrain("a brush goes from and to places".into()));
    }
    let seconds = if seconds.is_finite() { seconds.max(0.0) } else { 0.0 };
    let Some(mut strokes) = world.remove_resource::<TerrainStrokes>() else {
        return Err(no_stroke(file));
    };
    let done = (|| {
        let stroke = strokes.0.get_mut(&file).ok_or_else(|| no_stroke(file))?;
        let mut files = world.get_resource_mut::<TerrainFiles>().ok_or_else(|| no_stroke(file))?;
        let changed = files.edit(file, |data| {
            if data.resolution() != stroke.resolution {
                return Err(changed_under(file));
            }
            let mut changed = None::<Region>;
            for dab in dabs(affine, size, data.cells(), brush, from, to, seconds) {
                if let Some(region) = stroke.dab(data, brush, size, dab) {
                    changed = Some(changed.map_or(region, |all| all.union(region)));
                }
            }
            let paints = stroke.tool.paints();
            Ok(changed.map(|region| Changed { region, heights: !paints, weights: paints }))
        })?;
        if let Some(changed) = changed {
            stroke.touched =
                Some(stroke.touched.map_or(changed.region, |all| all.union(changed.region)));
        }
        Ok(())
    })();
    world.insert_resource(strokes);
    done
}

/// Ends the stroke under way on the Terrain on `entity`: what it changed, or `None` where it
/// changed nothing.
///
/// # Errors
///
/// [`AbyssError::InvalidTerrain`] for no stroke under way on its file, or one whose terrain was
/// held anew under it, and those of [`file_of`].
pub fn end(world: &mut World, entity: Entity) -> AbyssResult<Option<Ended>> {
    let file = file_of(world, entity)?;
    let stroke = take(world, file)?;
    let Some(region) = stroke.touched else {
        return Ok(None);
    };
    let held = world
        .get_resource::<TerrainFiles>()
        .and_then(|files| files.peek(file))
        .ok_or_else(|| no_stroke(file))?;
    let data = &held.data;
    if data.resolution() != stroke.resolution {
        return Err(changed_under(file));
    }
    let resolution = stroke.resolution;
    let (before, after) = if stroke.tool.paints() {
        (
            region_bytes(resolution, region, Part::Weights(&stroke.weights)),
            region_bytes(resolution, region, Part::Weights(data.weights())),
        )
    } else {
        (
            region_bytes(resolution, region, Part::Heights(&stroke.heights)),
            region_bytes(resolution, region, Part::Heights(data.heights())),
        )
    };
    if before == after {
        return Ok(None);
    }
    Ok(Some(Ended { before, after, written: data.written() }))
}

/// Ends the stroke under way on the Terrain on `entity`, putting what it changed back as it was.
///
/// # Errors
///
/// As [`end`].
pub fn cancel(world: &mut World, entity: Entity) -> AbyssResult<()> {
    let file = file_of(world, entity)?;
    let stroke = take(world, file)?;
    let Some(region) = stroke.touched else {
        return Ok(());
    };
    let mut files = world.get_resource_mut::<TerrainFiles>().ok_or_else(|| no_stroke(file))?;
    files.edit(file, |data| {
        if data.resolution() != stroke.resolution {
            return Err(changed_under(file));
        }
        let res = data.resolution();
        let (heights, weights) = data.parts_mut();
        for at in region.indices(res) {
            if stroke.tool.paints() {
                weights[at] = stroke.weights[at];
            } else {
                heights[at] = stroke.heights[at];
            }
        }
        let paints = stroke.tool.paints();
        Ok(Some(Changed { region, heights: !paints, weights: paints }))
    })?;
    Ok(())
}

/// Puts `bytes`, a rectangle of a terrain's file as [`Ended`] holds one, into the terrain `file`
/// holds, in place: an undo's or a redo's. The whole file as it then is, to write.
///
/// # Errors
///
/// [`AbyssError::InvalidTerrain`] for bytes that are no rectangle of a terrain, one of another
/// resolution or reaching past its edge, and for a file not held.
pub fn apply_region(world: &mut World, file: [u64; 2], bytes: &[u8]) -> AbyssResult<Vec<u8>> {
    let (resolution, region, values) = read_region(bytes)?;
    let mut files = world.get_resource_mut::<TerrainFiles>().ok_or_else(|| not_held(file))?;
    files.edit(file, |data| {
        if data.resolution() != resolution {
            return Err(AbyssError::InvalidTerrain(format!(
                "the change is of a terrain {resolution} samples a side, and its file holds one \
                 {} a side",
                data.resolution()
            )));
        }
        let (heights, weights) = data.parts_mut();
        let paints = match &values {
            Values::Heights(given) => {
                for (at, height) in region.indices(resolution).zip(given) {
                    heights[at] = *height;
                }
                false
            }
            Values::Weights(given) => {
                for (at, weight) in region.indices(resolution).zip(given) {
                    weights[at] = *weight;
                }
                true
            }
        };
        Ok(Some(Changed { region, heights: !paints, weights: paints }))
    })?;
    files.peek(file).map(|held| held.data.written()).ok_or_else(|| not_held(file))
}

impl Stroke {
    /// Makes `dab` on `data`, a terrain `size` across, high and long; the samples it reached, or
    /// `None` where it is off the terrain or changed none of them, so a brush with nothing left to
    /// do, such as Lower on the ground at its lowest, makes no edit.
    fn dab(
        &mut self,
        data: &mut TerrainData,
        brush: Brush,
        size: Vec3,
        dab: Dab,
    ) -> Option<Region> {
        let res = data.resolution();
        let last = Vec2::splat((res - 1) as f32);
        let low = (dab.middle - dab.radius).ceil().max(Vec2::ZERO);
        let high = (dab.middle + dab.radius).floor().min(last);
        if low.x > high.x || low.y > high.y {
            return None;
        }
        let region = Region { from: low.as_uvec2(), to: high.as_uvec2() };
        let strength = brush.strength.clamp(0.0, 1.0);
        let reached = |i: u32, j: u32| {
            let offset = (Vec2::new(i as f32, j as f32) - dab.middle) / dab.radius;
            reach(offset.length(), brush.falloff)
        };
        // How much of the way to a target a sample reached all the way goes in this dab.
        let toward = |reached: f32| 1.0 - (-RATE * strength * reached * dab.seconds).exp();
        let full = f32::from(u16::MAX);
        let row = res as usize;
        let mut changed = false;
        match self.tool {
            BrushTool::Raise | BrushTool::Lower => {
                let sign = if self.tool == BrushTool::Raise { 1.0 } else { -1.0 };
                let step = sign * RAISE_PER_SECOND * strength * dab.seconds;
                let (heights, _) = data.parts_mut();
                each(region, |i, j| {
                    let at = j as usize * row + i as usize;
                    let was = f32::from(self.heights[at]) / full;
                    let amount = (self.amount[at] + step * reached(i, j)).clamp(-was, 1.0 - was);
                    self.amount[at] = amount;
                    changed |= set(&mut heights[at], ((was + amount) * full).round() as u16);
                });
            }
            BrushTool::Flatten | BrushTool::SetHeight => {
                let target = if self.tool == BrushTool::SetHeight {
                    (brush.height / size.y.max(f32::EPSILON)).clamp(0.0, 1.0)
                } else {
                    *self.target.get_or_insert_with(|| data.height_at(dab.middle))
                };
                let (heights, _) = data.parts_mut();
                each(region, |i, j| {
                    let at = j as usize * row + i as usize;
                    let taken = self.amount[at] + (1.0 - self.amount[at]) * toward(reached(i, j));
                    self.amount[at] = taken;
                    let was = f32::from(self.heights[at]) / full;
                    changed |= set(
                        &mut heights[at],
                        ((was + (target - was) * taken) * full).round() as u16,
                    );
                });
            }
            BrushTool::Paint => {
                let layer = brush.layer as usize;
                let (_, weights) = data.parts_mut();
                each(region, |i, j| {
                    let at = j as usize * row + i as usize;
                    let taken = self.amount[at] + (1.0 - self.amount[at]) * toward(reached(i, j));
                    self.amount[at] = taken;
                    let was = self.weights[at];
                    let mut blended: [f32; MAX_LAYERS] =
                        std::array::from_fn(|index| f32::from(was[index]) * (1.0 - taken));
                    blended[layer] += taken * f32::from(FULL);
                    changed |= set(&mut weights[at], normalized(blended));
                });
            }
            BrushTool::Smooth => changed = smooth(data, region, dab, |i, j| toward(reached(i, j))),
        }
        changed.then_some(region)
    }
}

/// Sets `value` to `to`: whether that changed it.
fn set<T: PartialEq>(value: &mut T, to: T) -> bool {
    let changed = *value != to;
    *value = to;
    changed
}

/// Smooths `region` of `data`'s heights: each sample toward the average of the square around it
/// as far as `toward` says, the square an eighth of the dab's radius out, a sample at least;
/// every average from the ground as it was before the dab. Whether it changed any height.
fn smooth(
    data: &mut TerrainData,
    region: Region,
    dab: Dab,
    toward: impl Fn(u32, u32) -> f32,
) -> bool {
    let res = data.resolution();
    let out = ((dab.radius.min_element() / 8.0).round() as u32).max(1);
    let area = region.grown(out, res);
    let (wide, long) = (area.width() as usize, area.length() as usize);
    // Sums of the heights from the area's corner to each sample, for any square's in four reads.
    let mut sums = vec![0u64; (wide + 1) * (long + 1)];
    for y in 0..long {
        let mut along = 0u64;
        for x in 0..wide {
            along += u64::from(
                data.height(i64::from(area.from.x) + x as i64, i64::from(area.from.y) + y as i64),
            );
            sums[(y + 1) * (wide + 1) + x + 1] = sums[y * (wide + 1) + x + 1] + along;
        }
    }
    let row = res as usize;
    let (heights, _) = data.parts_mut();
    let mut changed = false;
    each(region, |i, j| {
        // The square around the sample, within the area: within the grid, as the area is.
        let low = UVec2::new(i, j).saturating_sub(UVec2::splat(out)).max(area.from) - area.from;
        let high = (UVec2::new(i, j) + out).min(area.to) - area.from;
        let (x0, y0, x1, y1) =
            (low.x as usize, low.y as usize, high.x as usize + 1, high.y as usize + 1);
        let total = sums[y1 * (wide + 1) + x1] + sums[y0 * (wide + 1) + x0]
            - sums[y0 * (wide + 1) + x1]
            - sums[y1 * (wide + 1) + x0];
        let count = ((x1 - x0) * (y1 - y0)) as f64;
        let average = (total as f64 / count) as f32;
        let at = j as usize * row + i as usize;
        let was = f32::from(heights[at]);
        changed |= set(&mut heights[at], (was + (average - was) * toward(i, j)).round() as u16);
    });
    changed
}

/// Calls `visit` with each sample of `region`, row by row along X.
fn each(region: Region, mut visit: impl FnMut(u32, u32)) {
    for j in region.from.y..=region.to.y {
        for i in region.from.x..=region.to.x {
            visit(i, j);
        }
    }
}

/// The dabs of a brush going from `from` to `to` in the world over `seconds`, on a terrain `affine`
/// places, `size` across, high and long, of `cells` cells a side: [`SPACING`] of its radius apart
/// along the way, the last at `to`, sharing the time, up to [`MOST_DABS`].
fn dabs(
    affine: Affine3A,
    size: Vec3,
    cells: u32,
    brush: Brush,
    from: Vec3,
    to: Vec3,
    seconds: f32,
) -> Vec<Dab> {
    // The world's units in the terrain's own, across: its entity's scale along X and Z, averaged,
    // as a brush is round in the world.
    let scale = (affine.matrix3.x_axis.length() + affine.matrix3.z_axis.length()) / 2.0;
    let radius = brush.radius / scale.max(f32::EPSILON);
    let cells = cells as f32;
    let per_cell = Vec2::new(cells / size.x.max(f32::EPSILON), cells / size.z.max(f32::EPSILON));
    let inverse = affine.inverse();
    let (start, end) = (inverse.transform_point3(from), inverse.transform_point3(to));
    let way = Vec2::new(end.x - start.x, end.z - start.z).length();
    let count = (way / (radius * SPACING)).ceil().clamp(1.0, MOST_DABS as f32) as u32;
    (1..=count)
        .map(|step| {
            let at = start.lerp(end, step as f32 / count as f32);
            Dab {
                middle: Vec2::new(
                    at.x / size.x.max(f32::EPSILON) + 0.5,
                    at.z / size.z.max(f32::EPSILON) + 0.5,
                ) * cells,
                radius: per_cell * radius,
                seconds: seconds / count as f32,
            }
        })
        .collect()
}

/// The stroke under way on `file`, taken.
fn take(world: &mut World, file: [u64; 2]) -> AbyssResult<Stroke> {
    world
        .get_resource_mut::<TerrainStrokes>()
        .and_then(|mut strokes| strokes.0.remove(&file))
        .ok_or_else(|| no_stroke(file))
}

/// The error for no stroke under way on `file`.
fn no_stroke(file: [u64; 2]) -> AbyssError {
    AbyssError::InvalidTerrain(format!("no stroke is under way on its file {}", file_text(file)))
}

/// The error for a stroke on `file` whose terrain was held anew, of another resolution, under it.
fn changed_under(file: [u64; 2]) -> AbyssError {
    AbyssError::InvalidTerrain(format!(
        "its file {} was made another resolution during the stroke",
        file_text(file)
    ))
}

/// The error for `file` not held.
fn not_held(file: [u64; 2]) -> AbyssError {
    AbyssError::InvalidTerrain(format!("its file {} is not read yet", file_text(file)))
}

/// Which of a terrain's values a rectangle of it holds, all of them.
enum Part<'a> {
    Heights(&'a [u16]),
    Weights(&'a [[u8; MAX_LAYERS]]),
}

/// A rectangle's values, read back.
enum Values {
    Heights(Vec<u16>),
    Weights(Vec<[u8; MAX_LAYERS]>),
}

/// What a rectangle of heights starts with.
const HEIGHTS: u8 = 1;

/// What a rectangle of weights starts with.
const WEIGHTS: u8 = 2;

/// The bytes before a rectangle's compressed values: what it holds, the resolution, and its
/// corners.
const REGION_HEADER: usize = 1 + 4 * 5;

/// `region` of a terrain `resolution` samples a side, its values taken from `part`: what it holds,
/// then the resolution and its corners, little-endian `u32`s, then its values row by row,
/// compressed as one LZ4 block with its length before it, as the file's are.
fn region_bytes(resolution: u32, region: Region, part: Part<'_>) -> Vec<u8> {
    let samples = (region.width() * region.length()) as usize;
    let (kind, values) = match part {
        Part::Heights(all) => {
            let mut values = Vec::with_capacity(samples * 2);
            for at in region.indices(resolution) {
                values.extend_from_slice(&all[at].to_le_bytes());
            }
            (HEIGHTS, values)
        }
        Part::Weights(all) => {
            let mut values = Vec::with_capacity(samples * MAX_LAYERS);
            for at in region.indices(resolution) {
                values.extend_from_slice(&all[at]);
            }
            (WEIGHTS, values)
        }
    };
    let mut bytes = Vec::with_capacity(REGION_HEADER + values.len() / 4);
    bytes.push(kind);
    for word in [resolution, region.from.x, region.from.y, region.to.x, region.to.y] {
        bytes.extend_from_slice(&word.to_le_bytes());
    }
    bytes.extend_from_slice(&lz4_flex::block::compress_prepend_size(&values));
    bytes
}

/// A rectangle as [`region_bytes`] writes one: its terrain's resolution, where it is, and its
/// values.
fn read_region(bytes: &[u8]) -> AbyssResult<(u32, Region, Values)> {
    let invalid = |why: &str| AbyssError::InvalidTerrain(format!("the change {why}"));
    if bytes.len() < REGION_HEADER {
        return Err(invalid("is cut short"));
    }
    let word =
        |at: usize| u32::from_le_bytes([bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]]);
    let resolution = word(1);
    super::data::check_resolution(resolution)?;
    let region = Region { from: UVec2::new(word(5), word(9)), to: UVec2::new(word(13), word(17)) };
    if region.from.cmpgt(region.to).any() || region.to.cmpge(UVec2::splat(resolution)).any() {
        return Err(invalid("reaches past the terrain's edge"));
    }
    let values = lz4_flex::block::decompress_size_prepended(&bytes[REGION_HEADER..])
        .map_err(|error| invalid(&format!("cannot be read: {error}")))?;
    let samples = (region.width() * region.length()) as usize;
    match bytes[0] {
        HEIGHTS if values.len() == samples * 2 => Ok((
            resolution,
            region,
            Values::Heights(
                values.as_chunks::<2>().0.iter().map(|&pair| u16::from_le_bytes(pair)).collect(),
            ),
        )),
        WEIGHTS if values.len() == samples * MAX_LAYERS => {
            Ok((resolution, region, Values::Weights(values.as_chunks::<MAX_LAYERS>().0.to_vec())))
        }
        HEIGHTS | WEIGHTS => Err(invalid("is cut short")),
        _ => Err(invalid("is not a terrain's")),
    }
}
