//! A built game for Android: the engine's player, whose `android_main` the game's activity calls,
//! with the game's own Rust linked in when it has some. Written by a build from
//! `dotnet/build/player-android/lib.rs`; see `abyss-player`.

// `game` is there only for a game with a crate of its own.
#![allow(unexpected_cfgs)]

// Named, so it is linked: nothing calls into it, and its plugins are in lists the linker assembles.
#[cfg(feature = "game")]
use game as _;

// The player, its android_main, and everything the game's C# calls.
use abyss_player as _;
