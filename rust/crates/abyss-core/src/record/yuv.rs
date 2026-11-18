//! A picture as H.264 takes it: NV12, brightness at every pixel and color at every other pixel each
//! way, in BT.709's numbers for HD video or BT.601's for a smaller one.

use super::Matrix;

/// Each weight times what a byte of brightness is in video's range — 219 steps of the 255, black
/// at 16 — in sixty-five-thousand-five-hundred-and-thirty-sixths: the brightness of red, green and
/// blue, adding up to 219/255 of 65536: BT.709's 0.2126, 0.7152 and 0.0722 (ITU-R BT.709-6), or
/// BT.601's 0.299, 0.587 and 0.114 (ITU-R BT.601-7).
const fn brightness(matrix: Matrix) -> [i32; 3] {
    match matrix {
        Matrix::Bt709 => [11_966, 40_254, 4_064],
        Matrix::Bt601 => [16_829, 33_039, 6_416],
    }
}

/// Blue less the brightness, over twice blue's distance from it at full blue — 1.8556 for BT.709,
/// 1.772 for BT.601 — times 224/255 of 65536, as each standard quantizes it, for red, green and
/// blue: adding up to nothing, so a gray has no color.
const fn blue(matrix: Matrix) -> [i32; 3] {
    match matrix {
        Matrix::Bt709 => [-6_596, -22_188, 28_784],
        Matrix::Bt601 => [-9_714, -19_070, 28_784],
    }
}

/// Red less the brightness, over 1.5748 for BT.709 and 1.402 for BT.601, likewise.
const fn red(matrix: Matrix) -> [i32; 3] {
    match matrix {
        Matrix::Bt709 => [28_784, -26_145, -2_639],
        Matrix::Bt601 => [28_784, -24_103, -4_681],
    }
}

/// `rgba`, `width` by `height` pixels from the top left, `stride` bytes a row, written into `out` as
/// NV12 in `matrix`'s numbers: a byte of brightness a pixel, row by row, and then for each two by
/// two of pixels its color as two bytes, blue's difference and red's, row by row. Its bytes are read
/// as the R'G'B' of video, which an sRGB picture's are near enough to — what every recorder of a
/// game does. Each side even.
pub fn nv12(
    rgba: &[u8],
    stride: usize,
    width: u32,
    height: u32,
    matrix: Matrix,
    out: &mut Vec<u8>,
) {
    let (width, height) = (width as usize, height as usize);
    let (y, cb, cr) = (brightness(matrix), blue(matrix), red(matrix));
    out.clear();
    out.resize(width * height * 3 / 2, 0);
    let (luma, chroma) = out.split_at_mut(width * height);

    for row in 0..height {
        let line = &rgba[row * stride..row * stride + width * 4];
        for (x, pixel) in line.as_chunks::<4>().0.iter().enumerate() {
            let [r, g, b] = [i32::from(pixel[0]), i32::from(pixel[1]), i32::from(pixel[2])];
            let value = (16 << 16) + y[0] * r + y[1] * g + y[2] * b + (1 << 15);
            luma[row * width + x] = (value >> 16).clamp(0, 255) as u8;
        }
    }

    for row in 0..height / 2 {
        let (top, bottom) = (&rgba[2 * row * stride..], &rgba[(2 * row + 1) * stride..]);
        for x in 0..width / 2 {
            let mut sum = [0i32; 3];
            for line in [top, bottom] {
                for pixel in line[x * 8..x * 8 + 8].as_chunks::<4>().0 {
                    for (channel, value) in sum.iter_mut().zip(pixel) {
                        *channel += i32::from(*value);
                    }
                }
            }
            // The four's sum, so a quarter as much again in the shift.
            let color = |weights: [i32; 3]| {
                let value = (128 << 18)
                    + weights[0] * sum[0]
                    + weights[1] * sum[1]
                    + weights[2] * sum[2]
                    + (1 << 17);
                (value >> 18).clamp(0, 255) as u8
            };
            chroma[row * width + 2 * x] = color(cb);
            chroma[row * width + 2 * x + 1] = color(cr);
        }
    }
}
