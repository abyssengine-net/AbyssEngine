//! A built game's `main`: the engine's player, with the game's own Rust linked in when it has some.
//! Written by a build from `dotnet/build/player/main.rs`; see `abyss-player`.

#![windows_subsystem = "windows"]
// `game` is there only for a game with a crate of its own.
#![allow(unexpected_cfgs)]

// Named, so it is linked: nothing calls into it, and its plugins are in lists the linker assembles.
#[cfg(feature = "game")]
use game as _;

fn main() -> std::process::ExitCode {
    // On Linux the game's icon, linked in, as an executable there carries none otherwise: the image
    // the build gave it, which `build.rs` names.
    #[cfg(abyss_icon)]
    abyss_player::carry_icon(include_bytes!(env!("ABYSS_ICON")));

    abyss_player::run()
}
