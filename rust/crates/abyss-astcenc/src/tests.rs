use super::*;

/// A level of smooth color, see-through toward its right where `alpha`: what a texture's
/// surfaces mostly are, which every block size keeps well.
fn smooth(width: u32, height: u32, alpha: bool) -> Vec<u8> {
    let mut texels = Vec::with_capacity(width as usize * height as usize * 4);
    for y in 0..height {
        for x in 0..width {
            let (u, v) = (x as f32 / width as f32, y as f32 / height as f32);
            texels.extend_from_slice(&[
                (u * 255.0) as u8,
                (v * 255.0) as u8,
                ((1.0 - u) * 200.0) as u8,
                if alpha { (255.0 - u * 255.0) as u8 } else { 255 },
            ]);
        }
    }
    texels
}

/// A level of one ramp, its color fading out to its right: every texel on one line between two
/// colors, which a block of any size keeps, however few of its texels the level has.
fn ramp(width: u32, height: u32) -> Vec<u8> {
    (0..height)
        .flat_map(|_| 0..width)
        .flat_map(|x| {
            let u = (x as f32 + 0.5) / width as f32;
            [
                (u * 255.0) as u8,
                (u * 128.0) as u8,
                ((1.0 - u) * 200.0) as u8,
                (255.0 - u * 200.0) as u8,
            ]
        })
        .collect()
}

/// The worst any channel of any texel differs between the two.
fn worst(made: &[u8], wanted: &[u8]) -> u8 {
    made.iter().zip(wanted).map(|(made, wanted)| made.abs_diff(*wanted)).max().unwrap_or(0)
}

/// Each block size ASTC's phones take is sixteen bytes a block, whole blocks counted, and decodes
/// to what it was made from, near enough that a smooth picture is the same picture: the larger the
/// block, the less of it kept.
#[test]
fn a_level_is_encoded_and_decoded_again_at_each_block_size() {
    let (width, height) = (64, 48);
    let texels = smooth(width, height, false);
    let mut errors = Vec::new();

    for (block, worst_allowed) in [(4, 6), (5, 8), (6, 10), (8, 14)] {
        let mut encoder = Encoder::new(block, block, false, Quality::Medium, false).unwrap();
        let blocks = encoder.encode(&texels, width, height).unwrap();
        assert_eq!(blocks.len(), level_bytes(block, block, width, height), "{block}x{block}");
        assert_eq!(
            blocks.len(),
            width.div_ceil(block) as usize * height.div_ceil(block) as usize * 16
        );

        let decoded = decode(&blocks, block, block, false, width, height).unwrap();
        let error = worst(&decoded, &texels);
        assert!(error <= worst_allowed, "{block}x{block}: {error}");
        errors.push(error);
    }

    assert!(errors.first() <= errors.last(), "{errors:?}");
}

/// A level whose sides are no multiple of its block's is encoded in whole blocks, its texels all
/// kept, and the GPU's last blocks hold only what the level has: one encoder making every level
/// of a texture, its mipmaps smaller than a block too. Its color weighed by its alpha, what shows
/// of it is what was made.
#[test]
fn a_level_not_whole_blocks_is_kept_whole_and_one_encoder_makes_every_level() {
    let mut encoder = Encoder::new(6, 6, true, Quality::Fast, true).unwrap();
    for (width, height) in [(30, 20), (15, 10), (7, 5), (3, 2), (1, 1)] {
        let texels = ramp(width, height);
        let blocks = encoder.encode(&texels, width, height).unwrap();
        assert_eq!(blocks.len(), level_bytes(6, 6, width, height), "{width}x{height}");

        let decoded = decode(&blocks, 6, 6, true, width, height).unwrap();
        assert_eq!(decoded.len(), texels.len());
        let error = worst(&shown(&decoded), &shown(&texels));
        assert!(error <= 6, "{width}x{height}: {error}");
    }
}

/// Each texel's color as much of it as shows, and its alpha: what a picture some of which shows
/// through looks like, a clear texel's color unseen.
fn shown(texels: &[u8]) -> Vec<u8> {
    texels
        .as_chunks::<4>()
        .0
        .iter()
        .flat_map(|&[r, g, b, a]| {
            let seen = |channel: u8| (u16::from(channel) * u16::from(a) / 255) as u8;
            [seen(r), seen(g), seen(b), a]
        })
        .collect()
}

/// Opaque in, opaque out: a picture nothing of which shows through stays so.
#[test]
fn an_opaque_level_stays_opaque() {
    let texels = smooth(32, 32, false);
    let mut encoder = Encoder::new(8, 8, true, Quality::Medium, false).unwrap();
    let blocks = encoder.encode(&texels, 32, 32).unwrap();
    let decoded = decode(&blocks, 8, 8, true, 32, 32).unwrap();
    assert!(decoded.iter().skip(3).step_by(4).all(|&alpha| alpha == 255));
}

/// A block ASTC has not, texels that are not the level, and blocks fewer than it takes are each
/// refused, saying so.
#[test]
fn what_cannot_be_encoded_or_decoded_is_refused() {
    let refused = Encoder::new(7, 3, false, Quality::Fast, false).err().unwrap();
    assert_eq!(refused, "ASTCENC_ERR_BAD_BLOCK_SIZE");

    let mut encoder = Encoder::new(4, 4, false, Quality::Fast, false).unwrap();
    let short = encoder.encode(&[0; 12], 2, 2).unwrap_err();
    assert!(short.contains("not a level of 2 by 2"), "{short}");

    let fewer = decode(&[0; 16], 4, 4, false, 8, 8).unwrap_err();
    assert!(fewer.contains("fewer than the 64"), "{fewer}");
}
