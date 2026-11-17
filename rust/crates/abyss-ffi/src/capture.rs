//! Screenshots and videos of the game.

use super::*;

/// Asks for a screenshot of the game as the Game view draws it, `width` by `height` pixels — the
/// view's own size and scale where either is zero — drawn `supersample` times as wide and as high
/// and scaled down; saved as a PNG at `path`, its folder made, where `path` is not null, and put on
/// the clipboard where `copy` is not zero. Writes the number [`abyss_screenshot_finished`] says it
/// by to `out_id`. Fails with the code for `AbyssError::InvalidScreenshot`, saying why, where it
/// cannot be taken. See `abyss_core::capture`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be null or a valid null-terminated UTF-8 string, and
/// `out_id` valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_screenshot_take(
    world: *mut AbyssWorldHandle,
    width: u32,
    height: u32,
    supersample: u32,
    path: *const c_char,
    copy: u32,
    out_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on each argument.
        let handle = unsafe { world_mut(world) }?;
        let path = unsafe { optional_text(path) }?;
        let keeping = abyss_core::capture::Keeping {
            path: (!path.is_empty()).then(|| std::path::PathBuf::from(path)),
            copy: copy != 0,
        };
        let id = handle.world.take_screenshot(width, height, supersample, keeping)?;
        // SAFETY: forwarded to the caller's obligation on `out_id`.
        unsafe { write_out(out_id, id, "out_id") }
    })
}

/// Takes the oldest screenshot taken since this was last asked: its number into `out_id`, 1 into
/// `out_kept` where it was saved and copied as asked and 0 where not — the log says why — and 1
/// into `out_taken`; or 0 into `out_taken` where none has been.
///
/// # Safety
///
/// See [`abyss_world_create`]; each `out_` pointer must be valid for writing its value.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_screenshot_finished(
    world: *mut AbyssWorldHandle,
    out_id: *mut u32,
    out_kept: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on `world`.
        let handle = unsafe { world_mut(world) }?;
        let Some(finished) = handle.world.finished_screenshot()? else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_id, finished.id, "out_id")?;
            write_out(out_kept, i32::from(finished.kept), "out_kept")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Starts recording a video of the game as the Game view draws it, into the MP4 at `path`, its
/// folder made: `fps` pictures a second, of `quality` — 0 Low, 1 Medium, 2 High — its clock stepped
/// a picture at a time where `steady` is not zero and read as it plays where it is, and the game's
/// sound kept beside where `sound` is not zero. Writes the number [`abyss_record_finished`] says it
/// by to `out_id`. Fails with the code for `AbyssError::InvalidRecording`, saying why, where it
/// cannot be recorded. See `abyss_core::record`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a valid null-terminated UTF-8 string, and `out_id`
/// valid for writing a `u32`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_record_start(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    fps: u32,
    quality: u32,
    steady: u32,
    sound: u32,
    out_id: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on each argument.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let quality = match quality {
            0 => abyss_core::record::Quality::Low,
            1 => abyss_core::record::Quality::Medium,
            2 => abyss_core::record::Quality::High,
            other => {
                return Err(AbyssError::InvalidRecording(format!(
                    "a video's quality is Low (0), Medium (1) or High (2), not {other}"
                )));
            }
        };
        let request = abyss_core::record::Request {
            path: std::path::PathBuf::from(path),
            fps,
            quality,
            steady: steady != 0,
            sound: sound != 0,
        };
        let id = handle.world.start_recording(request)?;
        // SAFETY: forwarded to the caller's obligation on `out_id`.
        unsafe { write_out(out_id, id, "out_id") }
    })
}

/// Stops the video being recorded; its file is finished once its last pictures are in, which
/// [`abyss_record_finished`] says. Nothing where none is.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_record_stop(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.stop_recording()
    })
}

/// Writes whether a video is being recorded into `out_state` — 0 none, 1 recording, 2 stopped and
/// being finished — and how many seconds of it have been kept into `out_seconds`.
///
/// # Safety
///
/// See [`abyss_world_create`]; each `out_` pointer must be valid for writing its value.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_record_state(
    world: *mut AbyssWorldHandle,
    out_state: *mut u32,
    out_seconds: *mut f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on `world`.
        let handle = unsafe { world_mut(world) }?;
        let (state, seconds) = handle.world.recording()?;
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_state, state as u32, "out_state")?;
            write_out(out_seconds, seconds, "out_seconds")
        }
    })
}

/// Takes the oldest video written since this was last asked: its number into `out_id`, how many
/// pictures it holds into `out_pictures`, 1 into `out_written` where its file was written and 0
/// where not — the log says why — and 1 into `out_taken`; or 0 into `out_taken` where none has
/// been.
///
/// # Safety
///
/// See [`abyss_world_create`]; each `out_` pointer must be valid for writing its value.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_record_finished(
    world: *mut AbyssWorldHandle,
    out_id: *mut u32,
    out_pictures: *mut u64,
    out_written: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on `world`.
        let handle = unsafe { world_mut(world) }?;
        let Some(finished) = handle.world.finished_recording()? else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_id, finished.id, "out_id")?;
            write_out(out_pictures, finished.pictures, "out_pictures")?;
            write_out(out_written, i32::from(finished.failed.is_none()), "out_written")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}
