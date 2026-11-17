//! BC1's color block: exact where an encoder started from gray loses an edge, near everywhere
//! else, and in the order and layout a GPU reads.

use super::{encode_block, encode_level};

/// Sixteen texels, each what `texel` says of its place.
fn block(texel: impl Fn(usize) -> [u8; 4]) -> [[u8; 4]; 16] {
    std::array::from_fn(texel)
}

/// A block as a GPU reads it back, four bytes a texel.
fn decoded(block: &[u8]) -> [[u8; 4]; 16] {
    let mut bytes = [0u8; 64];
    bcdec_rs::bc1(block, &mut bytes, 16);
    std::array::from_fn(|at| {
        [bytes[at * 4], bytes[at * 4 + 1], bytes[at * 4 + 2], bytes[at * 4 + 3]]
    })
}

/// How far a block read back is from what it was made from, channel by channel.
fn error(made_from: &[[u8; 4]; 16], read: &[[u8; 4]; 16]) -> u32 {
    made_from
        .iter()
        .zip(read)
        .flat_map(|(a, b)| a[..3].iter().zip(&b[..3]).map(|(x, y)| u32::from(x.abs_diff(*y))))
        .sum()
}

/// Colors that differ along a line square to gray — red beside blue, red beside green — are
/// kept exactly, where starting the search from gray made each block its average.
#[test]
fn an_edge_square_to_gray_is_kept_exactly() {
    let red_blue = block(|at| if at % 4 < 3 { [255, 0, 0, 255] } else { [0, 0, 255, 255] });
    let red_green = block(|at| if at % 4 < 2 { [255, 0, 0, 255] } else { [0, 255, 0, 255] });

    for texels in [red_blue, red_green] {
        assert_eq!(decoded(&encode_block(&texels)), texels);
    }
}

/// One color is the nearest BC1 keeps, every texel of it, opaque.
#[test]
fn a_flat_color_is_the_nearest_kept() {
    let texels = block(|_| [200, 100, 50, 255]);
    let read = decoded(&encode_block(&texels));

    assert!(read.iter().all(|texel| *texel == read[0]), "{read:?}");
    assert!(
        read[0].iter().zip([200, 100, 50, 255]).all(|(got, want)| got.abs_diff(want) <= 4),
        "{:?}",
        read[0]
    );
}

/// Two colors are always in four-color order, the greater first, so no texel is ever BC1's
/// transparent black.
#[test]
fn the_greater_color_is_first_and_every_texel_opaque() {
    for shade in [0u8, 1, 37, 128, 254, 255] {
        let texels = block(|at| {
            let value = shade.wrapping_add((at * 13) as u8);
            [value, 255 - value, shade, 255]
        });
        let made = encode_block(&texels);
        let (first, second) =
            (u16::from_le_bytes([made[0], made[1]]), u16::from_le_bytes([made[2], made[3]]));

        assert!(first >= second, "{first} then {second}");
        assert!(decoded(&made).iter().all(|texel| texel[3] == 255), "opaque at {shade}");
    }
}

/// Nearer the picture than Intel's ISPC encoder over blocks like a photograph's: two colors
/// blended across each, with noise.
#[test]
fn nearer_than_the_encoder_started_from_gray() {
    let mut seed = 12_345u32;
    let mut random = move || {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        seed
    };

    let (mut ours, mut theirs) = (0u32, 0u32);
    for _ in 0..200 {
        let (from, to) =
            ([0, 0, 0].map(|_: u8| random() as u8), [0, 0, 0].map(|_: u8| random() as u8));
        let noise: Vec<i32> = (0..48).map(|_| (random() % 17) as i32 - 8).collect();
        let texels = block(|at| {
            let along = (at % 4 + at / 4) as f32 / 6.0;
            let mut texel = [0, 0, 0, 255];
            for channel in 0..3 {
                let blended =
                    f32::from(from[channel]) * (1.0 - along) + f32::from(to[channel]) * along;
                texel[channel] = (blended as i32 + noise[at * 3 + channel]).clamp(0, 255) as u8;
            }
            texel
        });

        let bytes: Vec<u8> = texels.iter().flatten().copied().collect();
        let intel = intel_tex_2::bc1::compress_blocks(&intel_tex_2::RgbaSurface {
            data: &bytes,
            width: 4,
            height: 4,
            stride: 16,
        });
        ours += error(&texels, &decoded(&encode_block(&texels)));
        theirs += error(&texels, &decoded(&intel));
    }

    assert!(ours < theirs, "ours {ours} against Intel's {theirs}");
}

/// A level is its blocks, row by row, left to right.
#[test]
fn a_level_is_its_blocks_row_by_row() {
    // 8 by 8: red, blue on the top row of blocks; green, white below.
    let colors = [[255, 0, 0, 255], [0, 0, 255, 255], [0, 255, 0, 255], [255, 255, 255, 255]];
    let rgba: Vec<u8> =
        (0..64).flat_map(|at: usize| colors[(at / 8) / 4 * 2 + (at % 8) / 4]).collect();

    let blocks = encode_level(&rgba, 8, 8);
    assert_eq!(blocks.len(), 4 * 8);
    for (made, color) in blocks.as_chunks::<8>().0.iter().zip(colors) {
        assert_eq!(decoded(made)[0], color);
    }
}
