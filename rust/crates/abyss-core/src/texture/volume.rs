//! A 3D texture's import: the slices its image holds in a grid, each cut out and stacked in order
//! into a 3D texture.
//!
//! # Why a grid
//!
//! It is how volumes are drawn and shared: a simulation's or a noise tool's frames saved as one
//! image, which any image editor opens and the project's import reads like any other. The grid's
//! columns and rows are the texture's settings ([`ImportSettings::columns`] and
//! [`ImportSettings::rows`]); the slices are read left to right, then top to bottom, the first at
//! the top left, and that one is the texture's nearest depth.
//!
//! # As is
//!
//! Neither scaled, compressed nor mipmapped: a volume is sampled at full size (a fog volume's
//! density is; bevy_pbr 0.20.1, `src/volumetric_fog/volumetric_fog.wesl:263`), and the GPU may
//! not sample a compressed 3D texture (wgpu's `TEXTURE_COMPRESSION_BC_SLICED_3D` is a separate
//! feature), and likewise a phone's ASTC. Each texel is four bytes of color, or one byte of red
//! for a Single Channel volume, as the image holds them: an sRGB one's colors are read as sRGB by
//! the texture's format.
//!
//! [`ImportSettings::columns`]: crate::import::ImportSettings::columns
//! [`ImportSettings::rows`]: crate::import::ImportSettings::rows

#[cfg(test)]
mod tests;

use std::path::Path;

use super::{
    ImportedFormat, ImportedTexture, Preview, PreviewChannel, container, refused, unreadable,
    write_whole,
};
use crate::error::{AbyssError, AbyssResult};
use crate::import::{ImageImport, ImportTextureType};

/// The most texels a 3D texture may have along any side: wgpu's own limit for one
/// (wgpu-types 30.0.2, `src/limits.rs:425`), which a desktop GPU may raise; WebGL2's is 256, but
/// a WebGL2 build draws no volumetric fog.
pub const MOST_SIDE: u32 = 2048;

/// Steps 2 to 5 of [`import`](super::import) for a 3D texture: its slices cut from the image's
/// grid, each a column wide and a row tall, and written as one level of a KTX2 file `pixel_depth`
/// slices deep, which Bevy's loader makes a 3D texture of (bevy_image 0.20.1, `src/ktx2.rs:279`).
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for an image whose size the grid does not divide into whole slices
/// the same size, a slice or a stack of them past [`MOST_SIDE`], or an artifact that cannot be
/// written.
pub(super) fn made(
    decoded: image::DynamicImage,
    wanted: &ImageImport,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let (source_width, source_height) = (decoded.width(), decoded.height());
    let (columns, rows) = (wanted.columns, wanted.rows);
    if !source_width.is_multiple_of(columns) || !source_height.is_multiple_of(rows) {
        return Err(AbyssError::InvalidImage(format!(
            "an image {source_width}×{source_height} does not divide into {columns} columns and \
             {rows} rows of slices the same size."
        )));
    }

    if columns * rows < 2 {
        return Err(AbyssError::InvalidImage(
            "a 3D texture's image holds two slices or more: more than one column or row of them."
                .into(),
        ));
    }

    let (width, height, depth) = (source_width / columns, source_height / rows, columns * rows);
    if width.max(height).max(depth) > MOST_SIDE {
        return Err(AbyssError::InvalidImage(format!(
            "a 3D texture {width}×{height}×{depth} is larger than a GPU is sure to hold: {MOST_SIDE} \
             a side at most."
        )));
    }

    let (single, format) = format_of(wanted);
    let image = decoded.into_rgba8();
    let texels = image.as_raw();
    let texel = if single { 1 } else { 4 };
    let mut data = Vec::with_capacity((width * height * depth) as usize * texel);
    for slice in 0..depth {
        let (left, top) = ((slice % columns) * width, (slice / columns) * height);
        for y in top..top + height {
            let start = ((y * source_width + left) * 4) as usize;
            let row = &texels[start..start + width as usize * 4];
            if single {
                data.extend(row.iter().step_by(4));
            } else {
                data.extend_from_slice(row);
            }
        }
    }

    written([width, height, depth], data, format, (source_width, source_height), artifact)
}

/// [`made`] for texels made rather than cut from an image, a byte of gray each, `size` texels wide,
/// tall and deep: a noise texture's.
///
/// # Errors
///
/// As [`made`].
pub(super) fn made_of_gray(
    gray: Vec<u8>,
    size: [u32; 3],
    wanted: &ImageImport,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let (single, format) = format_of(wanted);
    let data = if single {
        gray
    } else {
        gray.iter().flat_map(|&value| [value, value, value, u8::MAX]).collect()
    };
    written(size, data, format, (size[0], size[1]), artifact)
}

/// [`made`] for texels made rather than cut from an image, four bytes of color each, `size` texels
/// wide, tall and deep: a Curl noise texture's ways. Its red alone where its settings keep one
/// channel.
///
/// # Errors
///
/// As [`made`].
pub(super) fn made_of_colors(
    colors: Vec<u8>,
    size: [u32; 3],
    wanted: &ImageImport,
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let (single, format) = format_of(wanted);
    let data = if single { colors.iter().step_by(4).copied().collect() } else { colors };
    written(size, data, format, (size[0], size[1]), artifact)
}

/// Whether a 3D texture imported as `wanted` says keeps one channel, and the format it is in: R8,
/// or four bytes of color, sRGB or not as its settings say.
fn format_of(wanted: &ImageImport) -> (bool, ImportedFormat) {
    let single = wanted.texture_type == ImportTextureType::SingleChannel;
    let format = match (single, wanted.srgb()) {
        (true, _) => ImportedFormat::R8,
        (false, true) => ImportedFormat::Rgba8Srgb,
        (false, false) => ImportedFormat::Rgba8,
    };
    (single, format)
}

/// A 3D texture `size` texels wide, tall and deep, its texels `data` in `format`, written to
/// `artifact` as one level of a KTX2 file; what it made, from a source `source` texels across.
fn written(
    size: [u32; 3],
    data: Vec<u8>,
    format: ImportedFormat,
    source: (u32, u32),
    artifact: &Path,
) -> AbyssResult<ImportedTexture> {
    let [width, height, depth] = size;
    let bytes = data.len() as u64;
    let file = container::write(width, height, depth, 1, format.ktx2(), &[data])?;
    write_whole(artifact, &file).map_err(|error| refused(artifact, &error.to_string()))?;

    Ok(ImportedTexture {
        width,
        height,
        levels: 1,
        format: format as u32,
        bytes,
        source_width: source.0,
        source_height: source.1,
        depth,
    })
}

/// The ground round a 3D texture's preview, the dark a cubemap's preview leaves empty.
const GROUND: [f32; 3] = [24.0 / 255.0, 24.0 / 255.0, 28.0 / 255.0];

/// The cube's edges, a gray that shows through thin smoke.
const EDGE: [f32; 3] = [0.42, 0.42, 0.47];

/// How much of the edges shows over the smoke, so a dense volume still shows its cube.
const EDGE_OVER: f32 = 0.3;

/// How thick a texel of the fullest value is in the preview, the cube one across: seen through its
/// whole depth of it, the cube is all but opaque.
const THICKNESS: f32 = 4.0;

/// A 3D texture's import seen as a cube of smoke, `largest` pixels square: from `yaw` degrees round
/// its up axis and `pitch` degrees above it, its `channel` how thick it is at each point - and for
/// [`PreviewChannel::Rgb`] its color as well, how thick it is its brightest channel - with the
/// cube's edges behind it, and faintly over it. Up is the top of its slices, and at a yaw of 0 its
/// last slice is the face nearest, seen as its image holds it.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read, is no 3D texture, or holds fewer
/// texels than its size says; and for a `largest` of zero.
pub fn preview(
    artifact: &Path,
    channel: PreviewChannel,
    yaw: f32,
    pitch: f32,
    largest: u32,
) -> AbyssResult<Preview> {
    if largest == 0 {
        return Err(AbyssError::InvalidImage("a preview has to be at least one pixel".into()));
    }

    let bytes =
        std::fs::read(artifact).map_err(|error| unreadable(artifact, &error.to_string()))?;
    let reader = ktx2::Reader::new(&bytes[..])
        .map_err(|error| unreadable(artifact, &format!("not a KTX2 file: {error:?}")))?;
    let header = reader.header();
    let (width, height, depth) =
        (header.pixel_width, header.pixel_height.max(1), header.pixel_depth);
    if depth < 2 {
        return Err(unreadable(artifact, "it is not a 3D texture"));
    }
    let texel = match header.format.and_then(ImportedFormat::of) {
        Some(ImportedFormat::R8) => 1,
        Some(ImportedFormat::Rgba8 | ImportedFormat::Rgba8Srgb) => 4,
        _ => return Err(unreadable(artifact, "a format no 3D texture is imported as")),
    };
    let data = reader.levels().next().map(|level| level.data).unwrap_or_default();
    if data.len() < (width * height * depth) as usize * texel {
        return Err(unreadable(artifact, "it holds fewer texels than its size says"));
    }

    let volume = Volume { data, width, height, depth, texel, channel };
    let camera = Camera::of(yaw, pitch);
    let size = largest as usize;

    // The edges, on the ground the smoke is seen against.
    let mut ground = vec![GROUND; size * size];
    let mut edges = vec![false; size * size];
    for (from, to) in Camera::EDGES {
        let (a, b) = (camera.on_screen(from, size), camera.on_screen(to, size));
        let steps = (b[0] - a[0]).abs().max((b[1] - a[1]).abs()).ceil().max(1.0) as usize;
        for step in 0..=steps {
            let along = step as f32 / steps as f32;
            let (x, y) = (a[0] + (b[0] - a[0]) * along, a[1] + (b[1] - a[1]) * along);
            if (0.0..size as f32).contains(&x) && (0.0..size as f32).contains(&y) {
                let at = y as usize * size + x as usize;
                ground[at] = EDGE;
                edges[at] = true;
            }
        }
    }

    // Each ray marched a texel at a time, its rows shared among threads: a preview turned as the
    // pointer drags is drawn again every frame.
    let mut pixels = vec![0u8; size * size * 4];
    let threads = std::thread::available_parallelism().map_or(1, usize::from).min(size);
    let rows = size.div_ceil(threads);
    let step = 1.0 / width.max(height).max(depth) as f32;
    std::thread::scope(|scope| {
        for (band, out) in pixels.chunks_mut(rows * size * 4).enumerate() {
            let (volume, camera, ground, edges) = (&volume, &camera, &ground, &edges);
            scope.spawn(move || {
                for (index, pixel) in out.as_chunks_mut::<4>().0.iter_mut().enumerate() {
                    let at = band * rows * size + index;
                    let (color, shown) = camera.march(volume, at % size, at / size, size, step);
                    let seen: [f32; 3] = core::array::from_fn(|channel| {
                        let through = color[channel] + (1.0 - shown) * ground[at][channel];
                        if edges[at] {
                            through + (EDGE[channel] - through) * EDGE_OVER
                        } else {
                            through
                        }
                    });
                    let [r, g, b] = seen.map(|value| (value.clamp(0.0, 1.0) * 255.0).round() as u8);
                    *pixel = [r, g, b, u8::MAX];
                }
            });
        }
    });

    Ok(Preview { width: largest, height: largest, pixels })
}

/// A 3D texture's texels, as a preview reads them.
struct Volume<'a> {
    data: &'a [u8],
    width: u32,
    height: u32,
    depth: u32,
    texel: usize,
    channel: PreviewChannel,
}

impl Volume<'_> {
    /// How thick the texel at `x`, `y`, `z` is, from 0 to 1, and its color.
    fn texel(&self, x: u32, y: u32, z: u32) -> (f32, [f32; 3]) {
        let at = ((z * self.height + y) * self.width + x) as usize * self.texel;
        let read = |channel: usize| f32::from(self.data[at + channel]) / 255.0;
        if self.texel == 1 {
            // One channel, as a flat preview shows it gray; its alpha is all of it.
            return match self.channel {
                PreviewChannel::Alpha => (1.0, [1.0; 3]),
                _ => (read(0), [1.0; 3]),
            };
        }

        let color = [read(0), read(1), read(2)];
        match self.channel {
            PreviewChannel::Rgb => (color[0].max(color[1]).max(color[2]), color),
            PreviewChannel::Red => (color[0], [1.0; 3]),
            PreviewChannel::Green => (color[1], [1.0; 3]),
            PreviewChannel::Blue => (color[2], [1.0; 3]),
            PreviewChannel::Alpha => (read(3), [1.0; 3]),
        }
    }

    /// How thick it is at `point` of the cube, each side from 0 to 1, and its color there: blended
    /// between the eight texels round it, its edges held.
    fn sample(&self, point: [f32; 3]) -> (f32, [f32; 3]) {
        // Up is the top of a slice, whose rows run down.
        let at = [
            point[0] * self.width as f32 - 0.5,
            (1.0 - point[1]) * self.height as f32 - 0.5,
            point[2] * self.depth as f32 - 0.5,
        ];
        let sides = [self.width, self.height, self.depth];
        let mut low = [0u32; 3];
        let mut high = [0u32; 3];
        let mut part = [0.0f32; 3];
        for axis in 0..3 {
            let floor = at[axis].floor();
            let last = sides[axis] as f32 - 1.0;
            low[axis] = floor.clamp(0.0, last) as u32;
            high[axis] = (floor + 1.0).clamp(0.0, last) as u32;
            part[axis] = at[axis] - floor;
        }

        let mut thick = 0.0;
        let mut color = [0.0f32; 3];
        for corner in 0..8u32 {
            let pick = |axis: u32| (corner >> axis) & 1 == 1;
            let weight: f32 = (0..3u32)
                .map(
                    |axis| if pick(axis) { part[axis as usize] } else { 1.0 - part[axis as usize] },
                )
                .product();
            if weight == 0.0 {
                continue;
            }
            let corner_at: [u32; 3] =
                core::array::from_fn(|axis| if pick(axis as u32) { high[axis] } else { low[axis] });
            let (value, tint) = self.texel(corner_at[0], corner_at[1], corner_at[2]);
            thick += value * weight;
            for channel in 0..3 {
                color[channel] += tint[channel] * value * weight;
            }
        }

        if thick > 0.0 {
            color = color.map(|channel| channel / thick);
        }
        (thick, color)
    }
}

/// An orthographic view of the cube, centered on it and wide enough that it fits however it is
/// turned: its corners are sqrt(3) / 2 of a side from its middle.
struct Camera {
    /// From the cube's middle toward the camera.
    toward: [f32; 3],
    right: [f32; 3],
    up: [f32; 3],
}

impl Camera {
    /// Half the view's width, in the cube's sides: a little more than half its longest diagonal.
    const REACH: f32 = 0.9;

    /// The cube's twelve edges, its corners each a side from 0 to 1.
    const EDGES: [([f32; 3], [f32; 3]); 12] = [
        ([0.0, 0.0, 0.0], [1.0, 0.0, 0.0]),
        ([0.0, 1.0, 0.0], [1.0, 1.0, 0.0]),
        ([0.0, 0.0, 1.0], [1.0, 0.0, 1.0]),
        ([0.0, 1.0, 1.0], [1.0, 1.0, 1.0]),
        ([0.0, 0.0, 0.0], [0.0, 1.0, 0.0]),
        ([1.0, 0.0, 0.0], [1.0, 1.0, 0.0]),
        ([0.0, 0.0, 1.0], [0.0, 1.0, 1.0]),
        ([1.0, 0.0, 1.0], [1.0, 1.0, 1.0]),
        ([0.0, 0.0, 0.0], [0.0, 0.0, 1.0]),
        ([1.0, 0.0, 0.0], [1.0, 0.0, 1.0]),
        ([0.0, 1.0, 0.0], [0.0, 1.0, 1.0]),
        ([1.0, 1.0, 0.0], [1.0, 1.0, 1.0]),
    ];

    /// Seen from `yaw` degrees round the cube's up axis and `pitch` degrees above it; at a yaw of 0
    /// the camera looks along -Z at the last slice, +X to its right, so a slice reads as its image
    /// does.
    fn of(yaw: f32, pitch: f32) -> Self {
        let (yaw, pitch) = (yaw.to_radians(), pitch.clamp(-89.0, 89.0).to_radians());
        let toward = [pitch.cos() * yaw.sin(), pitch.sin(), pitch.cos() * yaw.cos()];
        let right = normalized(cross([0.0, 1.0, 0.0], toward));
        let up = cross(toward, right);
        Self { toward, right, up }
    }

    /// Where `point` of the cube, each side from 0 to 1, falls on a view `size` pixels square.
    fn on_screen(&self, point: [f32; 3], size: usize) -> [f32; 2] {
        let centered = point.map(|side| side - 0.5);
        let half = size as f32 / 2.0;
        [
            half + dot(centered, self.right) / Self::REACH * half,
            half - dot(centered, self.up) / Self::REACH * half,
        ]
    }

    /// The light pixel `x`, `y` of a view `size` pixels square sees through the cube, its color
    /// premultiplied, and how much of what is behind it is hidden: steps `step` of a side long, a
    /// texel's, blended from front to back.
    fn march(
        &self,
        volume: &Volume,
        x: usize,
        y: usize,
        size: usize,
        step: f32,
    ) -> ([f32; 3], f32) {
        let half = size as f32 / 2.0;
        let across = (x as f32 + 0.5 - half) / half * Self::REACH;
        let down = (half - y as f32 - 0.5) / half * Self::REACH;
        let origin: [f32; 3] = core::array::from_fn(|axis| {
            across * self.right[axis] + down * self.up[axis] + 2.0 * self.toward[axis] + 0.5
        });
        let direction = self.toward.map(|axis| -axis);

        // Where the ray is inside the cube, by its six faces.
        let (mut enter, mut leave) = (f32::NEG_INFINITY, f32::INFINITY);
        for axis in 0..3 {
            if direction[axis].abs() < 1e-6 {
                if !(0.0..=1.0).contains(&origin[axis]) {
                    return ([0.0; 3], 0.0);
                }
                continue;
            }
            let near = -origin[axis] / direction[axis];
            let far = (1.0 - origin[axis]) / direction[axis];
            enter = enter.max(near.min(far));
            leave = leave.min(near.max(far));
        }
        if leave <= enter {
            return ([0.0; 3], 0.0);
        }

        let mut color = [0.0f32; 3];
        let mut shown = 0.0f32;
        let mut along = enter + step / 2.0;
        while along < leave && shown < 0.995 {
            let point = core::array::from_fn(|axis| origin[axis] + direction[axis] * along);
            let (thick, tint) = volume.sample(point);
            if thick > 0.0 {
                let here = 1.0 - (-thick * THICKNESS * step).exp();
                for channel in 0..3 {
                    color[channel] += (1.0 - shown) * here * tint[channel];
                }
                shown += (1.0 - shown) * here;
            }
            along += step;
        }
        (color, shown)
    }
}

fn dot(a: [f32; 3], b: [f32; 3]) -> f32 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}

fn cross(a: [f32; 3], b: [f32; 3]) -> [f32; 3] {
    [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
}

fn normalized(a: [f32; 3]) -> [f32; 3] {
    let length = dot(a, a).sqrt();
    a.map(|side| side / length)
}
