//! A built game's `main`.
//!
//! # Rust owns `main`
//!
//! A game is played in an editor with its C# loaded by .NET, and built into one executable that
//! starts in Rust. The game's C# is compiled ahead of time into a static library and linked in
//! beside the engine, so nothing needs a .NET runtime installed, and nothing is compiled while the
//! game runs — which a console or a phone does not allow. And what starts a program on a phone or a
//! console is native code the platform calls, which Bevy and winit already answer in Rust.
//!
//! So `main` is here: [`run`] hands the command line to the game's C#, through the one function
//! the engine's source generator writes into every game, `abyss_game_main`, and the engine's player
//! takes over from there — the window, the game's pack, its components and plugins, its first
//! scene. The C# calls back into the engine's entry points; in a build those calls are straight
//! calls within the one executable (.NET's `DirectPInvoke`), to the functions [`abyss_ffi`] exports.
//!
//! # The crate a build makes
//!
//! A build writes a crate of its own (from `dotnet/build/player`): this one, the game's crate if it
//! has Rust plugins — added as `game`, whatever its package is called — and a `main` naming both:
//!
//! ```ignore
//! #![windows_subsystem = "windows"]
//! #[cfg(feature = "game")]
//! use game as _;
//! fn main() -> std::process::ExitCode { abyss_player::run() }
//! ```
//!
//! Naming the game's crate is what links it at all: nothing calls into it, and its plugins are in
//! lists the linker assembles (see `abyss_core::game`), which a crate not linked has no part in.
//! Named, rustc keeps everything it marked to be kept, the lists' entries among them.
//!
//! # In a browser
//!
//! A game built for the web is one WebAssembly module, which a page loads and calls [`start`] in:
//! the game's C#, compiled ahead of time to WebAssembly against WASI's C library, is linked into it
//! with the engine as it is into an executable, and the page answers WASI's calls (see
//! `abyss_core::web`). The build writes a crate of its own for it (from `dotnet/build/player-web`),
//! naming this one and the game's crate as an executable's does.
//!
//! # On Android
//!
//! A game for Android is one library its activity loads, `libmain.so`, which plays the game from
//! its `android_main` as an executable does from `main`; see `android`. The build writes a crate for
//! it (from `dotnet/build/player-android`) naming this one and the game's crate.

use std::ffi::{CString, c_char};
use std::process::ExitCode;

// So the engine's entry points are in the executable, for the game's C# to call.
use abyss_ffi as _;

#[cfg(target_os = "android")]
mod android;

unsafe extern "C" {
    /// The game's C#: the entry the engine's source generator writes into a game, which starts
    /// the engine's player with the command line it is given, and returns what the game exits
    /// with.
    fn abyss_game_main(argc: i32, argv: *const *const c_char) -> i32;
}

/// Says what icon the executable carries, an image file's bytes linked into it, on a platform whose
/// executables carry none of their own — Linux — for the game's window to show; before [`run`].
/// Windows carries it as a resource, and a Mac in the application's bundle.
pub fn carry_icon(image: &'static [u8]) {
    abyss_core::window::carry_icon(image);
}

/// Plays the game: hands the command line to its C#, and exits with what it returns.
pub fn run() -> ExitCode {
    attach_console();

    // Each argument as UTF-8, as the C# reads it; one that is not text is made text, and one with a
    // zero in it, which no command line can carry anyway, is passed as nothing.
    let arguments: Vec<CString> = std::env::args_os()
        .map(|argument| CString::new(argument.to_string_lossy().into_owned()).unwrap_or_default())
        .collect();
    let pointers: Vec<*const c_char> = arguments.iter().map(|argument| argument.as_ptr()).collect();

    // SAFETY: the game's entry takes the count and the array of that many null-terminated strings,
    // all of which outlive the call.
    let code = unsafe { abyss_game_main(pointers.len() as i32, pointers.as_ptr()) };
    ExitCode::from(u8::try_from(code).unwrap_or(1))
}

/// Plays the game in a browser: its C# plays its pack, `/game.abypack` on the page's disk, and
/// returns as its frame loop has started on the page's frames, which go on calling it; zero, or what
/// the game exited with where it could not start.
///
/// The constructors of everything linked in run first — the .NET runtime's, and those that gather
/// the engine's plugins into their lists — as a module has no `main` of the C library's to run
/// them; and a panic is said in the page's console, where nobody would read it otherwise.
#[cfg(target_arch = "wasm32")]
#[wasm_bindgen::prelude::wasm_bindgen]
pub fn start() -> i32 {
    unsafe extern "C" {
        fn __wasm_call_ctors();
    }

    #[wasm_bindgen::prelude::wasm_bindgen]
    extern "C" {
        #[wasm_bindgen(js_namespace = console, js_name = error)]
        fn console_error(text: &str);
    }

    std::panic::set_hook(Box::new(|info| console_error(&format!("panic: {info}"))));
    // SAFETY: called once, as the page starts the game, before anything linked in runs.
    unsafe { __wasm_call_ctors() };

    let arguments: Vec<CString> = ["/game", "--pack", "/game.abypack"]
        .iter()
        .map(|argument| CString::new(*argument).expect("no zero in it"))
        .collect();
    let pointers: Vec<*const c_char> = arguments.iter().map(|argument| argument.as_ptr()).collect();

    // SAFETY: as in `run`.
    unsafe { abyss_game_main(pointers.len() as i32, pointers.as_ptr()) }
}

/// What .NET's native half names a failed lookup of a network address by (`pal_errno.c`), which
/// WASI's first C library, with no sockets, does not have: a game in a browser looks none up.
#[cfg(target_arch = "wasm32")]
#[unsafe(no_mangle)]
pub extern "C" fn gai_strerror(_code: i32) -> *const c_char {
    c"no address is looked up in a browser".as_ptr()
}

/// A built game is a window, not a console program, so what it logs has nowhere to go — unless it
/// was started from a terminal, whose console it writes to then, as a console program would.
#[cfg(windows)]
fn attach_console() {
    unsafe extern "system" {
        fn AttachConsole(process: u32) -> i32;
    }

    // `ATTACH_PARENT_PROCESS`: the console of whatever started the game, if it has one.
    const PARENT: u32 = u32::MAX;

    // SAFETY: a plain call; it fails, harmlessly, where there is no console to attach to.
    unsafe {
        AttachConsole(PARENT);
    }
}

#[cfg(not(windows))]
fn attach_console() {}
