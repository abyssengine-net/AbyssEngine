//! The editor's Profiler: the engine's side of each frame's time, recorded while it is asked for.
//! See `abyss_core::profile`.

use super::*;

/// Starts recording the engine's side of each frame's time, what was kept before forgotten, where
/// `recording` is not zero, or stops it. See `abyss_core::profile`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_record(world: *mut AbyssWorldHandle, recording: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        abyss_core::profile::set_recording(handle.world.bevy_world(), recording != 0);
        Ok(())
    })
}

/// Writes the number of the frame being timed to `out_frame` and 1 to `out_found`, or 0 there
/// while none is: what the host calls during a frame to know which of the frames
/// [`abyss_profile_frames`] gives its own times are of.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_frame` must be valid for writing a `u64`, and `out_found` a
/// `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_frame(
    world: *mut AbyssWorldHandle,
    out_frame: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let frame = abyss_core::profile::current_frame(handle.world.bevy_world());

        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_frame, frame.unwrap_or(0), "out_frame")?;
            write_out(out_found, u32::from(frame.is_some()), "out_found")
        }
    })
}

/// Writes up to `capacity` of the frames timed and not read yet, oldest first, to `out_frames`,
/// and how many it wrote to `out_written`; those it wrote are read, the rest kept for the next
/// call.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_frames` must be valid for writing `capacity`
/// `abyss_core::profile::ProfiledFrame`s, and `out_written` a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_frames(
    world: *mut AbyssWorldHandle,
    out_frames: *mut abyss_core::profile::ProfiledFrame,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if out_frames.is_null() && capacity > 0 {
            return Err(AbyssError::NullArgument("out_frames"));
        }

        let frames = abyss_core::profile::take_frames(handle.world.bevy_world(), capacity as usize);
        for (i, frame) in frames.iter().enumerate() {
            // SAFETY: `i < frames.len() <= capacity`, and the caller guarantees `out_frames` is
            // valid for that many.
            unsafe { out_frames.add(i).write(*frame) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_written`.
        unsafe { write_out(out_written, frames.len() as u32, "out_written") }
    })
}

/// Writes up to `capacity` of the render thread's drawings timed and not read yet, oldest first, to
/// `out_renders`, and how many it wrote to `out_written`; those it wrote are read.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_renders` must be valid for writing `capacity`
/// `abyss_core::profile::ProfiledRender`s, and `out_written` a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_renders(
    world: *mut AbyssWorldHandle,
    out_renders: *mut abyss_core::profile::ProfiledRender,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if out_renders.is_null() && capacity > 0 {
            return Err(AbyssError::NullArgument("out_renders"));
        }

        let renders =
            abyss_core::profile::take_renders(handle.world.bevy_world(), capacity as usize);
        for (i, render) in renders.iter().enumerate() {
            // SAFETY: as for `abyss_profile_frames`.
            unsafe { out_renders.add(i).write(*render) };
        }

        // SAFETY: forwarded to the caller's obligation on `out_written`.
        unsafe { write_out(out_written, renders.len() as u32, "out_written") }
    })
}

/// Writes what part `index` of a profile is called, null-terminated UTF-8, to `out_text`, where it
/// fits in `capacity` bytes, and the bytes it needs, its terminator counted, to `out_written`: of a
/// frame's main schedules where `kind` is 0, as a frame's `stages_ns` has them; of the render
/// thread's parts where it is 1. An index past them, or another kind, is an empty name.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_text` must be null or valid for writing `capacity` bytes, and
/// `out_written` a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_part_name(
    world: *mut AbyssWorldHandle,
    kind: u32,
    index: u32,
    out_text: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let name = match kind {
            0 => abyss_core::profile::stage_names(handle.world.bevy_world())
                .get(index as usize)
                .cloned()
                .unwrap_or_default(),
            1 => abyss_core::profile::RENDER_PARTS
                .get(index as usize)
                .map(|name| (*name).to_string())
                .unwrap_or_default(),
            _ => String::new(),
        };

        // SAFETY: forwarded to the caller's obligations on the text and its length.
        unsafe { write_text(&name, out_text, capacity, out_written) }
    })
}
