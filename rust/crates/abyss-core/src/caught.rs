//! A panic caught: what it said, and where it was raised.
//!
//! # Why a hook
//!
//! What `catch_unwind` hands back is the panic's payload - the message, as a `&str` or a `String` -
//! and nothing about where it came from. Only the panic hook is told that (`PanicHookInfo::
//! location`), and it is told on the thread that panicked, which for a system run by Bevy's
//! multi-threaded executor is one of the task pool's, not the one that catches it. So [`install`]
//! adds a hook that writes down where each panic was raised, beside what it said, and hands on to
//! whichever hook was there before - the standard one prints the line a Rust program always
//! prints - and [`Caught::of`] finds the place again by the message.
//!
//! By the message, because there is nothing else the two ends share: the payload the hook sees is
//! not the one `catch_unwind` returns (the standard library formats a message lazily and boxes it
//! afresh to unwind with). Two panics saying the same thing at once on two threads could be given
//! each other's place; nothing else can be given a wrong one, and a panic the hook never saw - a
//! game's own hook put in ours' place - is caught with no place rather than a wrong one.

use std::any::Any;
use std::collections::VecDeque;
use std::fmt;
use std::sync::{Mutex, Once, PoisonError};

/// What a caught panic said, and where it was raised when that is known.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Caught {
    /// What it said: its message, or a note that it had none that can be printed.
    pub message: String,
    /// The file, line and column it was raised at, as Rust prints them.
    pub location: Option<String>,
}

impl Caught {
    /// Describes a panic from the payload `catch_unwind` returned.
    ///
    /// Where it was raised is taken from what [`install`]'s hook wrote down, so asked for once:
    /// a second call for the same panic finds no place.
    pub fn of(payload: &(dyn Any + Send)) -> Self {
        let said = message(payload);
        let location = take_location(said);

        Self {
            message: said.map_or_else(|| "a panic with no message".to_owned(), str::to_owned),
            location,
        }
    }
}

impl fmt::Display for Caught {
    /// `at src/lib.rs:12:5: what it said`, as the line Rust prints for a panic reads after
    /// "panicked"; the message alone when the place is not known.
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match &self.location {
            Some(location) => write!(f, "at {location}: {}", self.message),
            None => f.write_str(&self.message),
        }
    }
}

/// How many messages' places are kept waiting to be asked for.
///
/// Each is asked for straight after it is caught, so only panics nobody catches, or that are
/// caught somewhere that does not ask, stay; this bounds them. A message is kept once however
/// often it is raised, at the latest place it was raised, so a system that panics on every frame is
/// one entry for as long as it goes on, and cannot push out the place of a panic raised on another
/// thread before that one is caught and asked about.
const KEPT: usize = 64;

/// A panic the hook saw.
struct Raised {
    message: Option<String>,
    location: String,
}

static RAISED: Mutex<VecDeque<Raised>> = Mutex::new(VecDeque::new());

/// Adds the hook that writes down where each panic was raised, if it is not there yet.
///
/// Once per process, whoever asks; every call after the first does nothing. The hook that was in
/// place is kept and called after it, so what a panic prints is unchanged.
pub fn install() {
    static ONCE: Once = Once::new();

    ONCE.call_once(|| {
        let previous = std::panic::take_hook();
        std::panic::set_hook(Box::new(move |info| {
            if let Some(location) = info.location() {
                // A panic in here would abort the process, so a lock poisoned by some other
                // panic is used as it is: the queue holds nothing a half-finished push breaks.
                let said = message(info.payload());
                let mut raised = RAISED.lock().unwrap_or_else(PoisonError::into_inner);
                if let Some(at) = raised.iter().position(|panic| panic.message.as_deref() == said) {
                    raised.remove(at);
                } else if raised.len() == KEPT {
                    raised.pop_front();
                }
                raised.push_back(Raised {
                    message: said.map(str::to_owned),
                    location: location.to_string(),
                });
                drop(raised);

                // Written to the session's log and flushed, with its stack, where one is begun:
                // what is said of it after may never be, where it ends the process.
                crate::session::panicked(said, &location.to_string());
            }

            previous(info);
        }));
    });
}

/// What a panic's payload says, if it is text: `panic!` with a message makes a `String`, and with
/// a literal alone a `&'static str`.
fn message(payload: &(dyn Any + Send)) -> Option<&str> {
    payload
        .downcast_ref::<&str>()
        .copied()
        .or_else(|| payload.downcast_ref::<String>().map(String::as_str))
}

/// Where the latest panic that said this was raised, taken so it is not found again.
fn take_location(said: Option<&str>) -> Option<String> {
    let mut raised = RAISED.lock().unwrap_or_else(PoisonError::into_inner);
    let at = raised.iter().rposition(|panic| panic.message.as_deref() == said)?;
    raised.remove(at).map(|panic| panic.location)
}

#[cfg(test)]
mod tests {
    use std::panic::{catch_unwind, panic_any};

    use super::*;

    fn caught(panicking: impl FnOnce() + std::panic::UnwindSafe) -> Caught {
        install();
        let payload = catch_unwind(panicking).expect_err("it panics");
        Caught::of(&*payload)
    }

    #[test]
    fn a_panic_says_what_it_said_and_where() {
        let line = line!() + 1;
        let caught = caught(|| panic!("the radius is {}", -1));

        assert_eq!(caught.message, "the radius is -1");
        let location = caught.location.as_deref().expect("the hook saw it");
        assert!(location.starts_with(&format!("{}:{line}:", file!())), "{location}");
        assert_eq!(caught.to_string(), format!("at {location}: the radius is -1"));
    }

    #[test]
    fn a_literal_says_itself() {
        let caught = caught(|| panic!("a literal alone"));
        assert_eq!(caught.message, "a literal alone");
        assert!(caught.location.is_some());
    }

    /// The case Bevy's multi-threaded executor makes: raised on one thread and caught on another,
    /// once the first has handed the payload over.
    #[test]
    fn a_panic_on_another_thread_is_found_where_it_is_caught() {
        install();
        let line = line!() + 1;
        let worker = std::thread::spawn(|| panic!("raised on a worker, {}", 7));
        let payload = worker.join().unwrap_err();

        let caught = Caught::of(&*payload);
        assert_eq!(caught.message, "raised on a worker, 7");
        let location = caught.location.expect("the hook saw it on the worker");
        assert!(location.starts_with(&format!("{}:{line}:", file!())), "{location}");
    }

    #[test]
    fn a_place_is_found_once() {
        install();
        let payload = catch_unwind(|| panic!("asked about twice")).unwrap_err();

        assert!(Caught::of(&*payload).location.is_some());
        assert_eq!(Caught::of(&*payload).location, None, "and not a second time");
    }

    /// A system panicking on every frame, beside a panic somewhere else not yet asked about.
    #[test]
    fn a_panic_raised_over_and_over_does_not_push_another_s_place_out() {
        install();
        let first = catch_unwind(|| panic!("raised once, asked about last")).unwrap_err();

        for _ in 0..KEPT * 2 {
            let _ = catch_unwind(|| panic!("raised over and over, never asked about"));
        }

        assert!(Caught::of(&*first).location.is_some());
    }

    #[test]
    fn a_panic_with_no_text_says_so() {
        let caught = caught(|| panic_any(42_u32));
        assert_eq!(caught.message, "a panic with no message");
    }
}
