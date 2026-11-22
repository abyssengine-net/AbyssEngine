//! A process's session on disk: its log in a file, a marker that says it is still running, and a
//! watchdog that says when its engine thread froze.
//!
//! # What it is for
//!
//! What the engine says is kept in a ring in memory (`crate::log`), which the editor's Logs panel
//! reads; when the process ends, so does the ring. A crash, a freeze the person ends by killing the
//! process, and a game's player's "it closed" all need what was said before, on disk. So an editor
//! or a game that begins a session here has every entry the log keeps written to a file of its own
//! as well, and is told, as it begins, of the sessions before it that never said they ended.
//!
//! # One file a session, the newest few kept
//!
//! A session's log is `<name>-<when it began>.log` in the folder it is given, in UTC to the second,
//! so two editors open at once write two files and rotate neither's away. As one begins, all but the
//! newest few of the name's logs are deleted. A line is the entry's time, its severity, who said it
//! and what, written as it is said: flushed at once for a warning or an error, and within a second
//! for anything else, so a crash loses at most a second of the quiet lines before it and none of
//! the ones that say what went wrong. A file stops at [`FILE_LIMIT`], saying so: a loop logging every
//! frame fills that in minutes, and nothing after it would be read.
//!
//! # The marker, held while the process runs
//!
//! Beside the log, `<name>-<when>.session` says the version and the log, and is held under a lock
//! for as long as the process runs: an operating system lets go of a dead process's locks however
//! it died. So a session beginning later that can lock a marker knows its process is gone, and since
//! a session that ends well deletes its marker, gone without ending: crashed, killed, or frozen
//! first. One that cannot be locked belongs to a process still running, an editor open beside this
//! one, and is left alone.
//!
//! # The watchdog
//!
//! A frame runs from Bevy's `First` to its `Last`; between frames an editor or a game waits for its
//! window's events, which may be minutes while it is minimized. So a frozen engine thread is one
//! still in a frame [`FROZEN_AFTER`] after it began: an endless loop in a system, or a task blocked
//! on with `.Result` that waits for that very thread. A thread of its own looks every second, and
//! says so in the log, flushed, and in the marker, so the next session knows it froze rather than
//! crashed. Where the frame does end after all — a long import, a slow first shader — it says that
//! too, and the marker is as before.

use std::fs::{self, File, OpenOptions};
use std::io::{self, BufWriter, Read, Seek, SeekFrom, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicI64, Ordering};
use std::sync::{Mutex, MutexGuard, PoisonError, TryLockError};
use std::time::Duration;
#[cfg(not(target_arch = "wasm32"))]
use std::time::{SystemTime, UNIX_EPOCH};

use bevy_platform::time::Instant;
// The page's clock in a browser, where the standard library's panics: "time not implemented on
// this platform".
#[cfg(target_arch = "wasm32")]
use web_time::{SystemTime, UNIX_EPOCH};

use bevy_app::{App, First, Last};
use bevy_ecs::schedule::IntoScheduleConfigs;

use crate::log::Severity;

/// How much one session's log holds before it stops saying more.
pub const FILE_LIMIT: u64 = 10 * 1024 * 1024;

/// How long a frame runs before the engine thread is taken as frozen.
pub const FROZEN_AFTER: Duration = Duration::from_secs(10);

/// How many logs of a name a folder keeps, the session beginning among them, where it is not told.
pub const KEEP: usize = 5;

/// A session before this one that never said it ended: its process crashed, was killed, or froze
/// and then was.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Ended {
    /// Its log.
    pub log: PathBuf,
    /// The version of what wrote it.
    pub version: String,
    /// When it began, in milliseconds since the Unix epoch.
    pub started_ms: i64,
    /// Whether its engine thread was frozen when it ended.
    pub froze: bool,
}

/// The session this process is in, while it is.
struct Open {
    log: BufWriter<File>,
    path: PathBuf,
    written: u64,
    flushed: Instant,
    full: bool,
    marker: File,
    marker_path: PathBuf,
    version: String,
    started_ms: i64,
}

static OPEN: Mutex<Option<Open>> = Mutex::new(None);
static ACTIVE: AtomicBool = AtomicBool::new(false);
static ENDED: Mutex<Vec<Ended>> = Mutex::new(Vec::new());

/// When the frame in progress began, in milliseconds since the Unix epoch; zero between frames.
static FRAME_SINCE: AtomicI64 = AtomicI64::new(0);

/// The frame the watchdog said froze, by when it began; zero while none has.
static FROZE_SINCE: AtomicI64 = AtomicI64::new(0);

/// The session, whatever a panic elsewhere did to the lock: a write is one call, and a log that
/// stopped because something unrelated panicked would stop when it was needed.
fn open() -> MutexGuard<'static, Option<Open>> {
    OPEN.lock().unwrap_or_else(PoisonError::into_inner)
}

/// Begins this process's session in `folder`, its log and marker named `name`: `editor`, `player`.
/// Returns the sessions of that name before it that never said they ended, oldest first, which
/// [`ended`] says again. A session already begun in the process is ended first.
///
/// # Errors
///
/// What the file system says, where the folder, the log or the marker cannot be made.
pub fn begin(folder: &Path, name: &str, version: &str, keep: usize) -> io::Result<Vec<Ended>> {
    end();
    fs::create_dir_all(folder)?;
    let gone = gather(folder, name);

    let started_ms = now_ms();
    let when = file_stamp(started_ms);
    let mut stem = format!("{name}-{when}");
    for more in 2.. {
        if !folder.join(format!("{stem}.log")).exists()
            && !folder.join(format!("{stem}.session")).exists()
        {
            break;
        }
        stem = format!("{name}-{when}-{more}");
    }

    let marker_path = folder.join(format!("{stem}.session"));
    let mut marker =
        OpenOptions::new().read(true).write(true).create_new(true).open(&marker_path)?;
    marker.try_lock().map_err(io::Error::other)?;
    let path = folder.join(format!("{stem}.log"));
    write_marker(&mut marker, version, started_ms, &path, false)?;

    let mut log = BufWriter::new(File::create(&path)?);
    let header = format!(
        "{version} on {} {}, began {} UTC; each line's time is UTC\n",
        std::env::consts::OS,
        std::env::consts::ARCH,
        line_stamp(started_ms),
    );
    log.write_all(header.as_bytes())?;
    log.flush()?;

    prune(folder, name, keep.max(1), &gone, &path);

    let mut held = open();
    *held = Some(Open {
        log,
        path,
        written: header.len() as u64,
        flushed: Instant::now(),
        full: false,
        marker,
        marker_path,
        version: version.to_owned(),
        started_ms,
    });
    FROZE_SINCE.store(0, Ordering::Relaxed);
    ACTIVE.store(true, Ordering::Release);

    // What the process said before, as far as the log's ring still holds it: a game begins its
    // session only once it knows its player's folder, after its window and renderer said what they
    // are. Read after the session is on, and every entry goes to the ring before the session, so a
    // line said meanwhile is written twice at worst, never not at all; one written meanwhile waits
    // for these, held here.
    let mut after = 0;
    let mut earlier = Vec::new();
    while let Some(entry) = crate::log::read_after(after, |entry, _| entry.clone()) {
        after = entry.sequence;
        earlier.push(entry);
    }
    for entry in earlier {
        write_line(&mut held, entry.severity, &entry.target, &entry.message, entry.unix_ms);
    }
    if let Some(open) = held.as_mut() {
        let _ = open.log.flush();
        open.flushed = Instant::now();
    }
    drop(held);
    watch();

    ENDED.lock().unwrap_or_else(PoisonError::into_inner).clone_from(&gone);
    Ok(gone)
}

/// The sessions [`begin`] found had never said they ended, oldest first; none before it is asked.
pub fn ended() -> Vec<Ended> {
    ENDED.lock().unwrap_or_else(PoisonError::into_inner).clone()
}

/// Ends this process's session well: its log flushed and its marker deleted, so no later session
/// takes it for one that crashed. Nothing where none was begun.
pub fn end() {
    ACTIVE.store(false, Ordering::Release);
    if let Some(mut open) = open().take() {
        let _ = open.log.flush();
        let _ = open.marker.unlock();
        drop(open.marker);
        let _ = fs::remove_file(&open.marker_path);
    }
}

/// Writes what the session's log holds unwritten to its file now.
pub fn flush() {
    if let Some(open) = open().as_mut() {
        let _ = open.log.flush();
        open.flushed = Instant::now();
    }
}

/// The session's log file, while one is begun.
pub fn log_path() -> Option<PathBuf> {
    open().as_ref().map(|open| open.path.clone())
}

/// Writes an entry the log keeps to the session's file, as `crate::log` keeps it; see the module's
/// notes. Nothing while no session is begun.
pub(crate) fn append(severity: Severity, target: &str, message: &str, unix_ms: i64) {
    if !ACTIVE.load(Ordering::Acquire) {
        return;
    }

    write_line(&mut open(), severity, target, message, unix_ms);
}

/// A panic, where it was raised and the stack that raised it, written to the session's file and
/// flushed: what is said of it after may never be, where it ends the process.
///
/// The stack is written out before the session is taken: naming its frames reads the program's
/// symbols, seconds on Windows, and every thread that logs meanwhile would wait. The session is then
/// waited for a second at most: another thread holds it for the moment one line takes, and the
/// panic's own thread, panicking as it writes one, would never let it go.
pub(crate) fn panicked(message: Option<&str>, location: &str) {
    if !ACTIVE.load(Ordering::Acquire) {
        return;
    }

    let backtrace = std::backtrace::Backtrace::force_capture();
    let said = format!(
        "panicked at {location}: {}\n{backtrace}",
        message.unwrap_or("(a panic that says nothing)")
    );

    let until = Instant::now() + Duration::from_secs(1);
    let mut held = loop {
        match OPEN.try_lock() {
            Ok(held) => break held,
            Err(TryLockError::Poisoned(poisoned)) => break poisoned.into_inner(),
            Err(TryLockError::WouldBlock) if Instant::now() < until => {
                std::thread::sleep(Duration::from_millis(1));
            }
            Err(TryLockError::WouldBlock) => return,
        }
    };
    write_line(&mut held, Severity::Error, "panic", &said, now_ms());
    if let Some(open) = held.as_mut() {
        let _ = open.log.flush();
    }
}

fn write_line(
    held: &mut Option<Open>,
    severity: Severity,
    target: &str,
    message: &str,
    unix_ms: i64,
) {
    let Some(open) = held.as_mut() else {
        return;
    };
    if open.full {
        return;
    }

    let word = match severity {
        Severity::Trace => "TRACE",
        Severity::Debug => "DEBUG",
        Severity::Info => "INFO",
        Severity::Warning => "WARN",
        Severity::Error => "ERROR",
    };
    let line = format!("{} {word:<5} {target}: {message}\n", line_stamp(unix_ms));
    if open.written + line.len() as u64 > FILE_LIMIT {
        let _ = open.log.write_all(
            b"(the log stops here: it reached its 10 MB, and the session goes on without it)\n",
        );
        let _ = open.log.flush();
        open.full = true;
        return;
    }

    if open.log.write_all(line.as_bytes()).is_err() {
        open.full = true;
        return;
    }

    open.written += line.len() as u64;
    if matches!(severity, Severity::Warning | Severity::Error)
        || open.flushed.elapsed() >= Duration::from_secs(1)
    {
        let _ = open.log.flush();
        open.flushed = Instant::now();
    }
}

/// The frame marks the watchdog reads, in every world but a page's, which has no watchdog: cheap
/// enough not to be a choice. Each touches an atomic and no data of the world's, so goes in any
/// order with any other system, an exclusive one's included.
pub(crate) fn install(app: &mut App) {
    #[cfg(not(target_arch = "wasm32"))]
    {
        app.add_systems(First, frame_began.ambiguous_with_all());
        app.add_systems(Last, frame_ended.ambiguous_with_all());
    }
    #[cfg(target_arch = "wasm32")]
    let _ = app;
}

fn frame_began() {
    FRAME_SINCE.store(now_ms(), Ordering::Relaxed);
}

fn frame_ended() {
    FRAME_SINCE.store(0, Ordering::Relaxed);
}

/// Starts the watchdog, once a process; see the module's notes. Not on a page, which has no thread
/// to give it, and whose tab the browser says of itself is not answering; nor in this crate's
/// tests, which look at the times they choose while other tests' worlds run frames meanwhile.
fn watch() {
    #[cfg(not(any(target_arch = "wasm32", test)))]
    {
        static ONCE: std::sync::Once = std::sync::Once::new();
        ONCE.call_once(|| {
            let spawned = std::thread::Builder::new().name("abyss-watchdog".into()).spawn(|| {
                loop {
                    std::thread::sleep(Duration::from_secs(1));
                    if ACTIVE.load(Ordering::Acquire) {
                        look(now_ms(), FRAME_SINCE.load(Ordering::Relaxed));
                    }
                }
            });
            if let Err(error) = spawned {
                crate::log::write(
                    Severity::Warning,
                    "engine",
                    &format!("no watchdog for a frozen engine thread: {error}"),
                );
            }
        });
    }
}

/// One look of the watchdog's at `now`, the frame in progress begun at `since` (zero between
/// frames): a frame frozen said once, and a frozen one that ended; and the quiet lines written
/// within a second, though nothing more is said.
fn look(now: i64, since: i64) {
    let froze = FROZE_SINCE.load(Ordering::Relaxed);
    let limit = i64::try_from(FROZEN_AFTER.as_millis()).unwrap_or(i64::MAX);

    if froze == 0 && since != 0 && now - since >= limit {
        FROZE_SINCE.store(since, Ordering::Relaxed);
        crate::log::write(
            Severity::Error,
            "engine",
            &format!(
                "the engine thread has not finished a frame for {} s: it may be in an endless loop, or \
                 waiting on itself, as a task blocked on with .Result or .Wait() that awaits the \
                 next frame does",
                (now - since) / 1000
            ),
        );
        mark_froze(true);
    } else if froze != 0 && since != froze {
        FROZE_SINCE.store(0, Ordering::Relaxed);
        crate::log::write(
            Severity::Warning,
            "engine",
            &format!("the engine thread finished its frame after {} s", (now - froze) / 1000),
        );
        mark_froze(false);
    }

    if let Some(open) = open().as_mut()
        && open.flushed.elapsed() >= Duration::from_secs(1)
    {
        let _ = open.log.flush();
        open.flushed = Instant::now();
    }
}

fn mark_froze(froze: bool) {
    if let Some(open) = open().as_mut() {
        let _ = open.log.flush();
        open.flushed = Instant::now();
        let (version, started_ms, path) =
            (open.version.clone(), open.started_ms, open.path.clone());
        let _ = write_marker(&mut open.marker, &version, started_ms, &path, froze);
    }
}

fn write_marker(
    marker: &mut File,
    version: &str,
    started_ms: i64,
    log: &Path,
    froze: bool,
) -> io::Result<()> {
    let log = log.file_name().map(|name| name.to_string_lossy().into_owned()).unwrap_or_default();
    let text =
        format!("version={version}\nstarted={started_ms}\nlog={log}\nfroze={}\n", u8::from(froze));
    marker.set_len(0)?;
    marker.seek(SeekFrom::Start(0))?;
    marker.write_all(text.as_bytes())?;
    marker.flush()
}

/// The markers of `name` in `folder` whose processes are gone, each read and deleted, oldest first.
/// One still held, or one that says nothing yet — a session beginning this moment — is left alone.
fn gather(folder: &Path, name: &str) -> Vec<Ended> {
    let Ok(entries) = fs::read_dir(folder) else {
        return Vec::new();
    };

    let mut gone = Vec::new();
    for entry in entries.flatten() {
        let path = entry.path();
        if !is_session_file(&path, name, "session") {
            continue;
        }

        let Ok(mut marker) = OpenOptions::new().read(true).write(true).open(&path) else {
            continue;
        };
        if marker.try_lock().is_err() {
            continue;
        }

        let mut text = String::new();
        let read = marker.read_to_string(&mut text).ok().and_then(|_| parse(folder, &text));
        let _ = marker.unlock();
        drop(marker);
        if let Some(ended) = read {
            let _ = fs::remove_file(&path);
            if ended.log.exists() {
                gone.push(ended);
            }
        }
    }

    gone.sort_by_key(|ended| ended.started_ms);
    gone
}

fn parse(folder: &Path, text: &str) -> Option<Ended> {
    let value = |key: &str| {
        text.lines().find_map(|line| line.strip_prefix(key)?.strip_prefix('=').map(str::to_owned))
    };
    Some(Ended {
        log: folder.join(value("log")?),
        version: value("version")?,
        started_ms: value("started")?.parse().ok()?,
        froze: value("froze")? == "1",
    })
}

/// Deletes all but the newest `keep` logs of `name`, the one beginning among them; those of the
/// sessions found ended are kept, to be read before they go.
fn prune(folder: &Path, name: &str, keep: usize, gone: &[Ended], beginning: &Path) {
    let Ok(entries) = fs::read_dir(folder) else {
        return;
    };

    // A log's name says when its session began, to the second, so the newest sort last.
    let mut logs: Vec<PathBuf> = entries
        .flatten()
        .map(|entry| entry.path())
        .filter(|path| is_session_file(path, name, "log"))
        .collect();
    logs.sort();
    let past = logs.len().saturating_sub(keep);
    for old in &logs[..past] {
        if old != beginning && !gone.iter().any(|ended| &ended.log == old) {
            let _ = fs::remove_file(old);
        }
    }
}

/// Whether `path` is a session's `log` or `session` file of `name`: `<name>-` and a stamp.
fn is_session_file(path: &Path, name: &str, extension: &str) -> bool {
    path.extension().is_some_and(|found| found == extension)
        && path.file_stem().and_then(|stem| stem.to_str()).is_some_and(|stem| {
            stem.strip_prefix(name)
                .and_then(|rest| rest.strip_prefix('-'))
                .is_some_and(|rest| rest.starts_with(|first: char| first.is_ascii_digit()))
        })
}

fn now_ms() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_or(0, |since| i64::try_from(since.as_millis()).unwrap_or(i64::MAX))
}

/// A time as a line of the log says it: `2026-11-22 09:12:55.123`, in UTC.
fn line_stamp(unix_ms: i64) -> String {
    let ((year, month, day), (hour, minute, second), ms) = split(unix_ms);
    format!("{year:04}-{month:02}-{day:02} {hour:02}:{minute:02}:{second:02}.{ms:03}")
}

/// A time as a log's name says it: `2026-11-22-09-12-55`, in UTC.
fn file_stamp(unix_ms: i64) -> String {
    let ((year, month, day), (hour, minute, second), _) = split(unix_ms);
    format!("{year:04}-{month:02}-{day:02}-{hour:02}-{minute:02}-{second:02}")
}

fn split(unix_ms: i64) -> ((i64, u32, u32), (i64, i64, i64), i64) {
    let seconds = unix_ms.div_euclid(1000);
    let days = seconds.div_euclid(86_400);
    let of_day = seconds.rem_euclid(86_400);
    (civil(days), (of_day / 3600, of_day / 60 % 60, of_day % 60), unix_ms.rem_euclid(1000))
}

/// The year, month and day `days` after 1970-01-01, by the proleptic Gregorian calendar: Howard
/// Hinnant's `civil_from_days` ("chrono-Compatible Low-Level Date Algorithms", 2013).
fn civil(days: i64) -> (i64, u32, u32) {
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let day = doy - (153 * mp + 2) / 5 + 1;
    let month = if mp < 10 { mp + 3 } else { mp - 9 };
    let year = yoe + era * 400 + i64::from(month <= 2);
    (year, u32::try_from(month).unwrap_or(1), u32::try_from(day).unwrap_or(1))
}

#[cfg(test)]
mod tests;
