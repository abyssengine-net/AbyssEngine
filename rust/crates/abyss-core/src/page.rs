//! A game's own calls to the page it plays on in a browser, and the page's calls to the game: what
//! a game's `[JSImport]` and `[JSExport]` methods go through (the C# side is `JSCalls`, its bodies
//! written by the engine's source generator).
//!
//! **To the page.** A call names a script in the game's `web/` folder, a function it exports and
//! its arguments as JSON. The page's `abyssPageCall` returns at once with the function's result,
//! or, where that is a promise, later through [`page_settled`], which keeps the result until the
//! game takes it on a frame ([`take_settled`]).
//!
//! **From the page.** A call to a `[JSExport]` method ([`call_game`]) is kept until the game takes
//! it at the start of its next frame ([`take_call`]), and the page gets its result through
//! [`resolve`] once the method has run, so it waits on a promise. Never at once, since between
//! frames the world belongs to the frame loop and no C# may reach it; see `crate::app`.
//!
//! **One thread.** A browser runs the game on the page's thread, so what is kept here is
//! thread-local, as the page's calls arrive between the game's frames.
//!
//! The page's side is `dotnet/build/player-web/page/abyss-web.js`.

use std::cell::RefCell;
use std::collections::VecDeque;

#[cfg(not(target_arch = "wasm32"))]
use crate::error::AbyssError;
use crate::error::AbyssResult;

/// What the page said to a call.
#[derive(Debug, PartialEq, Eq)]
pub enum Answer {
    /// What the function gave, as JSON: `null` for nothing.
    Value(String),
    /// A promise: the answer comes later, as the call settles.
    Waiting,
    /// What the function threw, or why it could not be called.
    Failed(String),
}

/// A call to the page that has settled: its number, whether it was kept, and what it gave as JSON
/// or why it was broken.
#[derive(Debug, PartialEq, Eq)]
pub struct Settled {
    /// The call's number, as the game gave it.
    pub call: u32,
    /// Whether the promise was kept.
    pub ok: bool,
    /// What it gave as JSON, or why it was broken.
    pub text: String,
}

/// A call from the page to one of the game's `[JSExport]` methods: its number, the class and the
/// method as the page names them, and the arguments as a JSON array.
#[derive(Debug, PartialEq, Eq)]
pub struct GameCall {
    /// The call's number, which the page is answered by.
    pub call: u32,
    /// The class, as the page names it: its C# name.
    pub type_name: String,
    /// The method, as the page names it: camel-cased.
    pub function: String,
    /// The arguments, as a JSON array.
    pub args: String,
}

#[derive(Default)]
struct Kept {
    settled: VecDeque<Settled>,
    calls: VecDeque<GameCall>,
    next: u32,
}

thread_local! {
    static KEPT: RefCell<Kept> = RefCell::new(Kept::default());
}

/// Calls `function` of the game's `web/<script>.js` with `args`, a JSON array, as call `call`,
/// whose answer comes through [`take_settled`] where the function gave a promise.
///
/// # Errors
///
/// [`crate::error::AbyssError::NoPage`] outside a browser.
pub fn call(script: &str, function: &str, args: &str, call: u32) -> AbyssResult<Answer> {
    page_call(script, function, args, call)
}

/// What the page says to a call, as `abyssPageCall` writes it: a first letter for what it is - `v`
/// a value, `w` a promise, `e` an error - then the value or the error's message.
#[cfg(any(target_arch = "wasm32", test))]
fn answer(said: &str) -> Answer {
    match said.split_at_checked(1) {
        Some(("v", value)) => {
            Answer::Value(if value.is_empty() { "null".to_owned() } else { value.to_owned() })
        }
        Some(("w", _)) => Answer::Waiting,
        Some(("e", why)) => Answer::Failed(why.to_owned()),
        _ => Answer::Failed(format!("the page answered a call with what is no answer: {said:?}")),
    }
}

#[cfg(target_arch = "wasm32")]
fn page_call(script: &str, function: &str, args: &str, call: u32) -> AbyssResult<Answer> {
    Ok(answer(&js::page_call(script, function, args, call)))
}

#[cfg(not(target_arch = "wasm32"))]
fn page_call(_: &str, _: &str, _: &str, _: u32) -> AbyssResult<Answer> {
    Err(AbyssError::NoPage)
}

/// A promise the page was given by a call settled: kept, with what it gave as JSON, or broken, with
/// why. Called by the page, between frames.
#[cfg_attr(target_arch = "wasm32", wasm_bindgen::prelude::wasm_bindgen(js_name = abyssPageSettled))]
pub fn page_settled(call: u32, ok: bool, text: String) {
    KEPT.with(|kept| kept.borrow_mut().settled.push_back(Settled { call, ok, text }));
}

/// The next call to the page that has settled, oldest first.
pub fn take_settled() -> Option<Settled> {
    KEPT.with(|kept| kept.borrow_mut().settled.pop_front())
}

/// The page calls the game's `[JSExport]` method `function` of `type_name` with `args`, a JSON
/// array: kept for the game's next frame, and numbered, the number the page is answered by.
#[cfg_attr(target_arch = "wasm32", wasm_bindgen::prelude::wasm_bindgen(js_name = abyssCallGame))]
pub fn call_game(type_name: String, function: String, args: String) -> u32 {
    KEPT.with(|kept| {
        let mut kept = kept.borrow_mut();
        kept.next = kept.next.wrapping_add(1).max(1);
        let call = kept.next;
        kept.calls.push_back(GameCall { call, type_name, function, args });
        call
    })
}

/// The next call from the page to one of the game's methods, oldest first.
pub fn take_call() -> Option<GameCall> {
    KEPT.with(|kept| kept.borrow_mut().calls.pop_front())
}

/// Answers the page's call `call` to one of the game's methods: what it gave as JSON, or, where not
/// `ok`, why it failed.
///
/// # Errors
///
/// [`crate::error::AbyssError::NoPage`] outside a browser.
pub fn resolve(call: u32, ok: bool, text: &str) -> AbyssResult<()> {
    game_settled(call, ok, text)
}

#[cfg(target_arch = "wasm32")]
fn game_settled(call: u32, ok: bool, text: &str) -> AbyssResult<()> {
    js::game_settled(call, ok, text);
    Ok(())
}

#[cfg(not(target_arch = "wasm32"))]
fn game_settled(_: u32, _: bool, _: &str) -> AbyssResult<()> {
    Err(AbyssError::NoPage)
}

#[cfg(target_arch = "wasm32")]
mod js {
    use wasm_bindgen::prelude::wasm_bindgen;

    #[wasm_bindgen]
    extern "C" {
        /// The page's way to call a function of the game's scripts; see the module's notes.
        #[wasm_bindgen(js_name = abyssPageCall)]
        pub fn page_call(script: &str, function: &str, args: &str, call: u32) -> String;

        /// The page's way to hear what one of the game's methods gave it.
        #[wasm_bindgen(js_name = abyssGameSettled)]
        pub fn game_settled(call: u32, ok: bool, text: &str);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// What the page writes for a value, a promise and an error is read as each, and anything else
    /// as a failure saying what it was.
    #[test]
    fn the_pages_answers_are_read() {
        assert_eq!(answer("v{\"coins\":500}"), Answer::Value("{\"coins\":500}".to_owned()));
        assert_eq!(answer("v"), Answer::Value("null".to_owned()));
        assert_eq!(answer("w"), Answer::Waiting);
        assert_eq!(answer("eno ads today"), Answer::Failed("no ads today".to_owned()));
        assert!(matches!(answer(""), Answer::Failed(why) if why.contains("no answer")));
    }

    /// Outside a browser there is no page to call or answer.
    #[test]
    fn there_is_no_page_outside_a_browser() {
        assert!(matches!(call("Ads", "showRewarded", "[]", 1), Err(AbyssError::NoPage)));
        assert!(matches!(resolve(1, true, "null"), Err(AbyssError::NoPage)));
    }

    /// What the page settles and asks of the game is kept in the order it came, each call numbered.
    #[test]
    fn what_the_page_says_is_kept_in_order() {
        page_settled(7, true, "\"completed\"".to_owned());
        page_settled(8, false, "closed".to_owned());
        assert_eq!(
            take_settled(),
            Some(Settled { call: 7, ok: true, text: "\"completed\"".to_owned() })
        );
        assert_eq!(take_settled(), Some(Settled { call: 8, ok: false, text: "closed".to_owned() }));
        assert_eq!(take_settled(), None);

        let first = call_game("Game".to_owned(), "pause".to_owned(), "[]".to_owned());
        let second = call_game("Wardrobe".to_owned(), "buy".to_owned(), "[\"tee\"]".to_owned());
        assert_ne!(first, second);
        assert_eq!(
            take_call().map(|taken| (taken.call, taken.function)),
            Some((first, "pause".to_owned()))
        );
        assert_eq!(
            take_call().map(|taken| (taken.call, taken.args)),
            Some((second, "[\"tee\"]".to_owned()))
        );
        assert_eq!(take_call(), None);
    }
}
