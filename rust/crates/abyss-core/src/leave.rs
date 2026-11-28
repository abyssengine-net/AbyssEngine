//! Whether a browser asks before the page a game plays on is left: its tab closed or reloaded, or
//! another page opened in it.
//!
//! **The browser's question, not the game's.** A page cannot keep its tab open to ask in its own
//! words. All it may do is answer `beforeunload`, and the browser then asks its own question,
//! "Leave site?". A game holds it while it has something to lose (`GameApplication.HoldQuit` on the
//! C# side), and the page's `abyssHoldLeave` adds or takes away its answer
//! (`dotnet/build/player-web/page/abyss-web.js`).
//!
//! Anywhere else there is no page, and nothing is done: a game's window asks through its own
//! close.

/// Says whether the browser asks before the game's page is left, as the module's notes say.
pub fn hold(held: bool) {
    tell_page(held);
}

#[cfg(all(not(test), target_arch = "wasm32"))]
fn tell_page(held: bool) {
    if page::hold_leave(held).is_err() {
        bevy_log::warn!(
            "this page cannot ask before it is left: its abyss-web.js is older than the engine"
        );
    }
}

#[cfg(all(not(test), not(target_arch = "wasm32")))]
fn tell_page(_held: bool) {}

#[cfg(test)]
thread_local! {
    /// What a test's page was last told, in place of a page.
    static HELD: std::cell::Cell<Option<bool>> = const { std::cell::Cell::new(None) };
}

#[cfg(test)]
fn tell_page(held: bool) {
    HELD.with(|kept| kept.set(Some(held)));
}

#[cfg(all(not(test), target_arch = "wasm32"))]
mod page {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        /// The page's way to have the browser ask before it is left; see the module's notes.
        #[wasm_bindgen(catch, js_name = abyssHoldLeave)]
        pub fn hold_leave(held: bool) -> Result<(), JsValue>;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// What a game says is handed on to the page as it says it, held and let go.
    #[test]
    fn the_page_is_told_whether_to_ask() {
        hold(true);
        assert_eq!(HELD.with(std::cell::Cell::get), Some(true));
        hold(false);
        assert_eq!(HELD.with(std::cell::Cell::get), Some(false));
    }
}
