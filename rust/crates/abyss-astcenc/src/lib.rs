//! ARM's ASTC encoder, astcenc: levels of four bytes a texel compressed into ASTC's blocks, and
//! blocks decoded back into texels as a GPU decodes them.
//!
//! ASTC keeps every block in sixteen bytes, whatever its size — four by four texels, eight bits a
//! texel, up to eight by eight, two — so a block's size is how much of the picture is kept. Each
//! block is whole: a level whose sides are not multiples of its block's is encoded with the
//! texels its last blocks lack made from its edges, and the GPU samples only the ones it has.
//!
//! What crosses into astcenc goes through the engine's own shim (`shim/abyss_astcenc.cpp`), which
//! fills astcenc's structures from plain numbers, so nothing here mirrors their layouts.

use std::ffi::{CStr, c_char, c_int, c_uint, c_void};
use std::ptr::NonNull;

unsafe extern "C" {
    fn abyss_astc_encoder(
        block_x: c_uint,
        block_y: c_uint,
        srgb: c_int,
        quality: f32,
        flags: c_uint,
        error: *mut c_int,
    ) -> *mut c_void;
    fn abyss_astc_encode(
        context: *mut c_void,
        texels: *const u8,
        width: c_uint,
        height: c_uint,
        out: *mut u8,
        out_len: usize,
    ) -> c_int;
    fn abyss_astc_decode(
        block_x: c_uint,
        block_y: c_uint,
        srgb: c_int,
        data: *const u8,
        len: usize,
        width: c_uint,
        height: c_uint,
        texels: *mut u8,
    ) -> c_int;
    fn abyss_astc_free(context: *mut c_void);
    fn abyss_astc_error(error: c_int) -> *const c_char;
}

/// astcenc's `ASTCENC_FLG_USE_ALPHA_WEIGHT` (astcenc/Source/astcenc.h): each texel's color error
/// weighed by its alpha, so a block spends its precision where it shows.
const USE_ALPHA_WEIGHT: c_uint = 1 << 2;

/// How long astcenc searches for each block's encoding: its presets (astcenc.h, `ASTCENC_PRE_*`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Quality {
    /// `ASTCENC_PRE_FAST`.
    Fast,
    /// `ASTCENC_PRE_MEDIUM`, which astcenc's own tool defaults to.
    Medium,
    /// `ASTCENC_PRE_THOROUGH`.
    Thorough,
}

impl Quality {
    fn preset(self) -> f32 {
        match self {
            Self::Fast => 10.0,
            Self::Medium => 60.0,
            Self::Thorough => 98.0,
        }
    }
}

/// How many bytes a level `width` by `height` takes in blocks `block_width` by `block_height`:
/// sixteen a block, each block whole.
#[must_use]
pub fn level_bytes(block_width: u32, block_height: u32, width: u32, height: u32) -> usize {
    width.div_ceil(block_width) as usize * height.div_ceil(block_height) as usize * 16
}

/// An encoder of one block size, its colors sRGB-encoded or numbers, at one quality: astcenc's
/// context, made once for every level of a texture. One thread uses it at a time.
pub struct Encoder {
    context: NonNull<c_void>,
    block_width: u32,
    block_height: u32,
}

// SAFETY: astcenc's context is plain memory, made for one thread at a time (`abyss_astc_encoder`
// makes it for one), and `encode` takes it by `&mut`, so no two threads use it at once.
unsafe impl Send for Encoder {}

impl Encoder {
    /// An encoder of blocks `block_width` by `block_height`, which ASTC has from four by four to
    /// twelve by twelve: colors sRGB-encoded where `srgb`, and each texel's color weighed by its
    /// alpha where `weigh_alpha`, for a picture some of which shows through.
    ///
    /// # Errors
    ///
    /// astcenc's own words, for a block size ASTC has not.
    pub fn new(
        block_width: u32,
        block_height: u32,
        srgb: bool,
        quality: Quality,
        weigh_alpha: bool,
    ) -> Result<Self, String> {
        let mut error = 0;
        let flags = if weigh_alpha { USE_ALPHA_WEIGHT } else { 0 };
        // SAFETY: `error` is valid for writing; the shim reads nothing else of the caller's.
        let context = unsafe {
            abyss_astc_encoder(
                block_width,
                block_height,
                c_int::from(srgb),
                quality.preset(),
                flags,
                &mut error,
            )
        };
        match NonNull::new(context) {
            Some(context) => Ok(Self { context, block_width, block_height }),
            None => Err(said(error)),
        }
    }

    /// A level `width` by `height`, `texels` four bytes each, as blocks: [`level_bytes`] of them.
    ///
    /// # Errors
    ///
    /// For `texels` that are not four bytes for each texel of the level, or astcenc's own words.
    pub fn encode(&mut self, texels: &[u8], width: u32, height: u32) -> Result<Vec<u8>, String> {
        if texels.len() != width as usize * height as usize * 4 {
            return Err(format!(
                "{} bytes are not a level of {width} by {height} texels, four bytes each",
                texels.len()
            ));
        }

        let mut blocks = vec![0u8; level_bytes(self.block_width, self.block_height, width, height)];
        // SAFETY: the context is this encoder's own and live; `texels` holds the whole level, as
        // checked, and `blocks` the bytes its length says.
        let status = unsafe {
            abyss_astc_encode(
                self.context.as_ptr(),
                texels.as_ptr(),
                width,
                height,
                blocks.as_mut_ptr(),
                blocks.len(),
            )
        };
        if status == 0 { Ok(blocks) } else { Err(said(status)) }
    }
}

impl Drop for Encoder {
    fn drop(&mut self) {
        // SAFETY: the context was made by `abyss_astc_encoder` and is given back once.
        unsafe { abyss_astc_free(self.context.as_ptr()) }
    }
}

/// Blocks `block_width` by `block_height` of a level `width` by `height` decoded into four bytes a
/// texel, as a GPU decodes them: colors sRGB-encoded where `srgb`.
///
/// # Errors
///
/// For `blocks` fewer than the level takes, or astcenc's own words.
pub fn decode(
    blocks: &[u8],
    block_width: u32,
    block_height: u32,
    srgb: bool,
    width: u32,
    height: u32,
) -> Result<Vec<u8>, String> {
    let wanted = level_bytes(block_width, block_height, width, height);
    if blocks.len() < wanted {
        return Err(format!(
            "{} bytes are fewer than the {wanted} of a level of {width} by {height} texels in blocks of {block_width} by {block_height}",
            blocks.len()
        ));
    }

    let mut texels = vec![0u8; width as usize * height as usize * 4];
    // SAFETY: `blocks` holds the level's blocks, as checked, and `texels` four bytes for each of
    // its texels.
    let status = unsafe {
        abyss_astc_decode(
            block_width,
            block_height,
            c_int::from(srgb),
            blocks.as_ptr(),
            wanted,
            width,
            height,
            texels.as_mut_ptr(),
        )
    };
    if status == 0 { Ok(texels) } else { Err(said(status)) }
}

/// What astcenc says an error it returned means.
fn said(error: c_int) -> String {
    // SAFETY: astcenc returns a static string for every error, or null for a number it has not.
    let words = unsafe { abyss_astc_error(error) };
    if words.is_null() {
        return format!("astcenc error {error}");
    }
    // SAFETY: a static, null-terminated string of astcenc's.
    unsafe { CStr::from_ptr(words) }.to_string_lossy().into_owned()
}

#[cfg(test)]
mod tests;
