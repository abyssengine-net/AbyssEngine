//! The Profiler: the engine's side of each frame's time, recorded while it is asked for, and told as
//! a stream of records the host takes. See `abyss_core::profile`. The editor has it, and a game's
//! executable whose build profile asks for the Profiler: the module `profiler`.

use super::*;

/// Starts recording the engine's side of each frame's time, what was kept before let go and a new
/// session started, where `recording` is not zero, or stops it. See `abyss_core::profile`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("profiler")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_record(world: *mut AbyssWorldHandle, recording: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        abyss_core::profile::set_recording(handle.world.bevy_world(), recording != 0);
        Ok(())
    })
}

/// Has the GPU's time recorded with the rest, by camera and by pass, where `wanted` is not zero, or
/// not. While it is, each camera's schedule runs on one thread. See `abyss_core::profile::gpu`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("profiler")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_gpu(world: *mut AbyssWorldHandle, wanted: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        abyss_core::profile::set_gpu(handle.world.bevy_world(), wanted != 0);
        Ok(())
    })
}

/// Writes the number of the frame being timed to `out_frame`, the session it is in to
/// `out_session`, and 1 to `out_found`, or 0 there while none is: what the host calls during a frame
/// to say which frame of which session its own records, given to [`abyss_profile_push`], are of.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_frame` must be valid for writing a `u64`, and `out_session` and
/// `out_found` a `u32` each.
#[module("profiler")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_frame(
    world: *mut AbyssWorldHandle,
    out_frame: *mut u64,
    out_session: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let frame = abyss_core::profile::current_frame(handle.world.bevy_world());
        let (number, session) = frame.unwrap_or_default();

        // SAFETY: forwarded to the caller's obligations on the outs.
        unsafe {
            write_out(out_frame, number, "out_frame")?;
            write_out(out_session, session, "out_session")?;
            write_out(out_found, u32::from(frame.is_some()), "out_found")
        }
    })
}

/// Takes the profile's records told and not taken yet, oldest first, as many whole ones as fit in
/// the `capacity` bytes at `buffer` (see `abyss_core::profile::kind`): how many bytes it wrote to
/// `out_written`, and how long the next record left is to `out_next`, 0 where none is left. A next
/// record longer than `capacity` is taken by a call with room for it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `buffer` must be null with `capacity` 0, or valid for writing
/// `capacity` bytes, and `out_written` and `out_next` must be valid for writing a `u32` each.
#[module("profiler")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_take(
    world: *mut AbyssWorldHandle,
    buffer: *mut u8,
    capacity: u32,
    out_written: *mut u32,
    out_next: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let into: &mut [u8] = if capacity == 0 {
            &mut []
        } else if buffer.is_null() {
            return Err(AbyssError::NullArgument("buffer"));
        } else {
            // SAFETY: checked non-null, and the caller guarantees it is writable for `capacity`.
            unsafe { slice::from_raw_parts_mut(buffer, capacity as usize) }
        };

        let taken = abyss_core::profile::take(handle.world.bevy_world(), into);

        // SAFETY: forwarded to the caller's obligations on the outs. Both fit a `u32`: what was
        // written is at most `capacity`, and a record is a few kilobytes at the most.
        unsafe {
            write_out(out_written, taken.written as u32, "out_written")?;
            write_out(out_next, taken.next as u32, "out_next")
        }
    })
}

/// Passes on the host's own records of its side of the frames, the `length` bytes at `records`,
/// written for session `session`, into the profile's records: refused, and none passed on, where
/// they are not whole records of the host's kinds (`AbyssError::InvalidProfile`); none passed on
/// where the session is not the one recording.
///
/// # Safety
///
/// See [`abyss_world_create`]; `records` must be null with `length` 0, or valid for reading
/// `length` bytes.
#[module("profiler")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_profile_push(
    world: *mut AbyssWorldHandle,
    session: u32,
    records: *const u8,
    length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligation on `records`.
        let records = unsafe { slice_from(records, length, "records") }?;
        abyss_core::profile::push_host(handle.world.bevy_world(), session, records)
    })
}
