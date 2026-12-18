//! Windows opened beside the primary: made, placed, sized, shown, focused and closed; and the
//! monitors.

use super::*;

// ---------------------------------------------------------------------------------------------
// Windows besides the primary
// ---------------------------------------------------------------------------------------------

/// Opens a window beside the primary one, hidden, and writes its id to `out_id`.
///
/// Position and size are the desktop's physical pixels; `flags` are
/// `abyss_core::window::window_flags`; `background` is what the window is cleared to, packed as a
/// painted vertex's color is. **The platform's window appears a frame later** - `bevy_winit`
/// creates it when it next runs - and until then `abyss_window_state` reports what was asked for.
///
/// # Safety
///
/// See [`abyss_world_create`]; `title` must be null or a live, null-terminated UTF-8 string, and
/// `out_id` valid for writing a `u64`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "a window is a place, a size, flags and a color")]
pub unsafe extern "C" fn abyss_window_spawn(
    world: *mut AbyssWorldHandle,
    x: i32,
    y: i32,
    width: u32,
    height: u32,
    flags: u32,
    background: u32,
    title: *const c_char,
    out_id: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `title`.
        let title = unsafe { optional_text(title) }?;

        let id = handle.world.spawn_window((x, y), (width, height), flags, background, title)?;

        // SAFETY: forwarded to the caller's obligation on `out_id`.
        unsafe { write_out(out_id, id, "out_id") }
    })
}

/// Closes a window opened with [`abyss_window_spawn`], and everything drawing into it.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_despawn(world: *mut AbyssWorldHandle, id: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.despawn_window(id)
    })
}

/// Moves a secondary window's top left corner, in the desktop's physical pixels.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_place(
    world: *mut AbyssWorldHandle,
    id: u64,
    x: i32,
    y: i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.place_window(id, x, y)
    })
}

/// Sizes a secondary window's client area, in physical pixels.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_resize(
    world: *mut AbyssWorldHandle,
    id: u64,
    width: u32,
    height: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.resize_window(id, width, height)
    })
}

/// Shows a secondary window, which opens hidden.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_show(world: *mut AbyssWorldHandle, id: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.show_window(id)
    })
}

/// Gives a secondary window the keyboard.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_focus(world: *mut AbyssWorldHandle, id: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.focus_window(id)
    })
}

/// Changes what a window is called: zero for the primary, or a secondary window's id.
///
/// # Safety
///
/// See [`abyss_world_create`]; `title` must be null or a live, null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_retitle(
    world: *mut AbyssWorldHandle,
    id: u64,
    title: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `title`.
        let title = unsafe { optional_text(title) }?;

        handle.world.retitle_window(id, title)
    })
}

/// Says whether the platform's request to close the primary window is the caller's to answer:
/// one holds it, zero lets it close when asked.
///
/// Held, the request is reported once by `abyss_window_state` for window zero, and the window
/// stays until the caller closes the application; see `abyss_core::window::HoldClose`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_hold_close(world: *mut AbyssWorldHandle, held: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.hold_window_close(held != 0)
    })
}

/// Writes what a window is doing: zero for the primary, or a secondary window's id.
///
/// A request to close is reported once; see `abyss_core::window::state`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing an
/// `abyss_core::window::WindowState`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_state(
    world: *mut AbyssWorldHandle,
    id: u64,
    out_state: *mut abyss_core::window::WindowState,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.window_state(id)?;

        // SAFETY: forwarded to the caller's obligation on `out_state`.
        unsafe { write_out(out_state, state, "out_state") }
    })
}

/// Writes whether the game is in the background, nonzero: on a phone, another app in front of it
/// or its screen off. Zero for a world with no window. See `abyss_core::background`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_background` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_in_background(
    world: *mut AbyssWorldHandle,
    out_background: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let background = handle.world.in_background()?;

        // SAFETY: forwarded to the caller's obligation on `out_background`.
        unsafe { write_out(out_background, u32::from(background), "out_background") }
    })
}

/// Sets the pointer's shape over a window: zero for the primary, or a secondary window's id.
///
/// `shape` is one of `abyss_core::window::cursor_shape`'s.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_set_cursor(
    world: *mut AbyssWorldHandle,
    id: u64,
    shape: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_window_cursor(id, shape)
    })
}

/// Turns the platform's input method on in a window - zero for the primary, or a secondary window's
/// id - for a text field the caller draws itself, its caret at `x`, `y` in the window's logical
/// pixels; or off in every window where `on` is zero.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_set_input_method(
    world: *mut AbyssWorldHandle,
    id: u64,
    on: u32,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_input_method((on != 0).then_some(id), x, y)
    })
}

/// Writes what an input method is composing in a window - zero for the primary, or a secondary
/// window's id - as the last read of the windows' text left it: its UTF-8 to `out` where it fits in
/// `capacity`, how many bytes it is to `out_written`, none for nothing composed, and the byte
/// offsets its caret or selection is between to the two carets, both -1 where it shows none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` and the two carets valid for writing a `u32` and an `i32` each.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_composition(
    world: *mut AbyssWorldHandle,
    id: u64,
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
    out_caret_start: *mut i32,
    out_caret_end: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let composed = handle.world.window_composition(id)?;
        let text = composed.map_or("", |composed| composed.text.as_str());
        let (start, end) =
            composed.and_then(|composed| composed.caret).map_or((-1, -1), |(start, end)| {
                (i32::try_from(start).unwrap_or(i32::MAX), i32::try_from(end).unwrap_or(i32::MAX))
            });

        // SAFETY: forwarded to the caller's obligations on the three outs and the buffer.
        unsafe {
            write_out(out_caret_start, start, "out_caret_start")?;
            write_out(out_caret_end, end, "out_caret_end")?;
            write_bytes(text.as_bytes(), out, capacity, out_written)
        }
    })
}

/// Writes the pointer's shape over a window: zero for the primary, or a secondary window's id.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_shape` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_cursor(
    world: *mut AbyssWorldHandle,
    id: u64,
    out_shape: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shape = handle.world.window_cursor(id)?;

        // SAFETY: forwarded to the caller's obligation on `out_shape`.
        unsafe { write_out(out_shape, shape, "out_shape") }
    })
}

/// Hides the pointer over a window and holds it there, when `captured` is non-zero, or lets go of
/// it where it was taken: zero for the primary, or a secondary window's id.
///
/// See `abyss_core::window::capture_cursor`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_capture_cursor(
    world: *mut AbyssWorldHandle,
    id: u64,
    captured: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.capture_window_cursor(id, captured != 0)
    })
}

/// Shows the pointer over a window, when `shown` is non-zero, or hides it: zero for the primary, or
/// a secondary window's id. A pointer held by [`abyss_window_capture_cursor`] stays hidden until it
/// is let go. See `abyss_core::window::show_cursor`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_show_cursor(
    world: *mut AbyssWorldHandle,
    id: u64,
    shown: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.show_window_cursor(id, shown != 0)
    })
}

/// Writes one if the pointer over a window is held, and zero if not: zero for the primary, or a
/// secondary window's id.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_captured` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_cursor_captured(
    world: *mut AbyssWorldHandle,
    id: u64,
    out_captured: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let captured = u32::from(handle.world.window_cursor_captured(id)?);

        // SAFETY: forwarded to the caller's obligation on `out_captured`.
        unsafe { write_out(out_captured, captured, "out_captured") }
    })
}

/// Reports the operating system's handle for a secondary window, once it exists.
///
/// `out_kind` receives zero until then; see [`abyss_window_handle`] for the primary's.
///
/// # Safety
///
/// See [`abyss_window_handle`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_window_secondary_handle(
    world: *mut AbyssWorldHandle,
    id: u64,
    out_kind: *mut u32,
    out_handle: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let found = handle.world.secondary_window_handle(id)?;

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_kind, found.map_or(0, |(kind, _)| kind), "out_kind")?;
            write_out(out_handle, found.map_or(0, |(_, value)| value), "out_handle")
        }
    })
}

/// Fills `out_monitors` with the monitors the platform reported, the primary first.
///
/// `out_total` receives how many there are, so a caller can size its buffer by asking with a null
/// one. Zero on a headless world.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_monitors` must be null or valid for writing `capacity`
/// `abyss_core::window::MonitorRow`s, and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_monitors(
    world: *mut AbyssWorldHandle,
    out_monitors: *mut abyss_core::window::MonitorRow,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let monitors = handle.world.monitors();

        // SAFETY: forwarded to the caller's obligations on the buffer and the out counts.
        unsafe { write_rows(&monitors, out_monitors, capacity, out_written, out_total) }
    })
}

/// Draws one frame of triangles into a secondary window, laid out across `width` by `height`.
///
/// The same frame [`abyss_paint_submit`] takes, plus the window and the size its positions are
/// measured against - the caller's, not the window's; see `abyss_core::paint::submit_to`.
///
/// # Safety
///
/// As [`abyss_paint_submit`].
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "a frame is three spans, a target and a size")]
pub unsafe extern "C" fn abyss_paint_window(
    world: *mut AbyssWorldHandle,
    id: u64,
    vertices: *const abyss_core::paint::PaintVertex,
    vertex_count: u32,
    indices: *const u32,
    index_count: u32,
    batches: *const abyss_core::paint::PaintBatch,
    batch_count: u32,
    width: f32,
    height: f32,
    out_triangles: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // SAFETY: forwarded to the caller's obligations on the three spans.
        let (vertices, indices, batches) = unsafe {
            (
                slice_from(vertices, vertex_count, "vertices")?,
                slice_from(indices, index_count, "indices")?,
                slice_from(batches, batch_count, "batches")?,
            )
        };

        let drawn = handle.world.paint_window(id, vertices, indices, batches, (width, height))?;

        if out_triangles.is_null() {
            return Ok(());
        }

        // SAFETY: forwarded to the caller's obligation on `out_triangles`.
        unsafe { write_out(out_triangles, drawn, "out_triangles") }
    })
}
