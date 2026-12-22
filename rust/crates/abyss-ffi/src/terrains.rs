//! Terrains: their ground read by a game's code and by the packages that meet it, and their files
//! made and handed over by the editor; see `abyss_core::terrain`.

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

/// Writes the version of the ground of the Terrain on `entity` to `out_version`: never 0, it
/// changes only as the terrain's heights, its size or the file it names do, so what is made of its
/// ground is made again only then. Its file is read now where the world does not hold it yet.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_version` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_terrains_ground_version(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_version: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let ground = handle.world.terrain_ground(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_version`.
        unsafe { write_out(out_version, ground.version, "out_version") }
    })
}

/// Writes the ground of the Terrain on `entity`: its version, as
/// [`abyss_terrains_ground_version`] says it, to `out_version`; how many samples a side it has to
/// `out_resolution`; its width along X, the height its highest ground stands at and its length
/// along Z to `out_size`; and where its heights are to `out_heights`, one a sample, row by row
/// from its corner toward -X and -Z, each row along X, 0 to 65535 from its ground to its full
/// height. The world keeps the heights until its next call that reads a terrain's ground.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_version` must be valid for writing a `u64`, `out_resolution`
/// a `u32`, `out_size` three `f32`s and `out_heights` a pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_terrains_ground(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_version: *mut u64,
    out_resolution: *mut u32,
    out_size: *mut [f32; 3],
    out_heights: *mut *const u16,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let ground = handle.world.terrain_ground(entity)?;
        let data = handle.terrain_ground.insert(ground.data);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_version, ground.version, "out_version")?;
            write_out(out_resolution, data.resolution(), "out_resolution")?;
            write_out(out_size, ground.size.to_array(), "out_size")?;
            write_out(out_heights, data.heights().as_ptr(), "out_heights")
        }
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

/// A step of a brush's stroke, as C# says it: from where to where it goes in the world, over how
/// many seconds, and how it works (`abyss_core::terrain::brush::Brush`). `#[repr(C)]`, 48 bytes,
/// mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct AbyssTerrainBrush {
    /// Where it goes from, in the world.
    pub from: [f32; 3],
    /// Where it goes to, in the world.
    pub to: [f32; 3],
    /// How far it reaches from its middle, in the world's units.
    pub radius: f32,
    /// How hard it works, 0 to 1.
    pub strength: f32,
    /// How much of its radius it fades over toward its edge, 0 to 1.
    pub falloff: f32,
    /// Set Height's height, in the terrain's own units above its lowest ground.
    pub height: f32,
    /// The layer Paint paints, the first 0.
    pub layer: u32,
    /// How many seconds the step takes.
    pub seconds: f32,
}

/// Writes where a ray from `ox`, `oy`, `oz` going `dx`, `dy`, `dz` in the world first meets the
/// ground of the Terrain on `entity` to `out_point`, in the world, and 1 to `out_hit`; 0 to
/// `out_hit` where it misses.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_point` must be valid for writing three `f32`s and `out_hit` a
/// `u32`.
#[unsafe(no_mangle)]
#[editor_only]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_terrains_ray_hit(
    world: *mut AbyssWorldHandle,
    entity: u64,
    ox: f32,
    oy: f32,
    oz: f32,
    dx: f32,
    dy: f32,
    dz: f32,
    out_point: *mut [f32; 3],
    out_hit: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let hit = handle.world.terrain_ray_hit(entity, [ox, oy, oz], [dx, dy, dz])?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_point, hit.unwrap_or_default(), "out_point")?;
            write_out(out_hit, u32::from(hit.is_some()), "out_hit")
        }
    })
}

/// Begins a stroke of the brush `tool` on the Terrain on `entity` - 0 Raise, 1 Lower, 2 Smooth,
/// 3 Flatten, 4 Set Height, 5 Paint - keeping what it changes as it was. The terrain names a file
/// of its own: the editor gives it one first.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_stroke_begin(
    world: *mut AbyssWorldHandle,
    entity: u64,
    tool: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.terrain_stroke_begin(entity, tool)
    })
}

/// Moves the stroke under way on the Terrain on `entity` as `brush` says.
///
/// # Safety
///
/// See [`abyss_world_create`]; `brush` must be valid for reading an [`AbyssTerrainBrush`].
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_stroke(
    world: *mut AbyssWorldHandle,
    entity: u64,
    brush: *const AbyssTerrainBrush,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if brush.is_null() {
            return Err(AbyssError::NullArgument("brush"));
        }
        // SAFETY: the caller guarantees `brush` is valid for reading one.
        let given = unsafe { *brush };
        let made = abyss_core::terrain::brush::Brush {
            radius: given.radius,
            strength: given.strength,
            falloff: given.falloff,
            height: given.height,
            layer: given.layer,
        };
        handle.world.terrain_stroke(entity, made, given.from, given.to, given.seconds)
    })
}

/// Ends the stroke under way on the Terrain on `entity`, writing where what it changed is to
/// `out_bytes` and how many bytes to `out_length`, kept as [`abyss_terrains_resampled`] keeps
/// them: the rectangle it changed as it was, then as it is, each a little-endian `u64` length and
/// its bytes, then the whole file as it is; none where it changed nothing.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing a pointer and `out_length` a
/// `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_stroke_end(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let made = match handle.world.terrain_stroke_end(entity)? {
            None => Vec::new(),
            Some(ended) => {
                let mut made = Vec::with_capacity(
                    16 + ended.before.len() + ended.after.len() + ended.written.len(),
                );
                for part in [&ended.before, &ended.after] {
                    made.extend_from_slice(&(part.len() as u64).to_le_bytes());
                    made.extend_from_slice(part);
                }
                made.extend_from_slice(&ended.written);
                made
            }
        };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
    })
}

/// Ends the stroke under way on the Terrain on `entity`, putting what it changed back as it was.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_stroke_cancel(
    world: *mut AbyssWorldHandle,
    entity: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.terrain_stroke_cancel(entity)
    })
}

/// Puts the `length` bytes at `bytes`, a rectangle a stroke changed as [`abyss_terrains_stroke_end`]
/// writes one, into the terrain the file whose identity is `file_low` and `file_high` holds:
/// an undo's or a redo's. Writes where the whole file as it then is, to write, is to `out_bytes`
/// and how many bytes to `out_length`, kept as [`abyss_terrains_resampled`] keeps them.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `length` bytes, `out_bytes` valid
/// for writing a pointer and `out_length` a `u64`.
#[unsafe(no_mangle)]
#[editor_only]
pub unsafe extern "C" fn abyss_terrains_with_region(
    world: *mut AbyssWorldHandle,
    file_low: u64,
    file_high: u64,
    bytes: *const u8,
    length: u64,
    out_bytes: *mut *const u8,
    out_length: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `bytes`.
        let given = unsafe { bytes_arg(bytes, length, "bytes") }?;
        let made = handle.world.terrain_with_region([file_low, file_high], given)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { keep_terrain_bytes(handle, made, out_bytes, out_length) }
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
