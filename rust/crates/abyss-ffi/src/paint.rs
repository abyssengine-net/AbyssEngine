//! Painting the editor's interface into its windows.

use super::*;

// ---------------------------------------------------------------------------------------------
// Painting
// ---------------------------------------------------------------------------------------------

/// Installs the camera painted triangles are drawn by, and the white texture.
///
/// Safe to call more than once. See `abyss_core::paint` for what this is and, more usefully, for
/// what it deliberately is not: the engine has no idea which library produced the triangles.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_camera` must be null or valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_paint_enable(
    world: *mut AbyssWorldHandle,
    out_camera: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let camera = handle.world.enable_painting()?;

        if out_camera.is_null() {
            return Ok(());
        }

        // SAFETY: forwarded to the caller's obligation on `out_camera`.
        unsafe { write_out(out_camera, camera.to_bits(), "out_camera") }
    })
}

/// Puts an RGBA image where batches naming `id` will find it.
///
/// Replacing an id that already exists keeps the same underlying image, so nothing already drawn
/// with it has to be rebuilt — which is what a font atlas being remade at a different size needs.
///
/// # Safety
///
/// See [`abyss_world_create`]. `pixels` must be valid for reading `pixels_len` bytes, which must
/// be exactly `width * height * 4`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_paint_texture(
    world: *mut AbyssWorldHandle,
    id: u32,
    width: u32,
    height: u32,
    pixels: *const u8,
    pixels_len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if pixels.is_null() {
            return Err(AbyssError::NullArgument("pixels"));
        }

        // SAFETY: forwarded to the caller's obligation on `pixels`.
        let pixels = unsafe { slice::from_raw_parts(pixels, pixels_len as usize) };

        handle.world.set_paint_texture(id, width, height, pixels)
    })
}

/// [`abyss_paint_texture`], its pixels drawn as squares however large it is drawn where `nearest`
/// is one, rather than smoothed. See `abyss_core::paint::set_texture_sampled`.
///
/// # Safety
///
/// As [`abyss_paint_texture`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_paint_texture_sampled(
    world: *mut AbyssWorldHandle,
    id: u32,
    width: u32,
    height: u32,
    pixels: *const u8,
    pixels_len: u32,
    nearest: u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if pixels.is_null() {
            return Err(AbyssError::NullArgument("pixels"));
        }

        // SAFETY: forwarded to the caller's obligation on `pixels`.
        let pixels = unsafe { slice::from_raw_parts(pixels, pixels_len as usize) };

        handle.world.set_paint_texture_sampled(id, width, height, pixels, nearest != 0)
    })
}

/// Draws one frame of triangles.
///
/// **One crossing for a whole frame of interface**, which is the same bargain every other bulk
/// path here makes: an editor's frame is three spans regardless of how many controls are in it.
///
/// `out_triangles` receives how many triangles reached a mesh, which is deliberately not how many
/// were submitted — a clip rectangle removes some and cuts others into more. It is the interface's
/// answer to the question [`abyss_render_visible_count`] answers for the scene.
///
/// # Safety
///
/// See [`abyss_world_create`]. `vertices` must be valid for reading `vertex_count`
/// [`abyss_core::paint::PaintVertex`]s, `indices` for reading `index_count` `u32`s, `batches` for
/// reading `batch_count` [`abyss_core::paint::PaintBatch`]es, and `out_triangles` null or valid
/// for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_paint_submit(
    world: *mut AbyssWorldHandle,
    vertices: *const abyss_core::paint::PaintVertex,
    vertex_count: u32,
    indices: *const u32,
    index_count: u32,
    batches: *const abyss_core::paint::PaintBatch,
    batch_count: u32,
    out_triangles: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if vertices.is_null() && vertex_count > 0 {
            return Err(AbyssError::NullArgument("vertices"));
        }
        if indices.is_null() && index_count > 0 {
            return Err(AbyssError::NullArgument("indices"));
        }
        if batches.is_null() && batch_count > 0 {
            return Err(AbyssError::NullArgument("batches"));
        }

        // `from_raw_parts` rejects a null pointer even for an empty slice, and a frame with
        // nothing in it is an ordinary thing for an interface to draw — a window that is closed,
        // an editor before its first panel.
        let vertices: &[abyss_core::paint::PaintVertex] = if vertex_count == 0 {
            &[]
        } else {
            // SAFETY: forwarded to the caller's obligation on `vertices`.
            unsafe { slice::from_raw_parts(vertices, vertex_count as usize) }
        };

        let indices: &[u32] = if index_count == 0 {
            &[]
        } else {
            // SAFETY: forwarded to the caller's obligation on `indices`.
            unsafe { slice::from_raw_parts(indices, index_count as usize) }
        };

        let batches: &[abyss_core::paint::PaintBatch] = if batch_count == 0 {
            &[]
        } else {
            // SAFETY: forwarded to the caller's obligation on `batches`.
            unsafe { slice::from_raw_parts(batches, batch_count as usize) }
        };

        let drawn = handle.world.paint(vertices, indices, batches)?;

        if out_triangles.is_null() {
            return Ok(());
        }

        // SAFETY: forwarded to the caller's obligation on `out_triangles`.
        unsafe { write_out(out_triangles, drawn, "out_triangles") }
    })
}

/// How many draw calls the last painted frame needed.
///
/// One, for an interface using a single texture, which is what one that has not asked for images
/// looks like. It moves when a second texture is used and is the cheapest way to notice that
/// something has started costing draw calls it does not need to.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_paint_draw_calls(
    world: *mut AbyssWorldHandle,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.paint_draw_calls();

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }
    })
}
