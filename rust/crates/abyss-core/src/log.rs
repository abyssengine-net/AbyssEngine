//! What the engine has logged, and what has been logged through it.
//!
//! Three kinds of speaker use two libraries in an engine process: Bevy logs through `tracing` (a
//! failed shader, a missing asset, the adapter chosen); the graphics libraries under it (wgpu,
//! naga) through the `log` crate; and scripts and the editor through [`write`](fn@write). All of it
//! arrives here in order and is kept in a ring of [`CAPACITY`] entries that any number of readers
//! walk at their own pace (the editor's Logs panel, a test), none taking anything from another; a
//! reader that fell far enough behind for the ring to drop entries is told how many. A `tracing`
//! event without a subscriber is dropped, so without this a failed asset load would be silent.
//!
//! # Not Bevy's `LogPlugin`, but its parts
//!
//! `LogPlugin` installs a process-wide subscriber and "should not be added multiple times in the
//! same process" (bevy_log 0.20.1, `src/lib.rs:201-203`), while the engine makes a Bevy `App` per
//! world and a test run makes hundreds. So the subscriber is installed here once per process, when
//! the first world is made or something is first written, from the plugin's own parts, at the
//! versions `bevy_log` re-exports:
//!
//! - Bevy's default filter (`bevy_log::DEFAULT_FILTER`, `src/lib.rs:278`) at `info`, with
//!   `RUST_LOG` read as the plugin reads it (`src/lib.rs:422-447`): wgpu only at error, naga from
//!   warnings up; and the engine's additions, `bevy_winit`'s warnings about already-closed windows
//!   ([`QUIET_WINDOWS`]) and Bevy's Tab's about nowhere to go ([`QUIET_TABS`]) left out.
//! - The same standard-error line the plugin prints, so a game run from a terminal prints what a
//!   Bevy game prints.
//! - The `log` bridge, which `try_init` installs alongside the subscriber (tracing-subscriber
//!   0.3.23, `src/util.rs:61-73`).
//! - One layer of its own, [`Keep`], which is what the plugin's `custom_layer` is for.
//!
//! # C# messages keep their target
//!
//! A `tracing` event's target is fixed where the macro is written, so it cannot be "`game`" for one
//! caller and "`editor`" for another, but a `log` record's is a string. So [`write`](fn@write)
//! builds a `log` record, and the bridge carries its target in a field that `tracing-log`'s
//! `NormalizeEvent` reads back (tracing-log 0.2.0, `src/lib.rs:166-192` and `:455-461`), as wgpu's
//! messages keep theirs and as the terminal line prints them. Script messages are filtered by
//! `RUST_LOG` like everything else: `RUST_LOG=game=warn` quiets a chatty one.
//!
//! # When something else got there first
//!
//! A process has one subscriber and one `log` logger, and whoever installs them first keeps them.
//! If that was not this module (say, a game's Rust installed a subscriber before the first world),
//! Bevy's messages go wherever that sends them, and this says so once, in the ring. What is written
//! through [`write`](fn@write) is still kept directly, so the editor's and scripts' messages are
//! never lost.

use std::collections::VecDeque;
use std::fmt::{self, Write as _};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Mutex, MutexGuard, OnceLock, PoisonError};
#[cfg(not(target_arch = "wasm32"))]
use std::time::{SystemTime, UNIX_EPOCH};

// The page's clock in a browser, where the standard library has none.
#[cfg(target_arch = "wasm32")]
use web_time::{SystemTime, UNIX_EPOCH};

use bevy_log::tracing::field::{Field, Visit};
use bevy_log::tracing::{Event, Level, Subscriber};
use bevy_log::tracing_subscriber::layer::{Context, SubscriberExt};
use bevy_log::tracing_subscriber::util::SubscriberInitExt;
use bevy_log::tracing_subscriber::{EnvFilter, Layer, Registry};
use tracing_log::NormalizeEvent;

/// How many entries the engine keeps before it lets go of the oldest.
///
/// Enough for a long session of ordinary messages and a burst of errors on top; a reader that
/// wants more than this keeps its own copy, which is what the editor's panel does.
pub const CAPACITY: usize = 4096;

/// The most of one message the engine keeps, in bytes.
///
/// A ring with a fixed number of entries is only bounded if the entries are, and one caller
/// logging a whole file would otherwise be 4096 files. Longer messages are cut at a character
/// boundary and say how much was left off.
pub const MESSAGE_LIMIT: usize = 16 * 1024;

/// How serious a message is. The numbering is the ABI's.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Hash)]
pub enum Severity {
    /// `tracing`'s finest level, which the default filter leaves out.
    Trace = 0,
    /// Detail for somebody debugging the engine, also left out by default.
    Debug = 1,
    /// Something worth knowing.
    Info = 2,
    /// Something that is probably not what was meant.
    Warning = 3,
    /// Something that failed.
    Error = 4,
}

impl Severity {
    /// The severity an ABI number names, if it names one.
    pub fn from_code(code: u32) -> Option<Self> {
        match code {
            0 => Some(Self::Trace),
            1 => Some(Self::Debug),
            2 => Some(Self::Info),
            3 => Some(Self::Warning),
            4 => Some(Self::Error),
            _ => None,
        }
    }

    fn of(level: &Level) -> Self {
        match *level {
            Level::TRACE => Self::Trace,
            Level::DEBUG => Self::Debug,
            Level::INFO => Self::Info,
            Level::WARN => Self::Warning,
            _ => Self::Error,
        }
    }

    fn as_log(self) -> ::log::Level {
        match self {
            Self::Trace => ::log::Level::Trace,
            Self::Debug => ::log::Level::Debug,
            Self::Info => ::log::Level::Info,
            Self::Warning => ::log::Level::Warn,
            Self::Error => ::log::Level::Error,
        }
    }
}

/// One thing that was said.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Entry {
    /// Its place in the stream, counting from one. Never reused, so a reader's place is a number.
    pub sequence: u64,
    /// How serious it is.
    pub severity: Severity,
    /// When it was said, in milliseconds since the Unix epoch.
    pub unix_ms: i64,
    /// Who said it: the module path of Bevy's and a library's messages - `bevy_asset::server` -
    /// and whatever name a writer gave for one written through [`write`](fn@write).
    pub target: String,
    /// What was said, with any fields the message carried after it as `name=value`.
    pub message: String,
}

/// The entries kept, oldest first, and the number the next one will get.
///
/// A type of its own rather than only the process's, so that what it promises - the oldest go
/// first, and a reader is told how many it missed - is tested with a ring of four rather than by
/// flooding the one every other test in the process is reading.
#[derive(Debug)]
pub struct Ring {
    entries: VecDeque<Entry>,
    capacity: usize,
    next: u64,
}

impl Ring {
    /// An empty ring that keeps `capacity` entries.
    pub const fn new(capacity: usize) -> Self {
        Self { entries: VecDeque::new(), capacity, next: 1 }
    }

    /// Keeps one more entry, letting go of the oldest if the ring is full.
    ///
    /// Returns the sequence number it was given.
    pub fn push(
        &mut self,
        severity: Severity,
        target: &str,
        mut message: String,
        unix_ms: i64,
    ) -> u64 {
        if self.capacity == 0 {
            return 0;
        }

        while self.entries.len() >= self.capacity {
            self.entries.pop_front();
        }

        shorten(&mut message);

        let sequence = self.next;
        self.next += 1;
        self.entries.push_back(Entry {
            sequence,
            severity,
            unix_ms,
            target: target.to_owned(),
            message,
        });

        sequence
    }

    /// The sequence number of the newest entry, or zero while there is none.
    ///
    /// A reader that starts here sees only what is said from now on.
    pub fn latest(&self) -> u64 {
        self.next - 1
    }

    /// The first entry after `after`, and how many entries between the two the ring no longer
    /// holds.
    ///
    /// Zero reads from the beginning of what is kept. Nothing, once there is nothing newer.
    pub fn after(&self, after: u64) -> Option<(&Entry, u64)> {
        let oldest = self.entries.front()?.sequence;
        let wanted = after.saturating_add(1).max(oldest);
        let entry = self.entries.get(usize::try_from(wanted - oldest).ok()?)?;

        Some((entry, entry.sequence - after - 1))
    }
}

/// Cuts a message down to [`MESSAGE_LIMIT`] at a character boundary, and says so.
fn shorten(message: &mut String) {
    if message.len() <= MESSAGE_LIMIT {
        return;
    }

    let mut end = MESSAGE_LIMIT;
    while !message.is_char_boundary(end) {
        end -= 1;
    }

    let left = message.len() - end;
    message.truncate(end);
    let _ = write!(message, "… ({left} more bytes not kept)");
}

/// The process's ring. See the module documentation.
static RING: Mutex<Ring> = Mutex::new(Ring::new(CAPACITY));

/// The ring, whatever a panic elsewhere did to the lock.
///
/// Nothing that holds it can leave it half-changed - a push is one `VecDeque` operation - so a
/// poisoned lock says nothing about the ring, and a log that stopped working because something
/// unrelated panicked would be a log that stopped at the moment it was needed.
fn ring() -> MutexGuard<'static, Ring> {
    RING.lock().unwrap_or_else(PoisonError::into_inner)
}

/// Milliseconds since the Unix epoch, or zero on a clock set before it.
fn now() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_or(0, |since| i64::try_from(since.as_millis()).unwrap_or(i64::MAX))
}

/// Whose subscriber the process has.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Capture {
    /// This module's: Bevy's messages, the libraries' and what is written through
    /// [`write`](fn@write) all arrive through it.
    Installed,
    /// Something else set the process's subscriber or `log` logger first. What is written through
    /// [`write`](fn@write) is still kept; Bevy's messages go wherever that sends them.
    Elsewhere,
}

static CAPTURE: OnceLock<Capture> = OnceLock::new();

/// Whether a world with no render world has been made: see [`no_render_world`].
static NO_RENDER_WORLD: AtomicBool = AtomicBool::new(false);

/// Where Bevy says a resource it hands to the render world has none to go to.
const NO_RENDER_WORLD_TARGET: &str = "bevy_extract::extract_resource";

/// Bevy says, as an error, that each resource it hands to the render world has none to go to
/// (bevy_extract 0.20.1, `src/extract_resource.rs:49-57`), which with no GPU is so and harms
/// nothing; from now on it is not said. Its only other message is of a render world's own system.
pub fn no_render_world() {
    NO_RENDER_WORLD.store(true, Ordering::Relaxed);
}

/// Attaches a program with no console of its own - a built game on Windows, which is a window - to
/// the console of the terminal it was started from, so what it logs is read there as a console
/// program's is, and Ctrl+C there reaches it; started from none, nothing. A standard handle it was
/// already given elsewhere - its log sent to a file or a pipe, `Game.exe --headless 2> server.log`
/// - is kept: attaching points every standard handle at the console, and the log would go there.
#[cfg(windows)]
pub fn attach_to_terminal() {
    use windows_sys::Win32::Storage::FileSystem::{FILE_TYPE_DISK, FILE_TYPE_PIPE, GetFileType};
    use windows_sys::Win32::System::Console::{
        ATTACH_PARENT_PROCESS, AttachConsole, GetStdHandle, STD_ERROR_HANDLE, STD_INPUT_HANDLE,
        STD_OUTPUT_HANDLE, SetStdHandle,
    };

    // SAFETY: plain calls on the process's own standard handles. One that is no handle is typed as
    // unknown, and an attach with no console to attach to fails, changing nothing.
    unsafe {
        let given: Vec<_> = [STD_INPUT_HANDLE, STD_OUTPUT_HANDLE, STD_ERROR_HANDLE]
            .into_iter()
            .map(|which| (which, GetStdHandle(which)))
            .filter(|&(_, handle)| matches!(GetFileType(handle), FILE_TYPE_DISK | FILE_TYPE_PIPE))
            .collect();
        if AttachConsole(ATTACH_PARENT_PROCESS) != 0 {
            for (which, handle) in given {
                SetStdHandle(which, handle);
            }
        }
    }
}

/// Installs the engine's subscriber, if nothing has yet. Every call after the first is a read.
///
/// Called when a world is made and before anything is written, so neither has to know whether
/// the other happened first.
pub fn install() -> Capture {
    *CAPTURE.get_or_init(|| {
        let terminal = bevy_log::tracing_subscriber::fmt::layer();

        // In this crate's own tests, through the writer the test harness captures, so a passing
        // test is quiet and a failing one shows what the engine said while it ran.
        #[cfg(test)]
        let terminal = terminal.with_test_writer();
        // In color only in a terminal: a dedicated server's log sent to a file is read as text.
        #[cfg(all(not(test), not(target_arch = "wasm32"), not(target_os = "android")))]
        let terminal = {
            use std::io::IsTerminal;
            terminal.with_ansi(std::io::stderr().is_terminal()).with_writer(std::io::stderr)
        };
        // On Android, to its log, a line at the priority of its level, without the time or the
        // level, which the log keeps itself; see `crate::logcat`.
        #[cfg(all(not(test), target_os = "android"))]
        let terminal = terminal
            .without_time()
            .with_ansi(false)
            .with_level(false)
            .with_writer(crate::logcat::Logcat);
        // In a browser, to the page's console, without the time, which the console keeps itself and
        // which the standard library cannot read there; see `crate::web`.
        #[cfg(all(not(test), target_arch = "wasm32"))]
        let terminal = terminal.without_time().with_ansi(false).with_writer(crate::web::Console);

        // Asked at each event rather than once a callsite, as a world with no GPU may come later.
        let rendered = bevy_log::tracing_subscriber::filter::filter_fn(|metadata| {
            !(NO_RENDER_WORLD.load(Ordering::Relaxed)
                && metadata.target() == NO_RENDER_WORLD_TARGET)
        });
        // Bevy's own spans, which the Profiler has its systems' and schedules' runs in, are left
        // out of the line: it would start with the system each message was written in.
        let terminal =
            terminal.with_filter(bevy_log::tracing_subscriber::filter::filter_fn(|metadata| {
                !(metadata.is_span() && metadata.target().starts_with("bevy_ecs"))
            }));
        let subscriber =
            Registry::default().with(Keep).with(filter()).with(rendered).with(terminal);
        #[cfg(feature = "profiler")]
        let subscriber = subscriber.with(crate::profile::systems::layer());

        match subscriber.try_init() {
            Ok(()) => Capture::Installed,
            Err(refused) => {
                ring().push(
                    Severity::Warning,
                    "abyss_core::log",
                    format!(
                        "the engine's log could not be installed ({refused}); Bevy's own messages \
                         are going wherever the subscriber that was installed first sends them"
                    ),
                    now(),
                );
                Capture::Elsewhere
            }
        }
    })
}

/// Bevy's default filter at `info`, and [`QUIET_WINDOWS`], [`QUIET_TABS`], [`QUIET_ANDROID`] and
/// [`QUIET_IOS`], with `RUST_LOG` on top.
///
/// The same as `LogPlugin` builds (bevy_log 0.20.1, `src/lib.rs:422-447`), down to falling back
/// to the defaults alone when `RUST_LOG` does not parse rather than to some of it.
fn filter() -> EnvFilter {
    let defaults = EnvFilter::builder().parse_lossy(format!(
        "{},{},{QUIET_WINDOWS}{QUIET_TABS}{QUIET_ANDROID}{QUIET_IOS}",
        Level::INFO,
        bevy_log::DEFAULT_FILTER
    ));
    let asked = std::env::var(EnvFilter::DEFAULT_ENV).unwrap_or_default();

    asked
        .split(',')
        .filter(|directive| !directive.is_empty())
        .try_fold(defaults.clone(), |filter, directive| {
            directive.parse().map(|parsed| filter.add_directive(parsed))
        })
        .unwrap_or(defaults)
}

/// `bevy_winit`'s event handler from errors up, and not its warnings; and its window systems from
/// warnings up, and not their notes.
///
/// - **The event handler** warns about an event for a window it no longer knows (bevy_winit 0.20.1,
///   `src/state.rs:228-237`), and the platform sends one - `Destroyed` - for every window the
///   engine closes, after Bevy has let go of it. Those two are the only warnings the module has.
/// - **The window systems** note each window they make and close and each screen taken away
///   (bevy_winit 0.20.1, `src/system.rs:67`, `:239`, `:270`), `Creating new window (675v0)`.
///
/// The editor opens and closes windows as a matter of course, a panel torn off and docked back or
/// a popup or menu hanging past the edge, so the Logs panel filled with a line about nothing each
/// time. Their errors, and the systems' warnings, still come through;
/// `RUST_LOG=bevy_winit::state=warn,bevy_winit::system=info` brings the rest back. Bevy's own
/// filter keeps wgpu out of the way the same way.
const QUIET_WINDOWS: &str = "bevy_winit::state=error,bevy_winit::system=warn";

/// Bevy's Tab from errors up, and not its warnings.
///
/// Its window observer warns of every Tab that finds nowhere to go (bevy_input_focus 0.20.1,
/// `src/tab_navigation.rs:455-456`), its module's only warning: with no document shown, or none
/// with an element Tab can reach - a game playing with only its HUD up, Tab its scoreboard or its
/// inventory - each press put `Tab navigation error: No focusable entities found` in the Logs
/// panel. Its other causes are a focused element outside every tab group or one its group no longer
/// lists, which the engine's documents never leave, as each root is a group
/// (`ui/navigation.rs`). `RUST_LOG=bevy_input_focus::tab_navigation=warn` brings them back.
const QUIET_TABS: &str = ",bevy_input_focus::tab_navigation=error";

/// On Android, winit's Android events from errors up, and not its warnings.
///
/// Nearly every warning it has there is a note of its own, `TODO: forward onStart notification to
/// application` and the like (winit 0.30.13, `src/platform_impl/android/mod.rs:223-296`), said as
/// the game starts, stops, comes back and turns, which a game can do nothing about; Build And Run
/// would show four of them as warnings each time. `RUST_LOG=winit::platform_impl::android=warn`
/// brings them back.
#[cfg(target_os = "android")]
const QUIET_ANDROID: &str = ",winit::platform_impl::android=error";
#[cfg(not(target_os = "android"))]
const QUIET_ANDROID: &str = "";

/// On iOS, winit's iOS events from errors up only, not its warnings or notes; and not what
/// `bevy_winit` says about a cursor and a screen, of which a phone has none and one.
///
/// - winit warns of every call iOS cannot answer (winit 0.30.13,
///   `src/platform_impl/ios/window.rs`), and the engine asks whether the window is minimized and
///   maximized every frame, as on a desktop; it also notes every event handled outside the frame
///   loop (`app_state.rs`), so a game's own messages would drown in them.
/// - `bevy_winit` creates the window as iOS starts the app (bevy_winit 0.20.1,
///   `src/state.rs:180-188`), and when no frame runs before that, its cursor system's first frame
///   treats the window's cursor options as changed and has winit release the cursor
///   (`src/system.rs:597-623`), which winit refuses on iOS: an error from `winit_windows`, whose
///   other messages are warnings about the screen a window opens on, and a warning from `system`,
///   whose other warnings concern what an iOS game never does (an exclusive video mode, a dragged
///   or transparent window) and whose notes are about window creation. The game can neither tell
///   which startup it gets nor do anything about it.
///
/// `RUST_LOG=winit::platform_impl::ios=warn,bevy_winit=warn` brings them back.
#[cfg(any(test, target_os = "ios"))]
const IOS_QUIET: &str =
    ",winit::platform_impl::ios=error,bevy_winit::winit_windows=off,bevy_winit::system=error";
#[cfg(target_os = "ios")]
const QUIET_IOS: &str = IOS_QUIET;
#[cfg(not(target_os = "ios"))]
const QUIET_IOS: &str = "";

/// Says something into the engine's log, as `target`.
///
/// `target` is who is speaking: `game` for a script, `editor` for the editor, anything a caller
/// finds useful. It is kept with the message, printed with it on standard error, and matched by
/// `RUST_LOG` the way a module path is.
pub fn write(severity: Severity, target: &str, message: &str) {
    match install() {
        Capture::Installed => ::log::logger().log(
            &::log::Record::builder()
                .level(severity.as_log())
                .target(target)
                .args(format_args!("{message}"))
                .build(),
        ),
        Capture::Elsewhere => {
            let unix_ms = now();
            ring().push(severity, target, message.to_owned(), unix_ms);
            crate::session::append(severity, target, message, unix_ms);
        }
    }
}

/// The sequence number of the newest entry, or zero while there is none.
pub fn latest() -> u64 {
    ring().latest()
}

/// Hands the first entry after `after`, and how many before it the ring let go of, to `read`.
///
/// A callback rather than a copy, so that a caller copying into a buffer of its own - the ABI -
/// copies once. The ring is locked while `read` runs, so it should not write to the log.
pub fn read_after<R>(after: u64, read: impl FnOnce(&Entry, u64) -> R) -> Option<R> {
    let ring = ring();
    ring.after(after).map(|(entry, missed)| read(entry, missed))
}

/// The layer that keeps what the subscriber lets through.
struct Keep;

impl<S: Subscriber> Layer<S> for Keep {
    fn on_event(&self, event: &Event<'_>, _: Context<'_, S>) {
        // A `log` record arrives as an event whose own target is `log`; where it really came from
        // is in its fields.
        let normalized = event.normalized_metadata();
        let metadata = normalized.as_ref().unwrap_or_else(|| event.metadata());

        let mut text = Text::default();
        event.record(&mut text);

        // And to the session's file, where one is begun (`crate::session`): after the ring, which a
        // session beginning reads what was said before it from, and not while the ring is held, so
        // the two locks are never held together.
        let (severity, unix_ms, message) = (Severity::of(metadata.level()), now(), text.finish());
        // What is said of a sheet, in the words the sheet was written in.
        #[cfg(feature = "ui")]
        let message = crate::ui::as_written(&message).unwrap_or(message);
        ring().push(severity, metadata.target(), message.clone(), unix_ms);
        crate::session::append(severity, metadata.target(), &message, unix_ms);
    }
}

/// An event's fields, as the terminal line writes them: the message, then `name=value`.
#[derive(Default)]
struct Text {
    message: String,
    rest: String,
}

impl Text {
    fn finish(self) -> String {
        if self.message.is_empty() {
            self.rest.trim_start().to_owned()
        } else {
            self.message + &self.rest
        }
    }
}

impl Visit for Text {
    // A string message unquoted and any other string quoted, as tracing-subscriber 0.3.23's own
    // visitor does (`src/fmt/format/mod.rs:1264-1273`).
    fn record_str(&mut self, field: &Field, value: &str) {
        if field.name() == "message" {
            self.message.push_str(value);
        } else {
            self.record_debug(field, &value);
        }
    }

    fn record_debug(&mut self, field: &Field, value: &dyn fmt::Debug) {
        match field.name() {
            "message" => {
                let _ = write!(self.message, "{value:?}");
            }
            // Where a `log` record came from, which `normalized_metadata` has already read. The
            // terminal line skips these too (`src/fmt/format/mod.rs:1306-1310`).
            name if name.starts_with("log.") => {}
            name => {
                let _ = write!(self.rest, " {name}={value:?}");
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Everything the process's log says after `from`, as severity, target and message.
    ///
    /// Other tests are writing to the same log at the same time, so each test looks for what it
    /// said rather than for what was said next.
    fn said_since(from: u64) -> Vec<(Severity, String, String)> {
        let mut found = Vec::new();
        let mut after = from;

        while let Some(next) = read_after(after, |entry, _| {
            (entry.sequence, entry.severity, entry.target.clone(), entry.message.clone())
        }) {
            after = next.0;
            found.push((next.1, next.2, next.3));
        }

        found
    }

    #[test]
    fn what_bevy_says_is_kept_with_where_it_came_from() {
        assert_eq!(install(), Capture::Installed);
        let from = latest();

        bevy_log::warn!(target: "abyss_log_test::bevy", "a {} was {}", "shader", "late");

        assert!(said_since(from).contains(&(
            Severity::Warning,
            "abyss_log_test::bevy".to_owned(),
            "a shader was late".to_owned(),
        )));
    }

    /// What is said of a sheet is kept in the words the sheet was written in: the engine's twin of
    /// `background-image` as `background-image`, of `background` as `background`, and an image a
    /// sheet names by its own path, not the one the engine reads it by.
    #[cfg(feature = "ui")]
    #[test]
    fn what_is_said_of_a_sheet_names_what_it_wrote() {
        install();
        let from = latest();

        bevy_log::warn!(
            target: "abyss_log_test::sheet",
            "'-abyss-background-image' and '-abyss-background' unread; no ui/panel.png.sheet-image"
        );

        assert!(said_since(from).contains(&(
            Severity::Warning,
            "abyss_log_test::sheet".to_owned(),
            "'background-image' and 'background' unread; no ui/panel.png".to_owned(),
        )));
    }

    /// wgpu and naga speak through the `log` crate, and what arrives through the bridge is an
    /// event whose own target is `log`. The record's is the one worth keeping.
    #[test]
    fn a_record_from_the_log_crate_keeps_its_own_target() {
        install();
        let from = latest();

        ::log::error!(target: "abyss_log_test::wgpu_like", "validation failed");

        assert!(said_since(from).contains(&(
            Severity::Error,
            "abyss_log_test::wgpu_like".to_owned(),
            "validation failed".to_owned(),
        )));
    }

    #[test]
    fn fields_follow_the_message() {
        install();
        let from = latest();

        bevy_log::error!(target: "abyss_log_test::fields", path = "hat.png", attempts = 3, "could not load");

        assert!(said_since(from).contains(&(
            Severity::Error,
            "abyss_log_test::fields".to_owned(),
            "could not load path=\"hat.png\" attempts=3".to_owned(),
        )));
    }

    /// Bevy's own filter: `info` and up, and wgpu only when it is an error.
    #[test]
    fn what_the_filter_leaves_out_is_not_kept() {
        install();
        let from = latest();

        bevy_log::debug!(target: "abyss_log_test::quiet", "detail nobody asked for");
        ::log::warn!(target: "wgpu_core::abyss_log_test", "a warning Bevy keeps out of the way");
        bevy_log::info!(target: "abyss_log_test::quiet", "marker");

        let said = said_since(from);
        assert!(said.iter().any(|(_, _, message)| message == "marker"));
        assert!(!said.iter().any(|(_, _, message)| message == "detail nobody asked for"));
        assert!(
            !said.iter().any(|(_, _, message)| message == "a warning Bevy keeps out of the way")
        );
    }

    /// On iOS, winit's iOS warnings and what `bevy_winit` says of a cursor and a screen are left
    /// out; `bevy_winit`'s errors from its systems, and everyone else's word, are not.
    #[test]
    fn on_ios_bevy_s_word_of_a_cursor_and_a_screen_is_not_kept() {
        use bevy_log::tracing::{self, Level};

        let quiet = EnvFilter::builder().parse_lossy(format!("{}{IOS_QUIET}", Level::INFO));
        let subscriber = bevy_log::tracing_subscriber::registry().with(quiet);
        tracing::subscriber::with_default(subscriber, || {
            assert!(!tracing::enabled!(target: "bevy_winit::winit_windows", Level::ERROR));
            assert!(!tracing::enabled!(target: "bevy_winit::winit_windows", Level::WARN));
            assert!(!tracing::enabled!(target: "bevy_winit::system", Level::WARN));
            assert!(!tracing::enabled!(target: "winit::platform_impl::ios::window", Level::WARN));
            assert!(tracing::enabled!(target: "bevy_winit::system", Level::ERROR));
            assert!(!tracing::enabled!(target: "bevy_winit::system", Level::INFO));
            assert!(tracing::enabled!(target: "winit::platform_impl::ios::window", Level::ERROR));
            assert!(tracing::enabled!(target: "player", Level::INFO));
            assert!(tracing::enabled!(target: "bevy_render::renderer", Level::WARN));
        });
    }

    /// `bevy_winit`'s warning about a window already closed is left out, and its errors are not;
    /// its note of a window made or closed is left out, and its window systems' warnings are not.
    #[test]
    fn a_warning_about_a_closed_window_is_not_kept() {
        install();
        let from = latest();

        bevy_log::warn!(target: "bevy_winit::state", "Skipped event Destroyed for unknown winit Window Id");
        bevy_log::error!(target: "bevy_winit::state", "an error from the event loop");
        bevy_log::info!(target: "bevy_winit::system", "Creating new window  (675v0)");
        bevy_log::info!(target: "bevy_winit::system", "Closing window 675v0");
        bevy_log::warn!(target: "bevy_winit::system", "a window could not be dragged");

        let said = said_since(from);
        assert!(said.iter().any(|(_, _, message)| message == "an error from the event loop"));
        assert!(!said.iter().any(|(_, _, message)| message.starts_with("Skipped event Destroyed")));
        assert!(!said.iter().any(|(_, _, message)| message.starts_with("Creating new window")));
        assert!(!said.iter().any(|(_, _, message)| message.starts_with("Closing window")));
        assert!(said.iter().any(|(_, _, message)| message == "a window could not be dragged"));
    }

    #[test]
    fn a_written_message_comes_back_under_the_name_it_was_given() {
        let from = latest();

        write(Severity::Warning, "game", "Привет — the player fell through the floor");

        assert!(said_since(from).contains(&(
            Severity::Warning,
            "game".to_owned(),
            "Привет — the player fell through the floor".to_owned(),
        )));
    }

    #[test]
    fn the_oldest_go_first_and_a_reader_that_fell_behind_is_told_how_many() {
        let mut ring = Ring::new(4);

        for n in 1..=6 {
            ring.push(Severity::Info, "t", format!("m{n}"), 0);
        }

        assert_eq!(ring.latest(), 6);

        // Asked from the start, the first entry it still has is the third, and two went first.
        let (entry, missed) = ring.after(0).expect("an entry");
        assert_eq!((entry.sequence, entry.message.as_str(), missed), (3, "m3", 2));

        // Caught up, a reader misses nothing and reads in order.
        let (entry, missed) = ring.after(4).expect("an entry");
        assert_eq!((entry.sequence, missed), (5, 0));

        assert!(ring.after(6).is_none());
        assert!(ring.after(u64::MAX).is_none());
        assert!(Ring::new(4).after(0).is_none());
    }

    #[test]
    fn a_message_too_long_to_keep_is_cut_and_says_so() {
        let mut ring = Ring::new(1);

        // A two-byte character straddling the limit, which a cut by bytes would split.
        let long = format!("{}é{}", "a".repeat(MESSAGE_LIMIT - 1), "b".repeat(100));
        ring.push(Severity::Info, "t", long, 0);

        let (entry, _) = ring.after(0).expect("an entry");
        assert!(entry.message.starts_with(&"a".repeat(MESSAGE_LIMIT - 1)));
        assert!(
            entry.message.ends_with("… (102 more bytes not kept)"),
            "{}",
            &entry.message[MESSAGE_LIMIT - 8..]
        );
    }

    /// A built game started from a terminal with its log sent to a file - `Game.exe --headless 2>
    /// server.log` in cmd - attaches to the terminal's console for its Ctrl+C, and still logs to the
    /// file. Run as the child it starts, under a cmd of its own with a console no one sees: given
    /// no console, as a window is, then attached as the player attaches.
    #[cfg(windows)]
    #[test]
    fn a_log_sent_to_a_file_stays_there_when_the_terminal_is_attached() {
        use std::io::Write as _;
        use std::os::windows::process::CommandExt;

        const CHILD: &str = "ABYSS_LOG_ATTACH_CHILD";
        const SAID: &str = "said into the file";
        if std::env::var_os(CHILD).is_some() {
            // SAFETY: a plain call; the child's standard handles stay as cmd gave them.
            unsafe { windows_sys::Win32::System::Console::FreeConsole() };
            attach_to_terminal();
            std::io::stderr().write_all(SAID.as_bytes()).unwrap();
            return;
        }

        let file =
            std::env::temp_dir().join(format!("abyss-log-attach-{}.txt", std::process::id()));
        let test = "log::tests::a_log_sent_to_a_file_stays_there_when_the_terminal_is_attached";
        let exe = std::env::current_exe().unwrap();
        const CREATE_NO_WINDOW: u32 = 0x0800_0000;
        let status = std::process::Command::new("cmd")
            .raw_arg(format!(
                "/c \"\"{}\" {test} --exact 2> \"{}\"\"",
                exe.display(),
                file.display()
            ))
            .env(CHILD, "1")
            .stdout(std::process::Stdio::null())
            .creation_flags(CREATE_NO_WINDOW)
            .status()
            .unwrap();
        let written = std::fs::read_to_string(&file).unwrap_or_default();
        let _ = std::fs::remove_file(&file);

        assert!(status.success());
        assert!(written.contains(SAID), "the file has: {written:?}");
    }
}
