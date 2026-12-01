//! The studio the editor's preview stands what it shows in: a gray room, lighter above than below,
//! with a soft light where the preview's own light is and a fainter one behind, as the two cubes
//! Bevy's `EnvironmentMapLight` lights with. A metal has nothing to reflect without it, and shows
//! as a flat gray.
//!
//! # Around the camera
//!
//! The room is laid out as the camera sees it, looking along -Z with +Y up, and the preview turns it
//! with the camera (`crate::preview`): Bevy samples an environment along its view's rotation's
//! inverse (bevy_pbr 0.20.1, `src/light_probe/mod.rs:540`), so turning round what is shown shows
//! it turned under lights that stay where they are, as a preview's light does.
//!
//! # Made once
//!
//! Filtered on the CPU by the filter a sky's import uses (`super::cube::light`), at
//! [`STUDIO_SIDE`] texels a face, which its soft lights need no more than.

#[cfg(test)]
mod tests;

use std::path::Path;

use bevy_image::{CompressedImageFormats, Image, ImageSamplerDescriptor};

use super::cube::light::{self, Level};
use super::cube::{direction, encoded_level, seen};
use super::resample::Linear;
use super::{ImportedFormat, container, read_cube_bytes};
use crate::error::AbyssResult;

/// How many texels across each face of the studio is.
pub const STUDIO_SIDE: u32 = 64;

/// The way the main soft light is from what is shown, as the camera sees it: above, to the left,
/// and towards the camera, where the preview's directional light shines from.
const KEY: [f32; 3] = [-1.0, 1.4, 1.0];

/// The way the fainter one is: above, to the right and behind, lighting an edge.
const RIM: [f32; 3] = [1.0, 0.5, -1.0];

/// The studio's light: its diffuse cube, then its specular one, mipmapped as a surface's roughness
/// picks a level.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`](crate::error::AbyssError::InvalidImage) where a cube made could not
/// be read back, which would be the engine's mistake.
pub fn light() -> AbyssResult<[Image; 2]> {
    let faces: [Linear; 6] = std::array::from_fn(|face| {
        let mut data = Vec::with_capacity((STUDIO_SIDE * STUDIO_SIDE * 4) as usize);
        for y in 0..STUDIO_SIDE {
            for x in 0..STUDIO_SIDE {
                let toward = seen(direction(face, x as f32 + 0.5, y as f32 + 0.5, STUDIO_SIDE));
                let shade = room(toward);
                data.extend([shade, shade, shade, 1.0]);
            }
        }
        Linear { width: STUDIO_SIDE, height: STUDIO_SIDE, data }
    });

    let (diffuse, specular) = light::maps(&faces);
    Ok([cube(std::slice::from_ref(&diffuse))?, cube(&specular)?])
}

/// How bright the studio is toward `toward`, as the camera sees it; light as a sky holds it, a
/// white wall's being about a half.
pub fn room(toward: [f32; 3]) -> f32 {
    let toward = unit(toward);
    let up = toward[1];

    // Light above, the horizon a little darker, and a dark floor below it.
    let walls = if up >= 0.0 { 0.3 + 0.25 * up } else { 0.3 * (1.0 + 3.0 * up).max(0.1) };
    walls + 6.0 * soft(toward, KEY, 14.0, 22.0) + 2.0 * soft(toward, RIM, 10.0, 18.0)
}

/// One toward the middle of a soft light round `axis`, falling to none from `inner` to `outer`
/// degrees off it.
fn soft(toward: [f32; 3], axis: [f32; 3], inner: f32, outer: f32) -> f32 {
    let axis = unit(axis);
    let cosine = toward[0] * axis[0] + toward[1] * axis[1] + toward[2] * axis[2];
    let (near, far) = (inner.to_radians().cos(), outer.to_radians().cos());
    let along = ((cosine - far) / (near - far)).clamp(0.0, 1.0);
    along * along * (3.0 - 2.0 * along)
}

fn unit([x, y, z]: [f32; 3]) -> [f32; 3] {
    let length = (x * x + y * y + z * z).sqrt().max(f32::MIN_POSITIVE);
    [x / length, y / length, z / length]
}

/// A cube texture of `levels`, written as a sky's light is imported and read back as one is.
fn cube(levels: &[Level]) -> AbyssResult<Image> {
    let encoded: Vec<Vec<u8>> = levels.iter().map(encoded_level).collect();
    let side = levels[0].size;
    let file = container::write(side, side, 1, 6, ImportedFormat::Rgb9e5.ktx2(), &encoded)?;
    read_cube_bytes(
        Path::new("studio"),
        &file,
        ImageSamplerDescriptor::linear(),
        CompressedImageFormats::NONE,
    )
}
