//! A blend space's mix: how much of what is drawn each of its clips is, by where one value or two
//! fall among the points its clips are placed at.
//!
//! # On a line
//!
//! The points are in the order of where they are. A value between two is shared between them, more
//! of the nearer; one before the first point is all the first's, and one past the last all the
//! last's. Of points at one place, the first in the list is the one played.
//!
//! # On a plane
//!
//! The points are joined into triangles - the Delaunay triangulation, which of the ways to join them
//! makes the fewest thin triangles - and a value inside one is shared between its three corners by
//! how near it is to each (its barycentric coordinates). A value outside them all is moved to the
//! nearest place on their edges and shared between that edge's two ends. Points all on one line
//! make no triangles, and are mixed as on a line, along it.
//!
//! The triangles are found by adding the points one at a time and joining each to the corners of
//! the triangles whose circles it falls in, as Bowyer and Watson each described it (A. Bowyer,
//! *Computing Dirichlet tessellations*, and D. F. Watson, *Computing the n-dimensional Delaunay
//! tessellation*, both The Computer Journal 24(2), 1981).

/// The most points a blend space may have.
pub const MOST_POINTS: usize = 64;

/// Each of `points`' share of the mix on a line at `at`, written to `out`, which is as long as
/// `points` and adds up to 1 where there is a point; see the module's notes. A value that is not a
/// number is taken as 0.
pub fn shares_on_line(points: &[f32], at: f32, out: &mut [f32]) {
    out.fill(0.0);
    let at = if at.is_nan() { 0.0 } else { at };
    let distinct = distinct_in_order(points);
    let (Some(&first), Some(&last)) = (distinct.first(), distinct.last()) else {
        return;
    };
    if at <= points[first] {
        out[first] = 1.0;
        return;
    }
    if at >= points[last] {
        out[last] = 1.0;
        return;
    }
    for pair in distinct.windows(2) {
        let (below, above) = (pair[0], pair[1]);
        if at < points[above] {
            let through = (at - points[below]) / (points[above] - points[below]);
            out[below] = 1.0 - through;
            out[above] = through;
            return;
        }
    }
}

/// The places of `points` in the order of where they are, the first of any at one place alone.
fn distinct_in_order(points: &[f32]) -> Vec<usize> {
    let mut order: Vec<usize> = (0..points.len()).filter(|&at| points[at].is_finite()).collect();
    order.sort_by(|&a, &b| points[a].total_cmp(&points[b]).then(a.cmp(&b)));
    order.dedup_by(|later, earlier| points[*later] == points[*earlier]);
    order
}

/// The triangles `points` are joined into, each by the places of its corners, turning
/// anticlockwise; none where there are fewer than three points not all on one line. Of points at
/// one place, the first in the list is the one joined. See the module's notes.
pub fn triangles(points: &[[f32; 2]]) -> Vec<[usize; 3]> {
    let distinct = distinct_on_plane(points);
    if distinct.len() < 3 {
        return Vec::new();
    }

    // Every point, and the three corners of a triangle far round them all.
    let mut corners: Vec<[f64; 2]> =
        distinct.iter().map(|&at| [f64::from(points[at][0]), f64::from(points[at][1])]).collect();
    let (mut low, mut high) = (corners[0], corners[0]);
    for corner in &corners {
        low = [low[0].min(corner[0]), low[1].min(corner[1])];
        high = [high[0].max(corner[0]), high[1].max(corner[1])];
    }
    let span = (high[0] - low[0]).max(high[1] - low[1]).max(1e-6);
    let middle = [(low[0] + high[0]) / 2.0, (low[1] + high[1]) / 2.0];
    let outer = corners.len();
    corners.push([middle[0] - 20.0 * span, middle[1] - span]);
    corners.push([middle[0] + 20.0 * span, middle[1] - span]);
    corners.push([middle[0], middle[1] + 20.0 * span]);

    let mut made: Vec<[usize; 3]> = vec![[outer, outer + 1, outer + 2]];
    for point in 0..outer {
        let at = corners[point];
        let (inside, kept): (Vec<[usize; 3]>, Vec<[usize; 3]>) = made
            .into_iter()
            .partition(|&[a, b, c]| in_circle(corners[a], corners[b], corners[c], at));
        made = kept;
        // The edges round the hole the triangles it falls in leave: those only one of them has, each
        // turning anticlockwise round its triangle, so the point, inside the hole, is on its left
        // and the triangle it makes with it turns anticlockwise too.
        let edges: Vec<[usize; 2]> =
            inside.iter().flat_map(|&[a, b, c]| [[a, b], [b, c], [c, a]]).collect();
        for &[a, b] in &edges {
            let shared =
                edges.iter().filter(|&&[c, d]| (c == a && d == b) || (c == b && d == a)).count();
            if shared == 1 {
                made.push([a, b, point]);
            }
        }
    }

    made.into_iter()
        .filter(|triangle| triangle.iter().all(|&corner| corner < outer))
        .filter(|&[a, b, c]| turn(corners[a], corners[b], corners[c]) > 1e-12 * span * span)
        .map(|[a, b, c]| [distinct[a], distinct[b], distinct[c]])
        .collect()
}

/// The places of `points` that are numbers, the first of any at one place alone, in the list's
/// order.
fn distinct_on_plane(points: &[[f32; 2]]) -> Vec<usize> {
    let mut distinct: Vec<usize> = Vec::with_capacity(points.len());
    for (at, point) in points.iter().enumerate() {
        if point.iter().all(|value| value.is_finite())
            && !distinct.iter().any(|&seen| points[seen] == *point)
        {
            distinct.push(at);
        }
    }
    distinct
}

/// Twice the area of the triangle `a`, `b`, `c`: more than zero turning anticlockwise.
fn turn(a: [f64; 2], b: [f64; 2], c: [f64; 2]) -> f64 {
    (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
}

/// Whether `d` is inside the circle through `a`, `b` and `c`, which turn anticlockwise.
fn in_circle(a: [f64; 2], b: [f64; 2], c: [f64; 2], d: [f64; 2]) -> bool {
    let [ax, ay] = [a[0] - d[0], a[1] - d[1]];
    let [bx, by] = [b[0] - d[0], b[1] - d[1]];
    let [cx, cy] = [c[0] - d[0], c[1] - d[1]];
    let det = (ax * ax + ay * ay) * (bx * cy - cx * by) - (bx * bx + by * by) * (ax * cy - cx * ay)
        + (cx * cx + cy * cy) * (ax * by - bx * ay);
    det > 0.0
}

/// Each of `points`' share of the mix on a plane at `at`, written to `out`, which is as long as
/// `points` and adds up to 1 where there is a point; `triangles` are as [`triangles`] made them of
/// these points. See the module's notes. A value that is not a number is taken as 0.
pub fn shares_on_plane(
    points: &[[f32; 2]],
    triangles: &[[usize; 3]],
    at: [f32; 2],
    out: &mut [f32],
) {
    out.fill(0.0);
    let at = at.map(|value| if value.is_nan() { 0.0 } else { value });
    let distinct = distinct_on_plane(points);
    match distinct.len() {
        0 => return,
        1 => {
            out[distinct[0]] = 1.0;
            return;
        }
        _ => {}
    }
    if triangles.is_empty() {
        along_their_line(points, &distinct, at, out);
        return;
    }

    let place = |at: usize| [f64::from(points[at][0]), f64::from(points[at][1])];
    let here = [f64::from(at[0]), f64::from(at[1])];
    for &[a, b, c] in triangles {
        let (pa, pb, pc) = (place(a), place(b), place(c));
        let area = turn(pa, pb, pc);
        if area <= 0.0 {
            continue;
        }
        let wa = turn(here, pb, pc) / area;
        let wb = turn(pa, here, pc) / area;
        let wc = 1.0 - wa - wb;
        if wa >= -1e-9 && wb >= -1e-9 && wc >= -1e-9 {
            let (wa, wb, wc) = (wa.max(0.0), wb.max(0.0), wc.max(0.0));
            let sum = wa + wb + wc;
            out[a] += (wa / sum) as f32;
            out[b] += (wb / sum) as f32;
            out[c] += (wc / sum) as f32;
            return;
        }
    }

    // Outside them all: the nearest place on an edge.
    let mut nearest: Option<(f64, usize, usize, f64)> = None;
    for &[a, b, c] in triangles {
        for (from, to) in [(a, b), (b, c), (c, a)] {
            let (start, end) = (place(from), place(to));
            let line = [end[0] - start[0], end[1] - start[1]];
            let length = line[0] * line[0] + line[1] * line[1];
            let through = if length > 0.0 {
                (((here[0] - start[0]) * line[0] + (here[1] - start[1]) * line[1]) / length)
                    .clamp(0.0, 1.0)
            } else {
                0.0
            };
            let on = [start[0] + line[0] * through, start[1] + line[1] * through];
            let away = (here[0] - on[0]).powi(2) + (here[1] - on[1]).powi(2);
            if nearest.is_none_or(|(best, ..)| away < best) {
                nearest = Some((away, from, to, through));
            }
        }
    }
    if let Some((_, from, to, through)) = nearest {
        out[from] += (1.0 - through) as f32;
        out[to] += through as f32;
    }
}

/// Points all on one line, mixed as on a line along it, from the first of them to the one furthest
/// from it.
fn along_their_line(points: &[[f32; 2]], distinct: &[usize], at: [f32; 2], out: &mut [f32]) {
    let origin = points[distinct[0]];
    let far = distinct
        .iter()
        .copied()
        .max_by(|&a, &b| {
            let away = |at: usize| {
                (points[at][0] - origin[0]).powi(2) + (points[at][1] - origin[1]).powi(2)
            };
            away(a).total_cmp(&away(b))
        })
        .unwrap_or(distinct[0]);
    let line = [points[far][0] - origin[0], points[far][1] - origin[1]];
    let along =
        |point: [f32; 2]| (point[0] - origin[0]) * line[0] + (point[1] - origin[1]) * line[1];
    let mut placed = vec![f32::NAN; points.len()];
    for &at in distinct {
        placed[at] = along(points[at]);
    }
    shares_on_line(&placed, along(at), out);
}

#[cfg(test)]
mod tests;
