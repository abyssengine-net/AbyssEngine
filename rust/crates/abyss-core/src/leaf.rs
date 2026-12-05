//! Leaves: the entry points C# calls without .NET's GC transition.
//!
//! A call from .NET into native code normally switches its thread out of the collector's
//! cooperative mode for the call and back after it, so a collection can run while native code
//! does. A leaf's import is marked `[SuppressGCTransition]` instead, which skips both switches:
//! about 1.5 ns of a call of about 6 in a game's NativeAOT executable, measured by
//! `dotnet/bench/Abyss.Bench`'s `calls`. The engine marks the entry point itself `#[leaf]`
//! (`abyss-macros`), and `abyss-ffi`'s tests hold the two lists equal.
//!
//! While a leaf runs, the collector cannot stop its thread, so a leaf must be what .NET asks of
//! such a callee (`SuppressGCTransitionAttribute`'s remarks):
//!
//! * **It never calls into .NET.** No schedule runs in it, so no host frame and no system, and no
//!   callback is called: .NET ends the process when one is.
//! * **It never waits.** No file or other I/O, no lock - not the engine's, nor one of Bevy's such
//!   as its type registry's or its asset server's (`AssetServer::get_path` reads under one) - no
//!   line in the log, which is kept under a lock, and nothing another thread must do first: every
//!   other thread that needs a collection waits for it.
//! * **It is short.** Work bounded by what it is given or one entity's data, never a load, a
//!   build, or a walk over every entity, every shadow caster or a whole tile map.
//!
//! The first is checked: in a build with debug assertions, a leaf marks its thread while its body
//! runs ([`Running`]), and each place the engine calls into .NET asserts none is ([`outside`]).
//! The others are the reviewer's, down every function a leaf calls. A panic is the one exception:
//! the engine's hook writes it to the session's log, once, as the world it reached is poisoned.

/// While one is alive, a leaf's body is running on this thread; `#[leaf]` makes one first thing.
/// Nothing at all without debug assertions.
#[must_use = "a leaf is running only while this is alive"]
pub struct Running {
    /// Not `Send`: it says something of the thread it was made on.
    _here: core::marker::PhantomData<*const ()>,
}

#[cfg(debug_assertions)]
thread_local! {
    /// How many leaves' bodies are running on this thread: one, or none.
    static RUNNING: core::cell::Cell<u32> = const { core::cell::Cell::new(0) };
}

impl Running {
    /// A leaf's body begins on this thread.
    #[inline]
    pub fn now() -> Self {
        #[cfg(debug_assertions)]
        RUNNING.set(RUNNING.get() + 1);
        Self { _here: core::marker::PhantomData }
    }
}

impl Drop for Running {
    #[inline]
    fn drop(&mut self) {
        #[cfg(debug_assertions)]
        RUNNING.set(RUNNING.get() - 1);
    }
}

/// Says where the engine is about to call into .NET, `what`, and fails there, in a build with debug
/// assertions, if a leaf is running on this thread.
///
/// # Panics
///
/// In a build with debug assertions, under a leaf.
#[inline]
#[track_caller]
pub fn outside(what: &str) {
    #[cfg(debug_assertions)]
    assert!(
        RUNNING.get() == 0,
        "a leaf - an entry point C# calls without .NET's GC transition - reached {what}, a call into \
         .NET, which ends the process from a leaf; see `abyss_core::leaf`"
    );
    #[cfg(not(debug_assertions))]
    let _ = what;
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A call into .NET is refused under a leaf, and allowed again once the leaf's body is done.
    #[test]
    #[cfg(debug_assertions)]
    fn a_leaf_never_calls_into_dotnet() {
        outside("nothing");

        let refused = std::panic::catch_unwind(|| {
            let _leaf = Running::now();
            outside("the host's frame");
        });
        let said = refused.expect_err("a call into .NET under a leaf is refused");
        let said = said.downcast_ref::<String>().expect("a message");
        assert!(said.contains("reached the host's frame"), "{said}");

        // Undone as the leaf unwound, so the thread is no leaf's now.
        outside("the host's frame");
    }
}
