//! The engine's networking: connections between a game's server and its players, and messages on
//! channels between them.
//!
//! # Layers
//!
//! - **Channels** ([`ChannelConfig`], [`SendType`]): messages sent reliably and in order, reliably
//!   in any order, or not reliably at all, packed into packets, resent until acknowledged, and a
//!   message too large for one packet split and put back together. Per connection, in
//!   [`Connection`]. renet's (2.0.1, MIT OR Apache-2.0; see CREDITS.md), copied in to be reshaped.
//! - **Peers** ([`link`]): who is connected to whom. A player asks the server to join, giving the
//!   game's protocol; the server answers, keeps each player's [`Connection`], and drops one that
//!   has said nothing for a while. Sans-IO: it is handed the datagrams that arrived and the time,
//!   and hands back the datagrams to send, so it runs the same over any transport.
//! - **Sealing** ([`secure`], [`token`]): each connection's datagrams encrypted and signed with keys
//!   of its own, agreed by X25519 with a server open to anyone, or from the connect token a game's
//!   backend made for a server that takes only the players it lets in.
//! - **Transports** ([`udp`], [`ws`]): a socket under a peer, moving its datagrams: UDP, and
//!   WebSockets for a browser's players, which a server listens for beside its UDP socket.
//! - **Relays** ([`relay`]): a server hosting through a relay, which gives it a code its players
//!   join by, for players who cannot reach the server itself, and for a host in a browser, which
//!   cannot listen: what a relay reads, a host's and a player's side of it, and the relay's own.
//!
//! Time is the caller's: a [`std::time::Duration`] since whatever it counts from, handed to every
//! call that needs one, so a test runs any clock it likes.

mod channel;
mod connection;
mod error;
mod packet;
mod stats;

pub mod bits;
pub mod link;
pub mod relay;
pub mod secure;
pub mod token;
pub mod udp;
pub mod ws;

pub use bytes::Bytes;
pub use channel::{ChannelConfig, DefaultChannel, SendType};
pub use connection::{Connection, ConnectionConfig, ConnectionStatus, NetworkInfo};
pub use error::{ChannelError, DisconnectReason};
pub use secure::Key;
pub use token::{ConnectToken, MOST_TOKEN_DATA, TOKEN_BYTES, make_token};
pub use udp::Conditions;
