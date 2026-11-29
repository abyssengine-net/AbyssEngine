//! The outline Physics 2D collides with a Tilemap's tiles by, and that casts their shadows: an
//! outline around the solid tiles, each tile filling the shape its slice gives, joined across
//! tiles.
//!
//! # A slice's shape
//!
//! A tile fills its whole cell ([`TileShape::Full`]), the visible part of its slice's art
//! ([`TileShape::Traced`]), or shapes drawn on the slice by hand ([`TileShape::Drawn`]), kept with
//! the slice in its image's sidecar. The visible part is each pixel of the slice whose alpha is
//! above a tenth, as a sprite is picked by its visible part (`crate::sprite::shape`), outlined
//! along its pixels' sides, holes included ([`SliceShape::traced`]). Each run of that outline
//! between two points where it meets the slice's sides is then simplified wherever no corner of
//! it is further than the smoothing from a straight line between them, the algorithm of D. H.
//! Douglas and T. K. Peucker ("Algorithms for the reduction of the number of points required to
//! represent a digitized line or its caricature", *The Canadian Cartographer* 10(2), 1973),
//! written from the paper, so a slope drawn as one-pixel steps collides as a slope, and the points
//! where the outline meets the slice's sides stay put, to meet its neighbors'.
//!
//! # Joined
//!
//! Each tile's shape is placed in its cell, mirrored as the tile is flipped, its corners on a grid
//! fine enough to hold every pixel of every shaped slice, at half a pixel ([`shaped_outline_of`]).
//! A line along a cell side is cut wherever another corner lies on that side, pairs of pieces
//! running opposite ways between the same corners (two tiles' sides where they touch) are
//! removed, and what remains is joined into loops with the solid on each line's left, so a column
//! of thin walls is one tall line with no seam for a sliding body to catch on. Where two loops
//! touch at a corner, the sharpest left turn keeps each to its own.
//!
//! A one-way tile collides along the top of its shape: each upward-facing line of it not covered
//! by another solid tile, joined where one ends as the next begins.

use bevy_math::{I64Vec2, IVec2, URect, UVec2, Vec2};
use bevy_platform::collections::{HashMap, HashSet};

use super::{Tile, TileCollision, TileOutline, Tiles};
use crate::{AbyssError, AbyssResult};

/// How far a Traced shape is straightened where its sidecar says nothing, in pixels: steps of a
/// pixel.
pub const DEFAULT_SMOOTHING: f32 = 1.0;

/// The finest a slice's pixels are placed among the tiles, each way: a slice of a size this does
/// not hold a whole number of times is placed to the nearest step.
const FINEST: u64 = 1 << 16;

/// What a tile of a slice fills of its cell, for Physics 2D to meet and its light to cast from.
#[derive(Clone, Debug, Default, PartialEq)]
pub enum TileShape {
    /// The whole cell.
    #[default]
    Full,
    /// What of the slice's art shows, its stair steps straightened up to `smoothing` pixels.
    Traced {
        /// How far from a straight line a corner may be, in the slice's pixels, and be
        /// straightened.
        smoothing: f32,
    },
    /// Shapes drawn on the slice, each filled: their corners in the slice's pixels, from its top
    /// left corner down, as the Sprite Editor shows them.
    Drawn(Vec<Vec<Vec2>>),
}

/// A shape in a tile's cell as the outline joins it: loops in its slice's pixels, `size` of them
/// across, from its bottom left corner up - the filled on each loop's left, so anticlockwise round
/// what is filled and clockwise round a hole.
#[derive(Clone, Debug, PartialEq)]
pub struct SliceShape {
    /// How many pixels the slice is across and up.
    pub size: UVec2,
    /// The loops round what it fills.
    pub loops: Vec<Vec<Vec2>>,
}

impl SliceShape {
    /// `shapes` drawn on a slice `size` pixels across, their corners from its top left corner down:
    /// each filled whichever way round it was drawn, no corner past the slice, and one of fewer
    /// than three corners, or of no area, left out.
    pub fn drawn(shapes: &[Vec<Vec2>], size: UVec2) -> Self {
        let most = size.as_vec2();
        let loops = shapes
            .iter()
            .map(|shape| {
                let mut corners: Vec<Vec2> = shape
                    .iter()
                    .map(|corner| {
                        let corner = corner.clamp(Vec2::ZERO, most);
                        Vec2::new(corner.x, most.y - corner.y)
                    })
                    .collect();
                if area(&corners) < 0.0 {
                    corners.reverse();
                }
                corners
            })
            .filter(|corners| corners.len() >= 3 && area(corners) != 0.0)
            .collect();
        Self { size, loops }
    }

    /// What of a slice `size` pixels across shows - `shows` saying of each of its pixels, by its
    /// column and its row from the top - outlined along the sides of its pixels and straightened
    /// by `smoothing`, as the module's notes say.
    pub fn traced(shows: impl Fn(u32, u32) -> bool, size: UVec2, smoothing: f32) -> Self {
        let (width, height) = (i64::from(size.x), i64::from(size.y));
        // A row at a time from the bottom.
        let shown: Vec<bool> = (0..size.y)
            .rev()
            .flat_map(|row| (0..size.x).map(move |column| (column, row)))
            .map(|(column, row)| shows(column, row))
            .collect();
        let on = |x: i64, y: i64| {
            x >= 0 && y >= 0 && x < width && y < height && shown[(y * width + x) as usize]
        };

        let mut edges = Vec::new();
        for y in 0..height {
            for x in 0..width {
                if !on(x, y) {
                    continue;
                }
                let corner = I64Vec2::new(x, y);
                if !on(x, y - 1) {
                    edges.push((corner, corner + I64Vec2::X));
                }
                if !on(x + 1, y) {
                    edges.push((corner + I64Vec2::X, corner + I64Vec2::ONE));
                }
                if !on(x, y + 1) {
                    edges.push((corner + I64Vec2::ONE, corner + I64Vec2::Y));
                }
                if !on(x - 1, y) {
                    edges.push((corner + I64Vec2::Y, corner));
                }
            }
        }

        let loops = joined(edges.into_iter().map(|(from, to)| (from, to, false)).collect())
            .into_iter()
            .map(|corners| smoothed(&corners, size, smoothing))
            .filter(|corners| corners.len() >= 3)
            .collect();
        Self { size, loops }
    }
}

/// What of a slice of an image shows, as [`SliceShape::traced`] outlines it, its loops' corners in
/// the slice's pixels from its top left corner down - anticlockwise round what shows as the picture
/// is seen, clockwise round a hole - read from `pixels`, four bytes a pixel a row at a time from
/// the top. `sizes` is the picture's width and height and its source's, which the picture may be
/// smaller than; `rect` the slice's x, y, width and height in the source's pixels from its top
/// left.
///
/// # Errors
///
/// [`AbyssError::InvalidSpriteSheet`] for pixels too few for the picture, a picture or source of no
/// size, a rectangle of nothing or past the source, or a smoothing not a number at or above zero.
pub fn trace_picture(
    pixels: &[u8],
    sizes: [u32; 4],
    rect: [u32; 4],
    smoothing: f32,
) -> AbyssResult<Vec<Vec<Vec2>>> {
    let invalid = |why: &str| AbyssError::InvalidSpriteSheet(why.to_owned());
    let (picture, source) = (UVec2::new(sizes[0], sizes[1]), UVec2::new(sizes[2], sizes[3]));
    let [x, y, width, height] = rect;
    let rect = URect::new(x, y, x.saturating_add(width), y.saturating_add(height));
    if picture.cmpeq(UVec2::ZERO).any() || source.cmpeq(UVec2::ZERO).any() {
        return Err(invalid("a picture or a source of no size has nothing to trace"));
    }
    if (pixels.len() as u64) < u64::from(picture.x) * u64::from(picture.y) * 4 {
        return Err(invalid("the pixels are fewer than the picture's"));
    }
    if rect.is_empty() || rect.max.x > source.x || rect.max.y > source.y {
        return Err(invalid("the slice is nothing, or reaches past its source"));
    }
    if !smoothing.is_finite() || smoothing < 0.0 {
        return Err(invalid("a smoothing is a number at or above zero"));
    }

    let scale = picture.as_vec2() / source.as_vec2();
    let shows = |column: u32, row: u32| {
        let at = (Vec2::new((rect.min.x + column) as f32, (rect.min.y + row) as f32) + 0.5) * scale;
        let x = (at.x as u32).min(picture.x - 1);
        let y = (at.y as u32).min(picture.y - 1);
        f32::from(pixels[((y * picture.x + x) * 4 + 3) as usize]) > crate::sprite::shape::SHOWN
    };

    let size = rect.size();
    let height = size.y as f32;
    Ok(SliceShape::traced(shows, size, smoothing)
        .loops
        .into_iter()
        .map(|corners| corners.into_iter().map(|at| Vec2::new(at.x, height - at.y)).collect())
        .collect())
}

/// The outline Physics 2D meets `tiles` by, each tile `tile_size` across, met as `collision` says
/// of its slice and filling its whole cell. See [`shaped_outline_of`].
pub fn outline_of(
    tiles: &Tiles,
    collision: impl Fn(u64) -> TileCollision,
    tile_size: Vec2,
) -> Vec<TileOutline> {
    shaped_outline_of(tiles, |slice| (collision(slice), None), tile_size)
}

/// The outline Physics 2D meets `tiles` by, each tile `tile_size` across, met as `met` says of its
/// slice and filling the shape it gives, or its whole cell for none - as the module's notes say.
///
/// Each region of solid tiles joined is a loop round it, the solid on each line's left - so a loop
/// goes anticlockwise round ground and clockwise round a hole in it - and two regions touching only
/// at a corner are two loops, each from its lowest corner, the leftmost of those, the lowest first.
/// The top of one-way tiles that no tile met covers is a line going left, the lowest first. A
/// straight run of a loop or a line is one piece: a floor of a hundred tiles is one edge, with no
/// seam between two tiles for what slides along it to catch on.
pub fn shaped_outline_of<'a>(
    tiles: &Tiles,
    met: impl Fn(u64) -> (TileCollision, Option<&'a SliceShape>),
    tile_size: Vec2,
) -> Vec<TileOutline> {
    let mut placed = Vec::new();
    let mut whole = [1u64, 1u64];
    let mut shaped = false;
    for (cell, tile) in tiles.iter() {
        let (collision, shape) = met(tile.slice);
        if collision == TileCollision::None {
            continue;
        }
        if let Some(shape) = shape {
            shaped = true;
            whole =
                [lcm(whole[0], u64::from(shape.size.x)), lcm(whole[1], u64::from(shape.size.y))];
        }
        placed.push((cell, tile, collision, shape));
    }

    // Half a pixel of every slice shaped a whole number of steps, or a cell a step with none.
    let quantum = if shaped {
        I64Vec2::new((whole[0] * 2).min(FINEST) as i64, (whole[1] * 2).min(FINEST) as i64)
    } else {
        I64Vec2::ONE
    };
    let place = |corner: I64Vec2| (corner.as_dvec2() / quantum.as_dvec2()).as_vec2() * tile_size;

    let mut solid = Vec::new();
    let mut every = Vec::new();
    for &(cell, tile, collision, shape) in &placed {
        let one_way = collision == TileCollision::OneWay;
        let from = every.len();
        placed_edges(cell, tile, shape, quantum, one_way, &mut every);
        if !one_way {
            solid.extend_from_slice(&every[from..]);
        }
    }

    let mut outlines: Vec<TileOutline> = joined(cut(solid, quantum))
        .into_iter()
        .map(|corners| TileOutline {
            points: corners.into_iter().map(place).collect(),
            closed: true,
            one_way: false,
        })
        .collect();

    // The tops of one-way tiles: what of them faces up once every tile met has covered what it
    // does, joined where one ends as the next begins, the lowest first.
    let tops: Vec<(I64Vec2, I64Vec2)> = cancelled(cut(every, quantum))
        .into_iter()
        .filter(|&(from, to, one_way)| one_way && to.x < from.x)
        .map(|(from, to, _)| (from, to))
        .collect();
    let mut lines = chained(tops);
    lines.sort_by_key(|line| line.last().map(|end| (end.y, end.x)));
    outlines.extend(lines.into_iter().map(|corners| TileOutline {
        points: corners.into_iter().map(place).collect(),
        closed: false,
        one_way: true,
    }));

    outlines
}

/// The least common multiple of two numbers above zero, no more than [`FINEST`].
fn lcm(a: u64, b: u64) -> u64 {
    let (mut x, mut y) = (a.max(1), b.max(1));
    while y != 0 {
        (x, y) = (y, x % y);
    }
    (a.max(1) / x).saturating_mul(b.max(1)).min(FINEST)
}

/// Pushes onto `into` the lines round what a tile of `shape` at `cell` fills, flipped as `tile`
/// says, on a grid of `quantum` steps a cell, each saying whether it is a one-way tile's.
fn placed_edges(
    cell: IVec2,
    tile: Tile,
    shape: Option<&SliceShape>,
    quantum: I64Vec2,
    one_way: bool,
    into: &mut Vec<(I64Vec2, I64Vec2, bool)>,
) {
    let origin = cell.as_i64vec2() * quantum;
    let Some(shape) = shape else {
        let corners = [
            origin,
            origin + I64Vec2::new(quantum.x, 0),
            origin + quantum,
            origin + I64Vec2::new(0, quantum.y),
        ];
        for at in 0..4 {
            into.push((corners[at], corners[(at + 1) % 4], one_way));
        }
        return;
    };

    let size = shape.size.as_dvec2();
    for points in &shape.loops {
        let mut corners: Vec<I64Vec2> = points
            .iter()
            .map(|point| {
                let mut point = point.as_dvec2();
                if tile.flip_x {
                    point.x = size.x - point.x;
                }
                if tile.flip_y {
                    point.y = size.y - point.y;
                }
                let step = (point / size * quantum.as_dvec2()).round();
                origin + I64Vec2::new(step.x as i64, step.y as i64)
            })
            .collect();
        // Flipped one way, a loop goes round the other way; turned back, the filled stays left.
        if tile.flip_x != tile.flip_y {
            corners.reverse();
        }
        for at in 0..corners.len() {
            into.push((corners[at], corners[(at + 1) % corners.len()], one_way));
        }
    }
}

/// `edges` with each along a side of a cell - a line of a whole number of cells, on a grid of
/// `quantum` steps a cell - cut wherever another's corner is on that side.
fn cut(edges: Vec<(I64Vec2, I64Vec2, bool)>, quantum: I64Vec2) -> Vec<(I64Vec2, I64Vec2, bool)> {
    let upright = |x: i64| x.rem_euclid(quantum.x) == 0;
    let level = |y: i64| y.rem_euclid(quantum.y) == 0;

    // Every corner on each such line: up an upright one by its X, along a level one by its Y.
    let mut ups: HashMap<i64, Vec<i64>> = HashMap::default();
    let mut alongs: HashMap<i64, Vec<i64>> = HashMap::default();
    for &(from, to, _) in &edges {
        for corner in [from, to] {
            if upright(corner.x) {
                ups.entry(corner.x).or_default().push(corner.y);
            }
            if level(corner.y) {
                alongs.entry(corner.y).or_default().push(corner.x);
            }
        }
    }
    for corners in ups.values_mut().chain(alongs.values_mut()) {
        corners.sort_unstable();
        corners.dedup();
    }

    let mut pieces = Vec::with_capacity(edges.len());
    for (from, to, one_way) in edges {
        let (line, along_x) = if from.x == to.x && upright(from.x) {
            (ups.get(&from.x), false)
        } else if from.y == to.y && level(from.y) {
            (alongs.get(&from.y), true)
        } else {
            pieces.push((from, to, one_way));
            continue;
        };
        let Some(line) = line else {
            pieces.push((from, to, one_way));
            continue;
        };

        let (start, end) = if along_x { (from.x, to.x) } else { (from.y, to.y) };
        let (low, high) = (start.min(end), start.max(end));
        let inside =
            &line[line.partition_point(|&at| at <= low)..line.partition_point(|&at| at < high)];
        let at = |position: i64| {
            if along_x { I64Vec2::new(position, from.y) } else { I64Vec2::new(from.x, position) }
        };
        let mut previous = from;
        let mut step = |position: i64| {
            let next = at(position);
            pieces.push((previous, next, one_way));
            previous = next;
        };
        if start < end {
            inside.iter().copied().for_each(&mut step);
        } else {
            inside.iter().rev().copied().for_each(&mut step);
        }
        pieces.push((previous, to, one_way));
    }
    pieces
}

/// `edges` with each pair running opposite ways between the same corners taken out, and any
/// going nowhere; each saying whether it is a one-way tile's.
fn cancelled(edges: Vec<(I64Vec2, I64Vec2, bool)>) -> Vec<(I64Vec2, I64Vec2, bool)> {
    // How many of each run each way, a one-way tile's and a solid one's.
    let mut kept: HashMap<(I64Vec2, I64Vec2), [u32; 2]> = HashMap::default();
    for (from, to, one_way) in edges {
        if from == to {
            continue;
        }
        if let Some(back) = kept.get_mut(&(to, from)) {
            let which = if back[0] > 0 { 0 } else { 1 };
            back[which] -= 1;
            if *back == [0, 0] {
                kept.remove(&(to, from));
            }
            continue;
        }
        kept.entry((from, to)).or_default()[usize::from(one_way)] += 1;
    }

    let mut left: Vec<_> = kept
        .into_iter()
        .flat_map(|((from, to), [solid, one_way])| {
            core::iter::repeat_n((from, to, false), solid as usize)
                .chain(core::iter::repeat_n((from, to, true), one_way as usize))
        })
        .collect();
    left.sort_unstable_by_key(|&(from, to, one_way)| (from.y, from.x, to.y, to.x, one_way));
    left
}

/// The loops `edges` make once each pair running opposite ways is taken out, each from its lowest
/// corner, the leftmost of those, the lowest first; at a corner with more than one way on, the
/// sharpest turn left. Each straightened.
fn joined(edges: Vec<(I64Vec2, I64Vec2, bool)>) -> Vec<Vec<I64Vec2>> {
    let mut ends: HashMap<I64Vec2, Vec<I64Vec2>> = HashMap::default();
    for (from, to, _) in cancelled(edges) {
        ends.entry(from).or_default().push(to);
    }
    let mut starts: Vec<I64Vec2> = ends.keys().copied().collect();
    starts.sort_unstable_by_key(|corner| (corner.y, corner.x));

    let mut loops = Vec::new();
    for start in starts {
        while ends.get(&start).is_some_and(|ways| !ways.is_empty()) {
            let mut corners = vec![start];
            let mut at = start;
            let mut going: Option<I64Vec2> = None;
            while let Some(ways) = ends.get_mut(&at) {
                if ways.is_empty() {
                    break;
                }
                let pick = match going {
                    None => 0,
                    Some(way) => (0..ways.len())
                        .max_by(|&a, &b| {
                            turn(way, ways[a] - at).total_cmp(&turn(way, ways[b] - at))
                        })
                        .unwrap_or(0),
                };
                let next = ways.swap_remove(pick);
                going = Some(next - at);
                at = next;
                if at == start {
                    break;
                }
                corners.push(at);
            }

            let kept = straightened(&corners, true);
            if kept.len() >= 3 {
                loops.push(kept);
            }
        }
    }
    loops
}

/// How far left going on `next` turns from going `way`, in radians: a half turn back the least.
fn turn(way: I64Vec2, next: I64Vec2) -> f64 {
    let (way, next) = (way.as_dvec2(), next.as_dvec2());
    let (across, along) = (way.perp_dot(next), way.dot(next));
    if across == 0.0 && along < 0.0 { -core::f64::consts::PI } else { across.atan2(along) }
}

/// The lines `edges` make, each going on from where one ends as the next begins: from the corners
/// no edge ends at first, the lowest and leftmost first, then from what is left. Each straightened.
fn chained(edges: Vec<(I64Vec2, I64Vec2)>) -> Vec<Vec<I64Vec2>> {
    let mut next: HashMap<I64Vec2, Vec<I64Vec2>> = HashMap::default();
    let mut ended: HashSet<I64Vec2> = HashSet::default();
    for &(from, to) in &edges {
        next.entry(from).or_default().push(to);
        ended.insert(to);
    }
    let mut starts: Vec<I64Vec2> = next.keys().copied().collect();
    starts.sort_unstable_by_key(|corner| (ended.contains(corner), corner.y, corner.x));

    let mut lines = Vec::new();
    for start in starts {
        while next.get(&start).is_some_and(|ways| !ways.is_empty()) {
            let mut corners = vec![start];
            let mut at = start;
            while let Some(to) = next.get_mut(&at).and_then(Vec::pop) {
                corners.push(to);
                at = to;
            }
            lines.push(straightened(&corners, false));
        }
    }
    lines
}

/// `corners` with every one between two lines going the same way taken out; a loop's first and
/// last too, where it is `closed`.
fn straightened(corners: &[I64Vec2], closed: bool) -> Vec<I64Vec2> {
    let count = corners.len();
    if count < 3 {
        return corners.to_vec();
    }
    let turns = |at: usize| {
        let (before, after) = (corners[(at + count - 1) % count], corners[(at + 1) % count]);
        let (into, out) = (corners[at] - before, after - corners[at]);
        let across =
            i128::from(into.x) * i128::from(out.y) - i128::from(into.y) * i128::from(out.x);
        let along = i128::from(into.x) * i128::from(out.x) + i128::from(into.y) * i128::from(out.y);
        across != 0 || along < 0
    };
    (0..count)
        .filter(|&at| (!closed && (at == 0 || at == count - 1)) || turns(at))
        .map(|at| corners[at])
        .collect()
}

/// A loop of whole pixels round what shows of a slice `size` pixels across, straightened between
/// the corners on the slice's sides wherever no corner is further than `smoothing` from the line.
fn smoothed(corners: &[I64Vec2], size: UVec2, smoothing: f32) -> Vec<Vec2> {
    let points: Vec<Vec2> = corners.iter().map(|corner| corner.as_vec2()).collect();
    let count = points.len();
    if smoothing <= 0.0 || count <= 3 {
        return points;
    }

    // What stays: each corner on a side of the slice, or for a loop touching none, the first and
    // the corner furthest from it.
    let most = size.as_vec2();
    let on_side = |at: Vec2| at.x == 0.0 || at.y == 0.0 || at.x == most.x || at.y == most.y;
    let mut kept_at: Vec<usize> = (0..count).filter(|&at| on_side(points[at])).collect();
    if kept_at.len() < 2 {
        let first = kept_at.first().copied().unwrap_or(0);
        let furthest = (0..count)
            .max_by(|&a, &b| {
                points[a]
                    .distance_squared(points[first])
                    .total_cmp(&points[b].distance_squared(points[first]))
            })
            .unwrap_or(first);
        if furthest == first {
            return points;
        }
        kept_at = vec![first.min(furthest), first.max(furthest)];
    }

    let mut keep = vec![false; count];
    for &at in &kept_at {
        keep[at] = true;
    }
    for (index, &from) in kept_at.iter().enumerate() {
        let to = kept_at[(index + 1) % kept_at.len()];
        let span = (to + count - from) % count;
        // Douglas and Peucker's: the corner furthest from the line kept where it is too far, and
        // each side of it tried again.
        let mut runs = vec![(0, span)];
        while let Some((low, high)) = runs.pop() {
            if high <= low + 1 {
                continue;
            }
            let (a, b) = (points[(from + low) % count], points[(from + high) % count]);
            let mut furthest = (0.0, low);
            for step in low + 1..high {
                let away = distance_to_line(points[(from + step) % count], a, b);
                if away > furthest.0 {
                    furthest = (away, step);
                }
            }
            if furthest.0 > smoothing {
                keep[(from + furthest.1) % count] = true;
                runs.push((low, furthest.1));
                runs.push((furthest.1, high));
            }
        }
    }

    let kept: Vec<Vec2> = (0..count).filter(|&at| keep[at]).map(|at| points[at]).collect();
    if kept.len() >= 3 && area(&kept) != 0.0 { kept } else { points }
}

/// How far `point` is from the line from `a` to `b`: from the nearest point of it.
fn distance_to_line(point: Vec2, a: Vec2, b: Vec2) -> f32 {
    let along = b - a;
    let length = along.length_squared();
    if length == 0.0 {
        return point.distance(a);
    }
    let share = ((point - a).dot(along) / length).clamp(0.0, 1.0);
    point.distance(a + along * share)
}

/// A loop's area, above zero where it goes anticlockwise.
fn area(corners: &[Vec2]) -> f32 {
    let count = corners.len();
    (0..count).map(|at| corners[at].perp_dot(corners[(at + 1) % count])).sum::<f32>() / 2.0
}
