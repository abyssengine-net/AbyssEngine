//! BC1's color block, encoded: what a BC1 texture is, and the color half of a BC3 one.
//!
//! # Why the engine encodes it itself
//!
//! A BC1 block is two colors, five bits of red, six of green and five of blue each, and a two-bit
//! index a texel choosing one of them or one of the two between (The Khronos Group, *Data Format
//! Specification* 1.3, "S3TC compressed texture image formats"). An encoder finds the line through
//! a block's colors they lie nearest - its principal axis - and puts the two colors at its ends.
//!
//! Both encoders tried find that line by power iteration started from gray, (1, 1, 1): Intel's ISPC
//! Texture Compressor, through `intel_tex_2`, and libsquish's port, `texpresso`. A block whose
//! colors differ along a line square to gray - red beside blue, red beside green, any two colors
//! of one brightness - has nothing along gray to grow, and both made it one flat color, the
//! block's average: a red and blue edge came out purple. NVIDIA Texture Tools starts the iteration
//! from the row of the block's covariance that is longest instead, which always has some of the
//! line in it (`castano/nvidia-texture-tools` at `aeddd65`, `src/nvmath/Fitting.cpp:19-58`, public
//! domain); that is what this does. Over two hundred blocks of noisy gradients and the hard ones, it
//! was nearer the picture than either, and exact on the edges they lost.
//!
//! Then **the two colors are refined by least squares**: each texel weighs on the two ends by
//! where its index puts it between them, and the pair nearest every texel at once is solved for,
//! as NVIDIA Texture Tools refines them (`src/nvtt/QuickCompressDXT.cpp:406-447`, MIT); kept only
//! while it brings the block nearer.
//!
//! Every block is written in BC1's four-color order, its first color the greater, so no texel is
//! ever BC1's transparent black: a texture with any alpha is BC3, whose color block is this.

#[cfg(test)]
mod tests;

/// A color as three numbers from 0 to 255.
type Rgb = [f32; 3];

/// A level's blocks, eight bytes each, row by row: `rgba` is `width` by `height`, four bytes a
/// texel, both multiples of four.
pub(crate) fn encode_level(rgba: &[u8], width: u32, height: u32) -> Vec<u8> {
    let (width, height) = (width as usize, height as usize);
    let mut blocks = Vec::with_capacity(width / 4 * (height / 4) * 8);

    for top in (0..height).step_by(4) {
        for left in (0..width).step_by(4) {
            let texels: [[u8; 4]; 16] = std::array::from_fn(|at| {
                let start = ((top + at / 4) * width + left + at % 4) * 4;
                [rgba[start], rgba[start + 1], rgba[start + 2], rgba[start + 3]]
            });
            blocks.extend_from_slice(&encode_block(&texels));
        }
    }

    blocks
}

/// One block: its two colors, then its sixteen indices, texel 0 in the lowest two bits.
pub(crate) fn encode_block(rgba: &[[u8; 4]; 16]) -> [u8; 8] {
    let texels: [[u8; 3]; 16] = rgba.map(|texel| [texel[0], texel[1], texel[2]]);
    let points = texels.map(|texel| texel.map(f32::from));
    let mean = points.iter().fold([0.0; 3], |sum: Rgb, point| {
        [sum[0] + point[0] / 16.0, sum[1] + point[1] / 16.0, sum[2] + point[2] / 16.0]
    });

    let mut best = match principal_axis(&points, mean) {
        None => ordered(&texels, quantize(mean), quantize(mean)),
        Some(axis) => {
            let along = |point: &Rgb| {
                (0..3).map(|channel| (point[channel] - mean[channel]) * axis[channel]).sum::<f32>()
            };
            let (low, high) = points
                .iter()
                .map(along)
                .fold((f32::MAX, f32::MIN), |(low, high), at| (low.min(at), high.max(at)));
            let at = |t: f32| [0, 1, 2].map(|channel| mean[channel] + axis[channel] * t);
            ordered(&texels, quantize(at(high)), quantize(at(low)))
        }
    };

    for _ in 0..2 {
        match refined(&texels, &points, &best) {
            Some(nearer) if nearer.error < best.error => best = nearer,
            _ => break,
        }
    }

    let mut block = [0u8; 8];
    block[0..2].copy_from_slice(&best.first.to_le_bytes());
    block[2..4].copy_from_slice(&best.second.to_le_bytes());
    let indices = best
        .indices
        .iter()
        .zip(0..)
        .fold(0u32, |bits, (&index, at)| bits | (u32::from(index) << (2 * at)));
    block[4..8].copy_from_slice(&indices.to_le_bytes());
    block
}

/// Two colors, each texel's index between them and how far the block is from what it holds.
struct Fitted {
    first: u16,
    second: u16,
    indices: [u8; 16],
    error: u32,
}

/// The line the colors lie nearest, as a direction of length one; none for one color.
fn principal_axis(points: &[Rgb; 16], mean: Rgb) -> Option<Rgb> {
    let mut covariance = [[0.0f32; 3]; 3];
    for point in points {
        let offset = [0, 1, 2].map(|channel| point[channel] - mean[channel]);
        for (row, &across) in covariance.iter_mut().zip(&offset) {
            for (cell, &down) in row.iter_mut().zip(&offset) {
                *cell += across * down;
            }
        }
    }

    let length = |vector: &Rgb| vector.iter().map(|value| value * value).sum::<f32>().sqrt();
    let mut axis = *covariance.iter().max_by(|a, b| length(a).total_cmp(&length(b)))?;

    for _ in 0..8 {
        let next = covariance.map(|row| row[0] * axis[0] + row[1] * axis[1] + row[2] * axis[2]);
        let size = length(&next);
        if size < 1e-6 {
            break;
        }
        axis = next.map(|value| value / size);
    }

    let size = length(&axis);
    (size >= 1e-6).then(|| axis.map(|value| value / size))
}

/// The pair least squares puts nearest every texel at once, each weighing on the two ends by
/// where its index puts it; none when the indices leave nothing to solve.
fn refined(texels: &[[u8; 3]; 16], points: &[Rgb; 16], fitted: &Fitted) -> Option<Fitted> {
    if fitted.first == fitted.second {
        return None;
    }

    // Index 0 is the first color, 1 the second, 2 two thirds of the way to the first, 3 one third.
    const ON_FIRST: [f32; 4] = [1.0, 0.0, 2.0 / 3.0, 1.0 / 3.0];
    let (mut first_first, mut second_second, mut first_second) = (0.0f32, 0.0f32, 0.0f32);
    let (mut toward_first, mut toward_second) = ([0.0f32; 3], [0.0f32; 3]);

    for (point, &index) in points.iter().zip(&fitted.indices) {
        let first = ON_FIRST[usize::from(index)];
        let second = 1.0 - first;
        first_first += first * first;
        second_second += second * second;
        first_second += first * second;
        for channel in 0..3 {
            toward_first[channel] += first * point[channel];
            toward_second[channel] += second * point[channel];
        }
    }

    let determinant = first_first * second_second - first_second * first_second;
    if determinant.abs() < 1e-6 {
        return None;
    }

    let first = [0, 1, 2].map(|channel| {
        (toward_first[channel] * second_second - toward_second[channel] * first_second)
            / determinant
    });
    let second = [0, 1, 2].map(|channel| {
        (toward_second[channel] * first_first - toward_first[channel] * first_second) / determinant
    });
    Some(ordered(texels, quantize(first), quantize(second)))
}

/// Two colors in four-color order, the greater first, with the indices nearest each texel; or
/// one color, every index on it.
fn ordered(texels: &[[u8; 3]; 16], a: u16, b: u16) -> Fitted {
    let (first, second) = if a >= b { (a, b) } else { (b, a) };
    let colors = if first == second { [expand(first); 4] } else { palette(first, second) };

    let mut indices = [0u8; 16];
    let mut error = 0;
    for (index, texel) in indices.iter_mut().zip(texels) {
        let (nearest, distance) = colors
            .iter()
            .zip(0u8..)
            .map(|(color, at)| (at, distance(*texel, *color)))
            .min_by_key(|&(_, distance)| distance)
            .unwrap_or((0, 0));
        *index = if first == second { 0 } else { nearest };
        error += distance;
    }

    Fitted { first, second, indices, error }
}

/// A color as BC1 keeps it, five, six and five bits.
fn quantize(color: Rgb) -> u16 {
    let bits = |value: f32, top: f32| (value.clamp(0.0, 255.0) * top / 255.0).round() as u16;
    (bits(color[0], 31.0) << 11) | (bits(color[1], 63.0) << 5) | bits(color[2], 31.0)
}

/// A kept color back to eight bits a channel, its top bits repeated below, as a GPU reads it.
fn expand(color: u16) -> [u8; 3] {
    let (red, green, blue) = ((color >> 11) & 31, (color >> 5) & 63, color & 31);
    [(red << 3 | red >> 2) as u8, (green << 2 | green >> 4) as u8, (blue << 3 | blue >> 2) as u8]
}

/// The four colors of four-color order: the two, then two thirds and one third of the way.
fn palette(first: u16, second: u16) -> [[u8; 3]; 4] {
    let (a, b) = (expand(first), expand(second));
    let between = |near: u16, far: u16| {
        [0, 1, 2]
            .map(|channel| ((u16::from(a[channel]) * near + u16::from(b[channel]) * far) / 3) as u8)
    };
    [a, b, between(2, 1), between(1, 2)]
}

/// How far apart two colors are, squared.
fn distance(a: [u8; 3], b: [u8; 3]) -> u32 {
    a.iter()
        .zip(b)
        .map(|(&x, y)| {
            let apart = i32::from(x) - i32::from(y);
            apart.unsigned_abs() * apart.unsigned_abs()
        })
        .sum()
}
