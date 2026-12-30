//! Making an image smaller in linear light: a texture brought down to its Max Size, and each of
//! its mipmaps made from the one above.
//!
//! **One resampler, three filters.** Each output texel is a weighted sum of the source texels
//! under a filter centered on it, the filter stretched by how much smaller the output is, the sum
//! taken across and then down. The box filter averages each two by two; the Kaiser filter is a
//! sinc under a Kaiser window, sharper as it shrinks; the Mitchell-Netravali filter is the cubic
//! a resize uses. Each is as NVIDIA Texture Tools defines it (`castano/nvidia-texture-tools` at
//! `aeddd65`, `src/nvimage/Filter.cpp:157-160`, `:217-227` and `:257-259`, public domain), with its
//! defaults: a Kaiser filter three texels wide, its alpha 4 and its stretch 1
//! (`src/nvtt/InputOptions.cpp:111-113`, MIT), and a Mitchell filter with B and C a third each.

use core::f32::consts::PI;

use bevy_color::Srgba;

/// The filter an output texel is a weighted sum of its source under.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum Filter {
    /// One over its half texel each side: an average.
    Box,
    /// A Kaiser-windowed sinc, three texels each side.
    Kaiser,
    /// A Mitchell-Netravali cubic, two texels each side.
    Mitchell,
}

const KAISER_WIDTH: f32 = 3.0;
const KAISER_ALPHA: f32 = 4.0;
const KAISER_STRETCH: f32 = 1.0;
const MITCHELL_B: f32 = 1.0 / 3.0;
const MITCHELL_C: f32 = 1.0 / 3.0;

impl Filter {
    /// How far each side of its center it reaches, in texels of the output.
    fn support(self) -> f32 {
        match self {
            Self::Box => 0.5,
            Self::Kaiser => KAISER_WIDTH,
            Self::Mitchell => 2.0,
        }
    }

    /// Its weight `x` output texels from its center.
    pub(super) fn evaluate(self, x: f32) -> f32 {
        match self {
            Self::Box => {
                if x.abs() <= 0.5 {
                    1.0
                } else {
                    0.0
                }
            }
            Self::Kaiser => {
                let t = x / KAISER_WIDTH;
                let inside = 1.0 - t * t;
                if inside < 0.0 {
                    0.0
                } else {
                    sinc(PI * x * KAISER_STRETCH) * bessel0(KAISER_ALPHA * inside.sqrt())
                        / bessel0(KAISER_ALPHA)
                }
            }
            Self::Mitchell => {
                let (b, c) = (MITCHELL_B, MITCHELL_C);
                let x = x.abs();
                if x < 1.0 {
                    ((12.0 - 9.0 * b - 6.0 * c) * x * x * x
                        + (-18.0 + 12.0 * b + 6.0 * c) * x * x
                        + (6.0 - 2.0 * b))
                        / 6.0
                } else if x < 2.0 {
                    ((-b - 6.0 * c) * x * x * x
                        + (6.0 * b + 30.0 * c) * x * x
                        + (-12.0 * b - 48.0 * c) * x
                        + (8.0 * b + 24.0 * c))
                        / 6.0
                } else {
                    0.0
                }
            }
        }
    }
}

/// `sin(x) / x`, and its series where that would divide by nearly nothing.
fn sinc(x: f32) -> f32 {
    if x.abs() < 1e-4 { 1.0 + x * x * (-1.0 / 6.0 + x * x / 120.0) } else { x.sin() / x }
}

/// The modified Bessel function of the first kind, order zero, by its series.
fn bessel0(x: f32) -> f32 {
    let half = 0.5 * x;
    let (mut sum, mut power, mut k, mut term) = (1.0f32, 1.0f32, 0.0f32, 1.0f32);

    while term > sum * 1e-6 {
        k += 1.0;
        power *= half / k;
        term = power * power;
        sum += term;
    }

    sum
}

/// What lies past an image's edge when a filter reaches over it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum Edges {
    /// The edge texel, on for ever.
    Clamp,
    /// The other side, as a tiling texture is drawn.
    Repeat,
    /// The image again, flipped.
    Mirror,
}

/// What lies past each pair of an image's edges.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) struct Sides {
    /// Past its left and right edges.
    pub(super) across: Edges,
    /// Past its top and bottom edges.
    pub(super) down: Edges,
}

impl Sides {
    /// `edges` past all four.
    pub(super) const fn all(edges: Edges) -> Self {
        Self { across: edges, down: edges }
    }
}

impl Edges {
    /// Which texel of `count` position `at` stands for.
    fn index(self, at: i64, count: usize) -> usize {
        let count = count as i64;
        let index = match self {
            Self::Clamp => at.clamp(0, count - 1),
            Self::Repeat => at.rem_euclid(count),
            Self::Mirror => {
                let period = 2 * count;
                let folded = at.rem_euclid(period);
                if folded < count { folded } else { period - 1 - folded }
            }
        };
        index as usize
    }
}

/// For each texel of a row `target` long made from one `source` long: which source texels it is
/// made of, and how much of each, adding up to one.
fn taps(source: usize, target: usize, filter: Filter, edges: Edges) -> Vec<Vec<(usize, f32)>> {
    let scale = source as f32 / target as f32;
    let stretch = scale.max(1.0);
    let reach = filter.support() * stretch;

    (0..target)
        .map(|at| {
            let center = (at as f32 + 0.5) * scale;
            let mut taps: Vec<(usize, f32)> = Vec::new();
            let mut total = 0.0;

            for from in (center - reach).floor() as i64..(center + reach).ceil() as i64 {
                let weight = filter.evaluate((from as f32 + 0.5 - center) / stretch);
                if weight == 0.0 {
                    continue;
                }

                total += weight;
                let index = edges.index(from, source);
                match taps.iter_mut().find(|(found, _)| *found == index) {
                    Some((_, sum)) => *sum += weight,
                    None => taps.push((index, weight)),
                }
            }

            if total.abs() < 1e-8 {
                return vec![(edges.index(center as i64, source), 1.0)];
            }

            for (_, weight) in &mut taps {
                *weight /= total;
            }
            taps
        })
        .collect()
}

/// An image as four 32-bit floats a texel, its color in linear light when it is color.
#[derive(Debug, Clone, PartialEq)]
pub(super) struct Linear {
    pub(super) width: u32,
    pub(super) height: u32,
    pub(super) data: Vec<f32>,
}

impl Linear {
    /// A decoded image, its color made linear if it is sRGB-encoded; its alpha is never encoded.
    pub(super) fn from_rgba32f(
        width: u32,
        height: u32,
        image: image::Rgba32FImage,
        srgb: bool,
    ) -> Self {
        let mut data = image.into_raw();

        if srgb {
            for texel in data.as_chunks_mut::<4>().0 {
                for channel in &mut texel[..3] {
                    *channel = Srgba::gamma_function(*channel);
                }
            }
        }

        Self { width, height, data }
    }

    /// This image at another size, each texel a sum under `filter`.
    pub(super) fn resize(&self, width: u32, height: u32, filter: Filter, edges: Sides) -> Self {
        let (source_width, source_height) = (self.width as usize, self.height as usize);
        let (target_width, target_height) = (width as usize, height as usize);
        let across = taps(source_width, target_width, filter, edges.across);
        let down = taps(source_height, target_height, filter, edges.down);

        // Across first, into rows as long as the output's and as many as the source's.
        let mut wide = vec![0.0f32; target_width * source_height * 4];
        for y in 0..source_height {
            let row = &self.data[y * source_width * 4..(y + 1) * source_width * 4];
            let out = &mut wide[y * target_width * 4..(y + 1) * target_width * 4];

            for (texel, taps) in out.as_chunks_mut::<4>().0.iter_mut().zip(&across) {
                for &(from, weight) in taps {
                    for (sum, value) in texel.iter_mut().zip(&row[from * 4..from * 4 + 4]) {
                        *sum += value * weight;
                    }
                }
            }
        }

        // Then down, a whole row at a time.
        let mut data = vec![0.0f32; target_width * target_height * 4];
        for (row, taps) in data.chunks_exact_mut(target_width * 4).zip(&down) {
            for &(from, weight) in taps {
                let source = &wide[from * target_width * 4..(from + 1) * target_width * 4];
                for (sum, value) in row.iter_mut().zip(source) {
                    *sum += value * weight;
                }
            }
        }

        Self { width, height, data }
    }

    /// Whether any of its texels shows less than all of itself: a cut-out, whose clear texels'
    /// colors nobody chose.
    pub(super) fn shows_through(&self) -> bool {
        self.data.as_chunks::<4>().0.iter().any(|texel| texel[3] < 1.0)
    }

    /// Every clear texel - one none of which shows once it is a byte - given the color of the
    /// texels about it that show, nearest first, its alpha left as it is: what a filter blends
    /// into the edge of what shows, which would otherwise be whatever color the clear texels were
    /// saved with, white often, a fringe round every edge drawn smooth, in every mipmap and in each
    /// block a compressed texture keeps.
    ///
    /// A clear texel beside any that show takes their color, weighed by how much of each shows; the
    /// rest take the color of the smallest square about them that holds any that show, from a
    /// pyramid of the texels that show, each level half the one below - so every one is filled in
    /// two passes over the image and a third of it more, however far it is from what shows. An
    /// image with nothing clear, or nothing that shows, is left as it is.
    pub(super) fn fill_clear(&mut self) {
        let (width, height) = (self.width as usize, self.height as usize);
        let texels = self.data.as_chunks::<4>().0;
        if !texels.iter().any(|texel| clear(texel[3])) || texels.iter().all(|texel| clear(texel[3]))
        {
            return;
        }

        // Each texel's color and how much of it shows, nothing where it is clear.
        let shown = |texel: &[f32; 4]| {
            if clear(texel[3]) { [0.0; 4] } else { [texel[0], texel[1], texel[2], texel[3]] }
        };

        // Those beside what shows, from the eight about each.
        let mut ring: Vec<(usize, [f32; 3])> = Vec::new();
        for y in 0..height {
            for x in 0..width {
                if !clear(texels[y * width + x][3]) {
                    continue;
                }

                let mut sum = [0.0f32; 4];
                for (dx, dy) in NEIGHBORS {
                    let (nx, ny) = (x as i64 + dx, y as i64 + dy);
                    if nx < 0 || ny < 0 || nx >= width as i64 || ny >= height as i64 {
                        continue;
                    }
                    add(&mut sum, shown(&texels[ny as usize * width + nx as usize]));
                }
                if sum[3] > 0.0 {
                    ring.push((y * width + x, [sum[0] / sum[3], sum[1] / sum[3], sum[2] / sum[3]]));
                }
            }
        }

        // The pyramid, from half the image down to one texel.
        let mut sizes = vec![(width, height)];
        let mut pyramid: Vec<Vec<[f32; 4]>> = Vec::new();
        while let Some(&(w, h)) = sizes.last()
            && (w > 1 || h > 1)
        {
            let level = match pyramid.last() {
                None => halved(w, h, |index| shown(&texels[index])),
                Some(below) => halved(w, h, |index| below[index]),
            };
            sizes.push((w.div_ceil(2), h.div_ceil(2)));
            pyramid.push(level);
        }

        // Down it again, each texel of a level under none that shows taking the color of the one
        // over it, which has one, the top holding every texel that shows.
        for index in (0..pyramid.len().saturating_sub(1)).rev() {
            let (lower, upper) = pyramid.split_at_mut(index + 1);
            let (level, over) = (&mut lower[index], &upper[0]);
            let ((w, _), (over_width, _)) = (sizes[index + 1], sizes[index + 2]);
            for (at, texel) in level.iter_mut().enumerate() {
                if texel[3] == 0.0 {
                    let parent = over[(at / w / 2) * over_width + (at % w) / 2];
                    *texel = [parent[0], parent[1], parent[2], 0.0];
                }
            }
        }

        let over_width = sizes[1].0;
        let filled: Vec<(usize, [f32; 3])> = (0..width * height)
            .filter(|&at| clear(texels[at][3]))
            .map(|at| {
                let parent = pyramid[0][(at / width / 2) * over_width + (at % width) / 2];
                (at, [parent[0], parent[1], parent[2]])
            })
            .collect();

        let texels = self.data.as_chunks_mut::<4>().0;
        for (at, color) in filled.into_iter().chain(ring) {
            texels[at][..3].copy_from_slice(&color);
        }
    }

    /// This image at another size as [`resize`](Self::resize) makes it, each texel's color weighed
    /// by how much of it shows - so what shows of a texel half clear is its own color, not one
    /// half its clear neighbors' - and its clear texels then filled ([`fill_clear`](Self::fill_clear)).
    pub(super) fn resize_cut_out(
        &self,
        width: u32,
        height: u32,
        filter: Filter,
        edges: Sides,
    ) -> Self {
        let mut weighed = self.clone();
        for texel in weighed.data.as_chunks_mut::<4>().0 {
            let alpha = texel[3].max(0.0);
            for channel in &mut texel[..3] {
                *channel *= alpha;
            }
        }

        let mut made = weighed.resize(width, height, filter, edges);
        for texel in made.data.as_chunks_mut::<4>().0 {
            let alpha = texel[3];
            for channel in &mut texel[..3] {
                *channel = if clear(alpha) { 0.0 } else { (*channel / alpha).clamp(0.0, 1.0) };
            }
        }

        made.fill_clear();
        made
    }

    /// Four bytes a texel, the color sRGB-encoded again if it was, everything rounded to the
    /// nearest and held between nothing and full, where a sharpening filter overshot.
    pub(super) fn to_rgba8(&self, srgb: bool) -> Vec<u8> {
        let byte = |value: f32| (value.clamp(0.0, 1.0) * 255.0).round() as u8;

        self.data
            .as_chunks::<4>()
            .0
            .iter()
            .flat_map(|texel| {
                let color = |value: f32| {
                    byte(if srgb {
                        Srgba::gamma_function_inverse(value.clamp(0.0, 1.0))
                    } else {
                        value
                    })
                };
                [color(texel[0]), color(texel[1]), color(texel[2]), byte(texel[3])]
            })
            .collect()
    }
}

/// The eight texels about one, as steps across and down.
const NEIGHBORS: [(i64, i64); 8] =
    [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

/// Whether a texel whose alpha is `alpha` is clear: none of it shows once it is a byte.
fn clear(alpha: f32) -> bool {
    alpha * 255.0 < 0.5
}

/// Adds a texel of color and weight into `sum`, its color weighed.
fn add(sum: &mut [f32; 4], texel: [f32; 4]) {
    for channel in 0..3 {
        sum[channel] += texel[channel] * texel[3];
    }
    sum[3] += texel[3];
}

/// A level of [`Linear::fill_clear`]'s pyramid made from the one below, `width` by `height`, whose
/// texel `index` is `below(index)`: each texel the color of the two by two under it weighed by
/// their weights, and its weight theirs together - none where none of them has any. A side of an
/// odd length is halved up.
fn halved(width: usize, height: usize, below: impl Fn(usize) -> [f32; 4]) -> Vec<[f32; 4]> {
    let (half_width, half_height) = (width.div_ceil(2), height.div_ceil(2));
    let mut level = Vec::with_capacity(half_width * half_height);

    for y in 0..half_height {
        for x in 0..half_width {
            let mut sum = [0.0f32; 4];
            for (cx, cy) in
                [(2 * x, 2 * y), (2 * x + 1, 2 * y), (2 * x, 2 * y + 1), (2 * x + 1, 2 * y + 1)]
            {
                if cx < width && cy < height {
                    add(&mut sum, below(cy * width + cx));
                }
            }
            level.push(if sum[3] > 0.0 {
                [sum[0] / sum[3], sum[1] / sum[3], sum[2] / sum[3], sum[3]]
            } else {
                [0.0; 4]
            });
        }
    }

    level
}
