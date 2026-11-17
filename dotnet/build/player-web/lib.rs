//! A built game for the web: the engine's player, with the game's own Rust linked in when it has
//! some. Written by a build from `dotnet/build/player-web/lib.rs`; see `abyss-player`.

// `game` is there only for a game with a crate of its own.
#![allow(unexpected_cfgs)]

// Named, so it is linked: nothing calls into it, and its plugins are in lists the linker assembles.
#[cfg(feature = "game")]
use game as _;

// What the page calls to start the game, and everything the game's C# calls.
pub use abyss_player::start;
