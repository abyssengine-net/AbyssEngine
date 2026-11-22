//! A process's session on disk: its log file, the sessions before it that never ended, and its end.
//! See `abyss_core::session`.

use super::*;

/// Begins the process's session in `folder`, its files named `name` and its first line saying
/// `version`, keeping the newest `keep` logs of the name; what [`abyss_session_ended`] then says.
///
/// # Safety
///
/// `folder`, `name` and `version` must be null-terminated UTF-8 strings.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_session_begin(
    folder: *const c_char,
    name: *const c_char,
    version: *const c_char,
    keep: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let (folder, name, version) = unsafe {
            (text_arg(folder, "folder")?, text_arg(name, "name")?, text_arg(version, "version")?)
        };
        abyss_core::session::begin(
            std::path::Path::new(folder),
            name,
            version,
            usize::try_from(keep).unwrap_or(usize::MAX),
        )
        .map(|_| ())
        .map_err(|error| {
            AbyssError::InvalidSession(format!("no session could be begun in {folder}: {error}"))
        })
    })
}

/// The sessions the process's began found had never ended, a line each, oldest first: whether it
/// froze (`1` or `0`), when it began in milliseconds since the Unix epoch, the version, and its log,
/// split by tabs. Written to `out` where `capacity` holds it, and how long it is to `out_written`
/// either way, so a caller asks with none to learn how much room to give.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_session_ended(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let text: String = abyss_core::session::ended()
            .iter()
            .map(|ended| {
                format!(
                    "{}\t{}\t{}\t{}\n",
                    u8::from(ended.froze),
                    ended.started_ms,
                    ended.version,
                    ended.log.to_string_lossy()
                )
            })
            .collect();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(text.as_bytes(), out.cast::<u8>(), capacity, out_written) }
    })
}

/// The process's session's log, as [`abyss_session_ended`] writes text; empty while none is begun.
///
/// # Safety
///
/// As [`abyss_session_ended`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_session_log(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let path = abyss_core::session::log_path()
            .map(|path| path.to_string_lossy().into_owned())
            .unwrap_or_default();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(path.as_bytes(), out.cast::<u8>(), capacity, out_written) }
    })
}

/// Writes what the session's log holds unwritten to its file now: before what may end the process.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_session_flush() -> i32 {
    guard(|| {
        abyss_core::session::flush();
        Ok(())
    })
}

/// Ends the process's session well, so no later session takes it for one that crashed.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_session_end() -> i32 {
    guard(|| {
        abyss_core::session::end();
        Ok(())
    })
}
