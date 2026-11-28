//! What a game on Android says, in Android's log.
//!
//! Android gives an app's standard output and error to nothing, so what the engine logs, which a
//! desktop prints on standard error, goes to Android's log instead ([`Logcat`]): each line at the
//! priority of its level, so `adb logcat` and Android Studio show an error as one, without the
//! time, which the log keeps itself. And the standard streams themselves are taken there
//! ([`take_standard_streams`]) - what a game's C# writes to its console, what .NET says of an
//! exception nothing caught, a panic's message - standard output as information and standard error
//! as errors.
//!
//! Everything is tagged [`TAG`], which is what Build And Run reads back.

use std::ffi::{CString, c_char, c_int};
use std::fs::File;
use std::io::{self, BufRead, BufReader};
use std::os::fd::FromRawFd;

use bevy_log::tracing::{Level, Metadata as Event};
use bevy_log::tracing_subscriber::fmt::MakeWriter;

/// The tag everything the game says is logged under.
pub const TAG: &str = "abyss";

/// The longest message Android's log keeps whole, in bytes; a longer one is said in parts.
const LONGEST: usize = 4000;

// Android's log priorities (`android/log.h`).
const INFO: c_int = 4;
const WARN: c_int = 5;
const ERROR: c_int = 6;
const DEBUG: c_int = 3;
const VERBOSE: c_int = 2;

unsafe extern "C" {
    /// `liblog`'s: writes one message to Android's log.
    fn __android_log_write(priority: c_int, tag: *const c_char, text: *const c_char) -> c_int;
    /// The C library's: a pipe, its reading end first.
    fn pipe(ends: *mut c_int) -> c_int;
    /// The C library's: makes `new` the same file as `old`.
    fn dup2(old: c_int, new: c_int) -> c_int;
}

/// Writes the engine's log to Android's; see the module's notes.
pub struct Logcat;

/// A message for Android's log, written as it is dropped, which is once its line is formatted.
pub struct LogcatLine {
    text: Vec<u8>,
    priority: c_int,
}

impl<'a> MakeWriter<'a> for Logcat {
    type Writer = LogcatLine;

    fn make_writer(&'a self) -> Self::Writer {
        LogcatLine { text: Vec::new(), priority: INFO }
    }

    fn make_writer_for(&'a self, event: &Event<'_>) -> Self::Writer {
        let priority = match *event.level() {
            Level::ERROR => ERROR,
            Level::WARN => WARN,
            Level::INFO => INFO,
            Level::DEBUG => DEBUG,
            Level::TRACE => VERBOSE,
        };
        LogcatLine { text: Vec::new(), priority }
    }
}

impl io::Write for LogcatLine {
    fn write(&mut self, bytes: &[u8]) -> io::Result<usize> {
        self.text.extend_from_slice(bytes);
        Ok(bytes.len())
    }

    fn flush(&mut self) -> io::Result<()> {
        Ok(())
    }
}

impl Drop for LogcatLine {
    fn drop(&mut self) {
        say(self.priority, &String::from_utf8_lossy(&self.text));
    }
}

/// Says `text` in Android's log at `priority`, a line at a time and a long one in parts; nothing for
/// nothing.
fn say(priority: c_int, text: &str) {
    let tag = CString::new(TAG).expect("no zero in it");
    for line in text.trim_end().lines() {
        let mut rest = line;
        while !rest.is_empty() {
            let mut cut = rest.len().min(LONGEST);
            while !rest.is_char_boundary(cut) {
                cut -= 1;
            }
            let (part, after) = rest.split_at(cut);
            let part = CString::new(part.replace('\0', " ")).expect("zeros taken out");
            // SAFETY: both are strings that end in a zero, alive through the call.
            unsafe { __android_log_write(priority, tag.as_ptr(), part.as_ptr()) };
            rest = after;
        }
    }
}

/// Takes the process's standard output and error to Android's log, a line at a time, as the game
/// starts: each made the writing end of a pipe whose reading end a thread of its own reads.
/// Nothing where a pipe cannot be made; the streams are left where they were.
pub fn take_standard_streams() {
    for (stream, priority, name) in [(1, INFO, "abyss-stdout"), (2, ERROR, "abyss-stderr")] {
        let mut ends = [0 as c_int; 2];
        // SAFETY: `ends` has room for the two ends `pipe` writes.
        if unsafe { pipe(ends.as_mut_ptr()) } != 0 {
            continue;
        }
        // SAFETY: both ends were just made; the stream is replaced by the writing end, which stays
        // open as the stream from here on.
        if unsafe { dup2(ends[1], stream) } < 0 {
            continue;
        }
        // SAFETY: the reading end was just made and nothing else owns it.
        let reading = unsafe { File::from_raw_fd(ends[0]) };
        let _ = std::thread::Builder::new().name(name.into()).spawn(move || {
            for line in BufReader::new(reading).lines() {
                match line {
                    Ok(line) => say(priority, &line),
                    Err(_) => break,
                }
            }
        });
    }
}
