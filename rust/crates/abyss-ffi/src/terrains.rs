//! Terrains: their ground read by a game's code, and their files made and handed over by the
//! editor; see `abyss_core::terrain`.

use super::*;

/// Writes the height of the ground of the Terrain on `entity` under `x`, `y`, `z` in the world to
/// `out_height`: where a line straight up the terrain's own Y through the point meets it, kept to
/// its edge off it. Its file is read now where the world does not hold it yet.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_height` must be valid for writing an `f32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_terrains_height_at(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
    out_height: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let height = handle.world.terrain_height_at(entity, [x, y, z])?;
        // SAFETY: forwarded to the caller's obligation on `out_height`.
        unsafe { write_out(out_height, height, "out_height") }
    })
}

/// Writes which way is up from the ground of the Terrain on `entity` under `x`, `y`, `z` in the
/// world, in the world, to `out_normal`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_normal` must be valid for writing three `f32`s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_terrains_normal_at(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
    out_normal: *mut [f32; 3],
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let normal = handle.world.terrain_normal_at(entity, [x, y, z])?;
        // SAFETY: forwarded to the caller's obligation on `out_normal`.
        unsafe { write_out(out_normal, normal, "out_normal") }
    })
}

/// Writes which of the Terrain on `entity`'s layers is most there under `x`, `y`, `z` in the world,
/// the first 0, to `out_layer`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_layer` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_terrains_layer_at(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
    z: f32,
    out_layer: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let layer = handle.world.terrain_layer_at(entity, [x, y, z])?;
        // SAFETY: forwarded to the caller's obligation on `out_layer`.
        unsafe { write_out(out_layer, layer, "out_layer") }
    })
}

/// Writes how many samples a side the Terrain on `entity` has to `out_resolution`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_resolution` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_resolution(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_resolution: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let resolution = handle.world.terrain_resolution(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_resolution`.
        unsafe { write_out(out_resolution, resolution, "out_resolution") }
    })
}

/// Writes where the file of the Terrain on `entity` made `resolution` samples a side is to
/// `out_bytes`, and how many bytes it is to `out_length`: the world keeps them until its next call
/// that makes a terrain's file or heights. What the editor writes and hands back with
/// [`abyss_terrains_hold`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing a pointer and `out_length` a
/// `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_resampled(
    world: *mut AbyssWorldHandle,
    entity: u64,
    resolution: u32,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let made = handle.world.terrain_resampled(entity, resolution)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
    })
}

/// Writes where the file of the Terrain on `entity` with the heights the `length` bytes at `bytes`
/// hold in `format` - 0 a 16-bit grayscale PNG, 1 raw 16-bit heights - in place of its own is to
/// `out_bytes`, and how many bytes it is to `out_length`, as [`abyss_terrains_resampled`] does.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `length` bytes, `out_bytes` valid
/// for writing a pointer and `out_length` a `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_with_heights(
    world: *mut AbyssWorldHandle,
    entity: u64,
    bytes: *const u8,
    length: u64,
    format: u32,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `bytes`.
        let given = unsafe { bytes_arg(bytes, length, "bytes") }?;
        let made = handle.world.terrain_with_heights(entity, given, heights_format(format)?)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
    })
}

/// Writes where the heights of the Terrain on `entity`, as a file of `format` as
/// [`abyss_terrains_with_heights`] numbers them, are to `out_bytes`, and how many bytes they are to
/// `out_length`, as [`abyss_terrains_resampled`] does.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing a pointer and `out_length` a
/// `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_heights(
    world: *mut AbyssWorldHandle,
    entity: u64,
    format: u32,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let made = handle.world.terrain_heights(entity, heights_format(format)?)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
    })
}

/// Writes where the file of the Terrain on `entity` with layer `layer` taken away, its weight given
/// to the rest, is to `out_bytes`, and how many bytes it is to `out_length`, as
/// [`abyss_terrains_resampled`] does.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing a pointer and `out_length` a
/// `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_without_layer(
    world: *mut AbyssWorldHandle,
    entity: u64,
    layer: u32,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let made = handle.world.terrain_without_layer(entity, layer)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
    })
}

/// Keeps the `length` bytes at `bytes`, a terrain's file, as what the file whose identity is
/// `file_low` and `file_high` holds, newer than any before: what the editor hands the world as it
/// writes the file, so every Terrain naming it is drawn and read as written. Returns
/// [`AbyssError::InvalidTerrain`] for bytes that are no terrain's file, and for no file.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `length` bytes.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_hold(
    world: *mut AbyssWorldHandle,
    file_low: u64,
    file_high: u64,
    bytes: *const u8,
    length: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `bytes`.
        let given = unsafe { bytes_arg(bytes, length, "bytes") }?;
        handle.world.hold_terrain([file_low, file_high], given)
    })
}

/// The format of heights the ABI numbers `code`.
#[cfg(feature = "editor")]
fn heights_format(code: u32) -> AbyssResult<abyss_core::terrain::data::HeightsFormat> {
    abyss_core::terrain::data::HeightsFormat::from_code(code).ok_or_else(|| {
        AbyssError::InvalidTerrain(format!("{code} numbers no format of heights: 0 PNG, 1 raw"))
    })
}

/// Keeps `made` in the world's handle until its next call that makes a terrain's file or heights,
/// and writes where it is and how long to the out pointers.
///
/// # Safety
///
/// `out_bytes` must be valid for writing a pointer and `out_length` a `u64`.
#[cfg(feature = "editor")]
unsafe fn keep_terrain_bytes(
    handle: &mut AbyssWorldHandle,
    made: Vec<u8>,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> AbyssResult<()> {
    handle.terrain_bytes = made;
    // SAFETY: forwarded to the caller's obligations on the out pointers.
    unsafe {
        write_out(out_bytes, handle.terrain_bytes.as_ptr(), "out_bytes")?;
        write_out(out_length, handle.terrain_bytes.len() as u64, "out_length")
    }
}
