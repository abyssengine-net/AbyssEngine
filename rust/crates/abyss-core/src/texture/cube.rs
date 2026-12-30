//! A cubemap made from one image: a sky's six faces, as the GPU samples them, from a panorama, a
//! cross of faces or a strip of them.
//!
//! # Which way each face looks
//!
//! The faces are in cube texture order, +X, -X, +Y, -Y, +Z, -Z, each texel standing for the
//! direction the Vulkan specification's cube map face selection gives it, which wgpu samples by
//! on every backend: a face's `s` to the right and `t` down, from -1 to 1 ([`direction`]). Bevy
//! samples a skybox and an environment map at the world direction with z negated, cube maps being
//! left-handed (bevy_core_pipeline 0.20.1, `src/skybox/skybox.wesl:80`; bevy_pbr 0.20.1,
//! `src/light_probe/environment_map.wesl:258` and `:271`), so a texel holds what the world shows
//! along its direction with z negated ([`seen`]).
//!
//! # From a panorama
//!
//! An image twice as wide as it is tall is an equirectangular panorama, as all-around sky photos
//! are shared: its center straight ahead, along -Z, where a camera looks; +X to its right, its
//! edges behind; up at its top. Each texel averages as many samples as it covers source texels,
//! up to four by four, each bilinearly filtered.
//!
//! # From a cross or a strip
//!
//! Each face is cut out as is, laid out as cubemap tools write one for the GPU's faces:
//!
//! - **a cross four faces wide and three tall**: -X, +Z, +X and -Z across its middle, +Y above +Z
//!   and -Y below it;
//! - **a cross three wide and four tall**: +Y, then -X, +Z and +X, then -Y, then -Z upside down,
//!   its top against -Y's bottom;
//! - **a strip six faces long**, across or down: +X, -X, +Y, -Y, +Z, -Z.
//!
//! # Kept as HDR
//!
//! Each texel is RGB9E5, three nine-bit values sharing a five-bit exponent, four bytes a texel:
//! light brighter than white is kept, as a sun or a lamp in an HDR file is, with a sixteenth of a
//! step of precision or better. Every GPU the engine draws with samples it, browsers' WebGL2
//! included.

pub mod light;

#[cfg(test)]
mod tests;

use std::f32::consts::PI;

use super::resample::{self, Filter, Linear};

/// How the six faces lie in the image a cubemap is made from.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum CubeLayout {
    /// Twice as wide as tall: equirectangular.
    Panorama,
    /// Four faces wide and three tall.
    CrossAcross,
    /// Three faces wide and four tall.
    CrossDown,
    /// Six faces in a row.
    StripAcross,
    /// Six faces in a column.
    StripDown,
}

impl CubeLayout {
    /// The layout an image `width` by `height` is in, by its shape, or why none is.
    pub fn of(width: u32, height: u32) -> Result<Self, String> {
        let (w, h) = (u64::from(width), u64::from(height));
        match () {
            _ if w == 2 * h && h > 0 => Ok(Self::Panorama),
            _ if w * 3 == h * 4 && w.is_multiple_of(4) => Ok(Self::CrossAcross),
            _ if w * 4 == h * 3 && w.is_multiple_of(3) => Ok(Self::CrossDown),
            _ if w == 6 * h && h > 0 => Ok(Self::StripAcross),
            _ if h == 6 * w && w > 0 => Ok(Self::StripDown),
            _ => Err(format!(
                "a cubemap is made from a panorama twice as wide as it is tall, a cross of faces four \
                 by three or three by four, or a strip of six, and this image is {width} by {height}"
            )),
        }
    }

    /// The side of a face as the image holds it: a panorama's a quarter of its width, which is as
    /// many texels round the horizon as it has.
    pub fn face_in(self, width: u32, height: u32) -> u32 {
        match self {
            Self::Panorama | Self::CrossAcross => width / 4,
            Self::CrossDown => width / 3,
            Self::StripAcross => height,
            Self::StripDown => width,
        }
    }

    /// Where face `face` is in a cross or a strip, in faces from the top left, and whether it is
    /// turned upside down there; none for a panorama.
    fn cell(self, face: usize) -> Option<(u32, u32, bool)> {
        // +X, -X, +Y, -Y, +Z, -Z.
        const ACROSS: [(u32, u32); 6] = [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (3, 1)];
        const DOWN: [(u32, u32); 6] = [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (1, 3)];
        match self {
            Self::Panorama => None,
            Self::CrossAcross => Some((ACROSS[face].0, ACROSS[face].1, false)),
            Self::CrossDown => Some((DOWN[face].0, DOWN[face].1, face == 5)),
            Self::StripAcross => Some((face as u32, 0, false)),
            Self::StripDown => Some((0, face as u32, false)),
        }
    }
}

/// The side a cubemap's faces are made at: the face its image holds, no larger than `largest`, a
/// power of two at or below it so each mipmap halves it exactly.
pub fn face_size(layout: CubeLayout, width: u32, height: u32, largest: u32) -> u32 {
    let side = layout.face_in(width, height).min(largest).max(1);
    1 << (31 - side.leading_zeros())
}

/// The direction texel `(x, y)` of face `face`, `size` texels across, stands for, as the GPU
/// samples a cube texture: the cube map face selection of the Vulkan specification, read backward.
pub fn direction(face: usize, x: f32, y: f32, size: u32) -> [f32; 3] {
    let s = 2.0 * x / size as f32 - 1.0;
    let t = 2.0 * y / size as f32 - 1.0;
    match face {
        0 => [1.0, -t, -s],
        1 => [-1.0, -t, s],
        2 => [s, 1.0, t],
        3 => [s, -1.0, -t],
        4 => [s, -t, 1.0],
        _ => [-s, -t, -1.0],
    }
}

/// The direction in the world a cube direction shows, as Bevy samples one: its z negated.
pub fn seen(cube: [f32; 3]) -> [f32; 3] {
    [cube[0], cube[1], -cube[2]]
}

/// The six faces of `image`, which is in `layout`, each `size` texels across, as four linear
/// floats a texel.
pub(super) fn faces(image: &Linear, layout: CubeLayout, size: u32) -> [Linear; 6] {
    std::array::from_fn(|face| match layout.cell(face) {
        None => from_panorama(image, face, size),
        Some((column, row, turned)) => {
            let side = layout.face_in(image.width, image.height);
            let cut = cut(image, column * side, row * side, side, turned);
            if side == size {
                cut
            } else {
                cut.resize(
                    size,
                    size,
                    Filter::Mitchell,
                    resample::Sides::all(resample::Edges::Clamp),
                )
            }
        }
    })
}

/// A square of `image`, `side` across from `(left, top)`, turned upside down if `turned`.
fn cut(image: &Linear, left: u32, top: u32, side: u32, turned: bool) -> Linear {
    let mut data = Vec::with_capacity(side as usize * side as usize * 4);
    for y in 0..side {
        for x in 0..side {
            let (sx, sy) = if turned { (side - 1 - x, side - 1 - y) } else { (x, y) };
            let at = ((top + sy) as usize * image.width as usize + (left + sx) as usize) * 4;
            data.extend_from_slice(&image.data[at..at + 4]);
        }
    }
    Linear { width: side, height: side, data }
}

/// Face `face` of a panorama, `size` texels across.
fn from_panorama(image: &Linear, face: usize, size: u32) -> Linear {
    // As many samples a side as the panorama has texels under a texel, up to four.
    let under = (image.width / 4).div_ceil(size).clamp(1, 4);
    let step = 1.0 / under as f32;
    let weight = step * step;
    let mut data = Vec::with_capacity(size as usize * size as usize * 4);

    for y in 0..size {
        for x in 0..size {
            let mut sum = [0.0f32; 4];
            for sy in 0..under {
                for sx in 0..under {
                    let fx = x as f32 + (sx as f32 + 0.5) * step;
                    let fy = y as f32 + (sy as f32 + 0.5) * step;
                    let texel = panorama_at(image, seen(direction(face, fx, fy, size)));
                    for (total, value) in sum.iter_mut().zip(texel) {
                        *total += value * weight;
                    }
                }
            }
            data.extend_from_slice(&sum);
        }
    }

    Linear { width: size, height: size, data }
}

/// What a panorama shows along a direction in the world, blended from the four texels round it:
/// wrapping round the horizon, held at the top and the bottom.
fn panorama_at(image: &Linear, toward: [f32; 3]) -> [f32; 4] {
    let length = (toward[0] * toward[0] + toward[1] * toward[1] + toward[2] * toward[2]).sqrt();
    let [x, y, z] = toward.map(|axis| axis / length.max(f32::MIN_POSITIVE));

    // Straight ahead (-Z) in the middle, +X to its right.
    let u = 0.5 + x.atan2(-z) / (2.0 * PI);
    let v = y.clamp(-1.0, 1.0).acos() / PI;

    let (width, height) = (image.width as i64, image.height as i64);
    let px = u * width as f32 - 0.5;
    let py = v * height as f32 - 0.5;
    let (x0, y0) = (px.floor(), py.floor());
    let (fx, fy) = (px - x0, py - y0);

    let texel = |tx: i64, ty: i64| {
        let tx = tx.rem_euclid(width);
        let ty = ty.clamp(0, height - 1);
        let at = (ty * width + tx) as usize * 4;
        [image.data[at], image.data[at + 1], image.data[at + 2], image.data[at + 3]]
    };

    let (x0, y0) = (x0 as i64, y0 as i64);
    let (a, b, c, d) = (texel(x0, y0), texel(x0 + 1, y0), texel(x0, y0 + 1), texel(x0 + 1, y0 + 1));
    std::array::from_fn(|channel| {
        let top = a[channel] + (b[channel] - a[channel]) * fx;
        let bottom = c[channel] + (d[channel] - c[channel]) * fx;
        top + (bottom - top) * fy
    })
}

/// The largest number RGB9E5 holds: nine bits of mantissa at the largest exponent.
pub const RGB9E5_MAX: f32 = 65408.0;

/// One texel of linear light as RGB9E5, in the OpenGL and Vulkan shared-exponent encoding: what
/// is not a number or below zero is zero, and what is above [`RGB9E5_MAX`] is held at it.
pub fn rgb9e5(rgb: [f32; 3]) -> u32 {
    const MANTISSA: i32 = 9;
    const BIAS: i32 = 15;

    let [r, g, b] =
        rgb.map(|value| if value.is_nan() { 0.0 } else { value.clamp(0.0, RGB9E5_MAX) });
    let largest = r.max(g).max(b);
    if largest <= 0.0 {
        return 0;
    }

    let mut exponent = (largest.log2().floor() as i32).max(-BIAS - 1) + 1 + BIAS;
    let mut scale = 2f32.powi(exponent - BIAS - MANTISSA);
    if (largest / scale + 0.5).floor() as i32 == 1 << MANTISSA {
        exponent += 1;
        scale *= 2.0;
    }

    let quantized = |value: f32| ((value / scale + 0.5).floor() as u32).min((1 << MANTISSA) - 1);
    quantized(r) | (quantized(g) << 9) | (quantized(b) << 18) | ((exponent as u32) << 27)
}

/// A face's texels as RGB9E5, four bytes each, little-endian.
pub(super) fn encoded(face: &Linear) -> Vec<u8> {
    face.data
        .as_chunks::<4>()
        .0
        .iter()
        .flat_map(|texel| rgb9e5([texel[0], texel[1], texel[2]]).to_le_bytes())
        .collect()
}

/// A level of the light a sky gives, its six faces one after another, as RGB9E5.
pub(super) fn encoded_level(level: &light::Level) -> Vec<u8> {
    level.faces.iter().flatten().flat_map(|&texel| rgb9e5(texel).to_le_bytes()).collect()
}

/// Where face `face` is drawn in a preview's cross four faces wide and three tall, in faces.
pub fn preview_cell(face: usize) -> (u32, u32) {
    [(2, 1), (0, 1), (1, 0), (1, 2), (1, 1), (3, 1)][face]
}
