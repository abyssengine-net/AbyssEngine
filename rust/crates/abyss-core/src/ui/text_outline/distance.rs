//! How far each pixel around a letter is from its edge, worked out from how much of each pixel the
//! letter covers: the exact squared distance transform of Felzenszwalb and Huttenlocher
//! ("Distance Transforms of Sampled Functions"), run once toward the letter and once away
//! from it, each pixel the letter covers in part starting as far from the edge as its coverage
//! says, so an edge between two pixels is found between them.

/// Further than any tile reaches, squared: a pixel no edge has been found near yet.
const FAR: f64 = 1e20;

/// How far each pixel of a `width` x `height` picture is outside the edge of the shape whose
/// coverage of each pixel, 0 to 1, `coverage` gives row by row: in pixels, below 0 inside it.
pub(crate) fn signed(coverage: &[f32], width: usize, height: usize) -> Vec<f32> {
    let count = width * height;
    debug_assert_eq!(coverage.len(), count);
    // To the shape from outside it, and to the outside from within it.
    let mut toward = vec![FAR; count];
    let mut away = vec![0.0; count];
    for (at, covered) in coverage.iter().enumerate() {
        let covered = f64::from(covered.clamp(0.0, 1.0));
        if covered >= 1.0 {
            toward[at] = 0.0;
            away[at] = FAR;
        } else if covered > 0.0 {
            // Half covered is on the edge; less is outside it by as much less, more inside.
            let outside = 0.5 - covered;
            toward[at] = if outside > 0.0 { outside * outside } else { 0.0 };
            away[at] = if outside < 0.0 { outside * outside } else { 0.0 };
        }
    }
    squared(&mut toward, width, height);
    squared(&mut away, width, height);
    toward.iter().zip(&away).map(|(toward, away)| (toward.sqrt() - away.sqrt()) as f32).collect()
}

/// Each pixel of a `spread` pixels wide border around a letter of `width` x `height` pixels, and of
/// the letter, as a tile stores how far it is from the letter's edge: a byte, 255 at `spread` inside
/// the edge, about 128 on it, and 0 from `spread` outside it on, so what is empty around a tile is
/// far from any letter. `alpha` is the letter's coverage of each of its pixels, row by row, 0 to 1.
pub(crate) fn tile(alpha: &[f32], width: usize, height: usize, spread: usize) -> Vec<u8> {
    let (wide, high) = (width + 2 * spread, height + 2 * spread);
    let mut coverage = vec![0.0; wide * high];
    for y in 0..height {
        let from = y * width;
        let to = (y + spread) * wide + spread;
        coverage[to..to + width].copy_from_slice(&alpha[from..from + width]);
    }
    let across = 2.0 * spread.max(1) as f32;
    signed(&coverage, wide, high)
        .into_iter()
        .map(|outside| ((0.5 - outside / across).clamp(0.0, 1.0) * 255.0).round() as u8)
        .collect()
}

/// Turns each value of a `width` x `height` grid, row by row, into the least, over every point, of
/// the point's value and its squared distance away: down each column, then along each row.
fn squared(grid: &mut [f64], width: usize, height: usize) {
    let most = width.max(height);
    let mut line = vec![0.0; most];
    let mut out = vec![0.0; most];
    let mut parabolas = vec![0usize; most];
    let mut bounds = vec![0.0; most + 1];
    for x in 0..width {
        for y in 0..height {
            line[y] = grid[y * width + x];
        }
        along(&line[..height], &mut out[..height], &mut parabolas, &mut bounds);
        for y in 0..height {
            grid[y * width + x] = out[y];
        }
    }
    for y in 0..height {
        let row = &mut grid[y * width..(y + 1) * width];
        line[..width].copy_from_slice(row);
        along(&line[..width], &mut out[..width], &mut parabolas, &mut bounds);
        row.copy_from_slice(&out[..width]);
    }
}

/// The one-dimensional transform of `values` into `out`: the lower envelope of the parabolas
/// rooted at each point at its value, `parabolas` and `bounds` held for it.
fn along(values: &[f64], out: &mut [f64], parabolas: &mut [usize], bounds: &mut [f64]) {
    let count = values.len();
    if count == 0 {
        return;
    }
    let mut last = 0usize;
    parabolas[0] = 0;
    bounds[0] = f64::NEG_INFINITY;
    bounds[1] = f64::INFINITY;
    for at in 1..count {
        let rooted = values[at] + (at * at) as f64;
        let mut meets;
        loop {
            let other = parabolas[last];
            meets = (rooted - (values[other] + (other * other) as f64))
                / (2.0 * (at as f64 - other as f64));
            // The first bound is below every point, so the envelope is never emptied.
            if meets <= bounds[last] {
                last -= 1;
            } else {
                break;
            }
        }
        last += 1;
        parabolas[last] = at;
        bounds[last] = meets;
        bounds[last + 1] = f64::INFINITY;
    }
    let mut on = 0usize;
    for (at, out) in out.iter_mut().enumerate() {
        while bounds[on + 1] < at as f64 {
            on += 1;
        }
        let root = parabolas[on];
        let away = at as f64 - root as f64;
        *out = away * away + values[root];
    }
}
