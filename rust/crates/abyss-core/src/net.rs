//! A game's network: a server, a player, or both at once - a host, which serves and plays - over
//! UDP (`abyss_net`).
//!
//! # Twice a frame
//!
//! The game's C# drives it, crossing into the engine twice a frame and never once a message:
//! [`Network::receive`] before the game's systems, which reads what arrived and hands back one
//! batch of it, and [`Network::send`] after them, which takes one batch of what the systems sent
//! and sends it. A message is bytes the C# frames itself; nothing here reads one.
//!
//! # A batch
//!
//! Each entry is a kind byte and what that kind carries, numbers little-endian, as the C# reads
//! them where it runs.
//!
//! What arrived ([`Network::receive`]):
//!
//! | Kind | Carries |
//! | --- | --- |
//! | [`TO_SERVER`] | the player it came from (`u64`), the message's length (`u32`), the message |
//! | [`TO_CLIENT`] | the message's length (`u32`), the message |
//! | [`JOINED`] | the player (`u64`), the account its connect token named (`u64`, 0 for none), and the length (`u32`) and bytes of the data the token carried |
//! | [`LEFT`] | the player (`u64`), why ([`reason`], `u8`) |
//! | [`CONNECTED`] | this player's own number (`u64`) |
//! | [`DISCONNECTED`] | why (`u8`) |
//! | [`SPAWN`] | the server's number for an entity (`u64`), its prefab (two `u64`s), where it is (three `f32`s) and how it is turned (four) |
//! | [`DESPAWN`] | the entity (`u64`) |
//! | [`SCENES_TOLD`] | the length of what follows (`u32`): how many scenes the server has loaded (`u32`), and each one's path inside the assets, its length (`u32`) and its UTF-8 |
//! | [`RELAY`] | what the relay a server hosts through is doing for it ([`relay_status`], `u8`), and the length (`u32`) of what it gave, none until it gave a game: the ASCII of the code its players join by, and the key that proves to the engine's lobbies the game is this host's (16 bytes) |
//!
//! What to send ([`Network::send`]):
//!
//! | Kind | Carries |
//! | --- | --- |
//! | [`TO_SERVER`] | the channel (`u8`), the length (`u32`), the message |
//! | [`TO_PLAYER`] | the player (`u64`), the channel, the length, the message |
//! | [`TO_ALL`] | the player left out (`u64`, 0 for none), the channel, the length, the message |
//!
//! # A host's own player
//!
//! A host is a server with a player of its own, the server's first number
//! ([`abyss_net::link::Server::reserve`]), whose messages never cross the network: what it sends
//! the server is had back as the server's at the next [`Network::receive`], and what the server
//! sends it as its own, a frame later, as from a player on the same machine.
//!
//! # Who may join
//!
//! Every connection is sealed ([`abyss_net::secure`]). A server given a key takes only players
//! with a connect token made with it ([`make_token`]), which the game's backend hands its players;
//! one with none takes anyone who plays the same protocol.
//!
//! # Through a relay
//!
//! A server may host through a relay as well ([`abyss_net::relay`]), the engine's own
//! ([`ENGINE_RELAY`]) unless the game names another: the relay gives it a code, told the C# as it
//! changes ([`RELAY`]), and a player joins its game by the code ([`Network::join_code`]), through
//! the relay, from wherever it plays. The players on its own network still join it at its address.
//! A game in a browser, which cannot listen, serves through a relay alone, on a WebSocket to it.
//!
//! # Inputs
//!
//! What a player does with its controls is set once a fixed step and written into the components
//! that hold it on the entities the player controls ([`inputs`]), whether or not the game plays
//! over a network: a game reads its controls the same way alone. A player numbers its steps as its
//! server does, ahead of it ([`clock`]), and sends each step's inputs on [`STEPS`]; the server
//! writes them into the entities that player owns at its own step of the same number.

use std::collections::HashMap;
use std::io;
use std::net::{SocketAddr, ToSocketAddrs};
use std::time::Duration;

use bevy_platform::time::Instant;
use bevy_time::{Fixed, Time, Virtual};

use abyss_net::link::{Client, ClientId, ClientStatus, LinkSetup, Server, ServerEvent};
use abyss_net::relay::{Code, HostKey, HostingStatus, Refusal};

/// The online project a game hosts through the engine's relay as: what its relay knows it by.
pub use abyss_net::relay::Project;
use abyss_net::udp::{Conditions, UdpClient, UdpServer};
use abyss_net::ws::{WsClient, WsServer};
use abyss_net::{
    Bytes, ChannelConfig, ConnectToken, ConnectionConfig, DefaultChannel, DisconnectReason, Key,
    MOST_TOKEN_DATA, NetworkInfo, SendType,
};
use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::query::With;
use bevy_ecs::resource::Resource;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_ecs::system::{Query, Res, ResMut};
use bevy_ecs::world::{Mut, World};

use crate::engine::Transform;
use crate::error::{AbyssError, AbyssResult};

/// A message to the server: what arrived from a player, or what a player sends.
pub const TO_SERVER: u8 = 1;
/// A message to this player, from the server.
pub const TO_CLIENT: u8 = 2;
/// A player joined the server.
pub const JOINED: u8 = 3;
/// A player left the server.
pub const LEFT: u8 = 4;
/// This player joined its server.
pub const CONNECTED: u8 = 5;
/// This player is no longer on its server.
pub const DISCONNECTED: u8 = 6;
/// A message from the server to one player.
pub const TO_PLAYER: u8 = 7;
/// A message from the server to every player but one, or all.
pub const TO_ALL: u8 = 8;

/// An entity a server copies to this player, to build as an instance of its prefab: see
/// [`replication`].
pub const SPAWN: u8 = 9;
/// An entity a server copied to this player that it despawned.
pub const DESPAWN: u8 = 10;
/// The scenes this player's server has loaded, which it is to have too: see [`replication`].
pub const SCENES_TOLD: u8 = 11;
/// What the relay a server hosts through is doing for it, and its code.
pub const RELAY: u8 = 12;

/// The channel what of replication must arrive in order crosses on, its own and reliable: see
/// [`replication`].
pub const REPLICATION: u8 = 4;

/// The channel a player's moves of the entities it owns cross to the server on, with the newest
/// snapshot it read, only the newest read: see [`replication`].
pub const OWNED: u8 = 5;

/// The channel a server's snapshots of what it copies cross to each player on, which may lose one
/// and reads only the newest: see [`replication`].
pub const STATE: u8 = 6;

/// The channel a player's inputs cross to its server on, each step's with the steps before it, and
/// the server's clock back to the player, which may lose one and reads only the newest: see
/// [`inputs`] and [`clock`].
pub const STEPS: u8 = 7;

/// How often a server tells a player of its clock where the player's inputs say nothing new of it,
/// as before the first: four times a second.
const CLOCK_EVERY: Duration = Duration::from_millis(250);

/// The port a game serves on and joins when it says none.
pub const DEFAULT_PORT: u16 = 7777;

/// The relay a server hosts through, and a player joins a code through, where the game names none:
/// the engine's own, over UDP.
pub const ENGINE_RELAY: &str = "abyssengine.net:7777";

/// The engine's own relay as a browser's player reaches it: a WebSocket over the site's TLS, as a
/// page served over https opens no other.
pub const ENGINE_RELAY_PAGE: &str = "wss://abyssengine.net/relay";

/// How long a connect token is, in bytes ([`make_token`]).
pub const TOKEN_BYTES: usize = abyss_net::TOKEN_BYTES;

/// The channels a message is sent on, as `abyss_net::DefaultChannel` numbers them.
const CHANNELS: [u8; 4] = [0, 1, 2, 3];

/// What the network is doing, as the C# reads it.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(u32)]
pub enum NetMode {
    /// Nothing: no server, no player.
    #[default]
    Off = 0,
    /// A server with no player of its own.
    Server = 1,
    /// A player of a server elsewhere.
    Client = 2,
    /// A server with a player of its own.
    Host = 3,
}

/// Why a connection ended, as one byte of a batch: `NetLeaveReason`'s number
/// (`dotnet/src/Abyss.Core/Network.cs`).
#[must_use]
pub fn reason(why: DisconnectReason) -> u8 {
    match why {
        DisconnectReason::DisconnectedByClient => 1,
        DisconnectReason::DisconnectedByServer => 2,
        DisconnectReason::TimedOut => 3,
        DisconnectReason::ServerFull => 4,
        DisconnectReason::OtherProtocol => 5,
        DisconnectReason::TokenRefused => 7,
        DisconnectReason::Unreachable => 8,
        DisconnectReason::NoSuchGame => 9,
        DisconnectReason::RelayBusy => 10,
        _ => 6,
    }
}

/// What a server's relay is doing for it, as one byte of a batch: `NetRelayStatus`'s number
/// (`dotnet/src/Abyss.Core/Network.cs`); 0 for a server that hosts through none.
#[must_use]
pub fn relay_status(status: Option<HostingStatus>) -> u8 {
    match status {
        None => 0,
        Some(HostingStatus::Opening) => 1,
        Some(HostingStatus::Open(_)) => 2,
        Some(HostingStatus::Refused(Refusal::OtherVersion)) => 6,
        Some(HostingStatus::Refused(Refusal::UnknownProject)) => 7,
        Some(HostingStatus::Refused(Refusal::OverAllowance)) => 8,
        Some(HostingStatus::Refused(_)) => 3,
        Some(HostingStatus::NoAnswer) => 4,
        Some(HostingStatus::Lost) => 5,
    }
}

/// The game's network, its batches kept between the frames that read them.
#[derive(Resource, Default)]
pub struct Network {
    role: Role,
    started: Option<Instant>,
    /// What [`receive`](Self::receive) last handed back, kept for the C# to read.
    received: Vec<u8>,
    /// What happened that the next [`receive`](Self::receive) tells, besides what the transport
    /// says: a host's own player joining.
    told: Vec<u8>,
    /// What a server copies to its players, and what a player keeps of it.
    replication: replication::Replication,
    /// The worse network it makes on purpose, kept across serving and joining.
    conditions: Conditions,
    /// Whether it serves this computer's players alone; see [`serve_here_only`](Self::serve_here_only).
    here_only: bool,
    /// The game's inputs.
    inputs: inputs::Inputs,
    /// A player's numbering of the steps it shares with its server.
    clock: clock::Clock,
    /// Seconds of a fixed step, as the world last said.
    fixed_step: f64,
    /// When a server last told each player of its clock, by the network's.
    clocks_told: HashMap<ClientId, Duration>,
    /// This copy's own number of the fixed step last begun: what a server's snapshots say they are
    /// of.
    step: u64,
    /// What a player predicts, and how it puts it right.
    prediction: prediction::Prediction,
    /// Where a server's entities were after each of its steps, for where each player saw them.
    rewind: rewind::Rewind,
    /// This copy's own number of the step being taken: the one last begun, or a replay's.
    taking: u64,
    /// How many of each prefab each player spawned ahead in the step being taken, by player and
    /// prefab: which of their spawns the next is ([`replication::ahead`]).
    spawned: HashMap<(u64, [u64; 2]), u32>,
    /// The stand-ins the last replay did not spawn again, as their bits, for the C# to despawn.
    unspawned: Vec<u64>,
}

#[derive(Default)]
enum Role {
    #[default]
    Off,
    Server {
        socket: Box<ServerSocket>,
        /// A host's own player.
        host: Option<ClientId>,
        /// What the host's own player sent the server, and what the server sent it.
        to_server: Vec<Bytes>,
        to_host: Vec<Bytes>,
        /// What of its relay's doing the C# has been told.
        relay_told: Option<HostingStatus>,
    },
    Client {
        socket: Box<ClientSocket>,
        /// What of its status the C# has been told.
        told: ClientStatus,
    },
}

/// A player's socket: UDP, or a WebSocket - a browser's always, as a page has no UDP, and a desktop
/// player's where the address it joins says `ws://`.
enum ClientSocket {
    Udp(UdpClient),
    Web(WsClient),
}

impl ClientSocket {
    fn client(&mut self) -> &mut Client {
        match self {
            Self::Udp(udp) => udp.client(),
            Self::Web(web) => web.client(),
        }
    }

    fn read(&mut self, now: Duration) -> io::Result<()> {
        match self {
            Self::Udp(udp) => udp.read(now),
            Self::Web(web) => web.read(now),
        }
    }

    fn write(&mut self, now: Duration) {
        match self {
            Self::Udp(udp) => udp.write(now),
            Self::Web(web) => web.write(now),
        }
    }

    fn simulate(&mut self, conditions: Conditions) {
        match self {
            Self::Udp(udp) => udp.simulate(conditions),
            Self::Web(web) => web.simulate(conditions),
        }
    }

    fn leave_relay(&mut self) {
        match self {
            Self::Udp(udp) => udp.leave_relay(),
            Self::Web(web) => web.leave_relay(),
        }
    }
}

/// A server's socket: UDP, with WebSockets and a relay beside it; or a WebSocket to the relay it
/// hosts through alone - a browser's always, as a page has no UDP and cannot listen.
enum ServerSocket {
    Udp(UdpServer),
    Web(WsServer),
}

impl ServerSocket {
    fn server(&mut self) -> &mut Server {
        match self {
            Self::Udp(udp) => udp.server(),
            Self::Web(web) => web.server(),
        }
    }

    fn read(&mut self, now: Duration) -> io::Result<()> {
        match self {
            Self::Udp(udp) => udp.read(now),
            Self::Web(web) => web.read(now),
        }
    }

    fn write(&mut self, now: Duration) {
        match self {
            Self::Udp(udp) => udp.write(now),
            Self::Web(web) => web.write(now),
        }
    }

    fn simulate(&mut self, conditions: Conditions) {
        match self {
            Self::Udp(udp) => udp.simulate(conditions),
            Self::Web(web) => web.simulate(conditions),
        }
    }

    fn leave_relay(&mut self) {
        match self {
            Self::Udp(udp) => udp.leave_relay(),
            Self::Web(web) => web.leave_relay(),
        }
    }

    fn relaying(&self) -> Option<HostingStatus> {
        match self {
            Self::Udp(udp) => udp.relaying(),
            Self::Web(web) => web.relaying(),
        }
    }

    fn relay_key(&self) -> Option<HostKey> {
        match self {
            Self::Udp(udp) => udp.relay_key(),
            Self::Web(web) => web.relay_key(),
        }
    }

    /// The port it listens on; 0 for one through a relay alone, which listens on none.
    fn port(&self) -> u16 {
        match self {
            Self::Udp(udp) => udp.local_addr().map_or(0, |address| address.port()),
            Self::Web(_) => 0,
        }
    }
}

/// How a player reaches a server or a relay, or a server its relay: over UDP at its address, or over
/// a WebSocket.
enum Way {
    Udp(SocketAddr),
    Web(String),
}

impl Way {
    /// The way to `address`: a WebSocket where [`websocket_url`] says so, UDP to the machine it
    /// names otherwise.
    fn to(address: &str) -> AbyssResult<Self> {
        match websocket_url(address) {
            Some(url) => Ok(Self::Web(url)),
            None => resolved(address).map(Self::Udp),
        }
    }
}

impl std::fmt::Display for Way {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            Self::Udp(address) => write!(f, "{address}"),
            Self::Web(url) => f.write_str(url),
        }
    }
}

/// The connect token of `bytes`, where there are any.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for bytes that are no connect token.
fn token_of(bytes: Option<&[u8]>) -> AbyssResult<Option<ConnectToken>> {
    bytes
        .map(|bytes| {
            ConnectToken::read(bytes)
                .ok_or_else(|| AbyssError::InvalidChoice("that is not a connect token".to_owned()))
        })
        .transpose()
}

/// A player of `setup`, with `token` where it has one, its attempt and secret drawn from `random`.
fn client_of(setup: LinkSetup, token: Option<ConnectToken>, random: &[u8; 32]) -> Client {
    match token {
        Some(token) => Client::with_token(setup, token, random, Duration::ZERO),
        None => Client::new(setup, random, Duration::ZERO),
    }
}

/// The dice of a player's worse network, rolled from the last of the random bytes it was given.
fn seed(random: &[u8; 32]) -> u64 {
    u64::from_le_bytes(random[24..].try_into().unwrap_or_default())
}

impl Network {
    /// What it is doing.
    #[must_use]
    pub fn mode(&self) -> NetMode {
        match &self.role {
            Role::Off => NetMode::Off,
            Role::Server { host: None, .. } => NetMode::Server,
            Role::Server { host: Some(_), .. } => NetMode::Host,
            Role::Client { .. } => NetMode::Client,
        }
    }

    /// This player's own number: a host's, or a player's once its server took it; 0 for none.
    #[must_use]
    pub fn player(&mut self) -> ClientId {
        match &mut self.role {
            Role::Server { host: Some(host), .. } => *host,
            Role::Client { socket, .. } => match socket.client().status() {
                ClientStatus::Connected(id) => id,
                _ => 0,
            },
            _ => 0,
        }
    }

    /// The port a server listens on: the one the system picked where it was asked for any; 0 for a
    /// player, and for a server through a relay alone, which listens on none.
    #[must_use]
    pub fn port(&self) -> u16 {
        match &self.role {
            Role::Server { socket, .. } => socket.port(),
            _ => 0,
        }
    }

    /// What a server's relay is doing for it, as [`relay_status`] numbers it: asking from the
    /// moment it serves through one, so a game reading it then is not told it hosts through none;
    /// 0 for a player and a server through no relay.
    #[must_use]
    pub fn relay(&self) -> u8 {
        relay_status(match &self.role {
            Role::Server { socket, .. } => socket.relaying(),
            _ => None,
        })
    }

    /// How many players a server has, a host's own among them; 0 for a player.
    #[must_use]
    pub fn player_count(&mut self) -> u32 {
        match &mut self.role {
            Role::Server { socket, host, .. } => {
                socket.server().client_count() as u32 + u32::from(host.is_some())
            }
            _ => 0,
        }
    }

    /// Serves on `port` of every network - of this computer alone where
    /// [`serve_here_only`](Self::serve_here_only) said so - for up to `max_players`, its own among them where it
    /// `hosts`, taking players of `protocol` alone, and only those with a connect token made with
    /// `key` where it has one; through the relay at `relay` too where it names one, the engine's own
    /// ([`ENGINE_RELAY`], [`ENGINE_RELAY_PAGE`] in a browser) for an empty one, as a game of
    /// `project` (which the engine's relay carries only for an online project it knows); its secrets
    /// drawn from `random`, which the caller drew from the platform. Whatever it did before is
    /// stopped first.
    ///
    /// Through a relay reached over a WebSocket - one whose address says `ws://` or `wss://` - it
    /// serves through the relay alone, on no port. A game in a browser, which has no UDP and cannot
    /// listen, always does, through the engine's own relay where it names none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Network`] where the port is taken, the system will not give a socket, or the
    /// relay's address names no machine; [`AbyssError::InvalidChoice`] for no room for a player.
    #[allow(clippy::too_many_arguments)]
    pub fn serve(
        &mut self,
        port: u16,
        max_players: u32,
        protocol: u64,
        hosts: bool,
        key: Option<Key>,
        relay: Option<&str>,
        project: Project,
        random: &[u8; 32],
    ) -> AbyssResult<()> {
        if max_players == 0 {
            return Err(AbyssError::InvalidChoice(
                "a server has room for one player at least".to_owned(),
            ));
        }
        // A page cannot listen: a game in a browser serves through a relay whatever it asked.
        let relay = relay.or(cfg!(target_arch = "wasm32").then_some(""));
        let relay = match relay.map(str::trim) {
            Some(relay) => {
                let relay = if relay.is_empty() { engine_relay() } else { relay };
                // A server's UDP socket is on IPv4, so it reaches a relay there.
                let way = match websocket_url(relay) {
                    Some(url) => Way::Web(url),
                    None => Way::Udp(resolved_ipv4(relay)?),
                };
                Some((relay.to_owned(), way))
            }
            None => None,
        };
        // A host's own player takes one of the places.
        let remote = max_players - u32::from(hosts);
        self.stop();

        let setup = LinkSetup { protocol, connection: connection(), ..LinkSetup::default() };
        let mut server = Server::new(setup, remote as usize, key, random, Duration::ZERO);
        let host = hosts.then(|| server.reserve());
        let mut socket = match relay {
            Some((name, Way::Web(url))) => {
                let web =
                    WsServer::host_through(&url, server, project, Duration::ZERO, seed(random))
                        .map_err(|why| {
                            AbyssError::Network(format!("cannot reach the relay at {name}: {why}"))
                        })?;
                bevy_log::info!("hosting through the relay at {name}");
                ServerSocket::Web(web)
            }
            relay => ServerSocket::Udp(self.bind_udp(port, server, relay, project)?),
        };
        socket.simulate(self.conditions);
        let port = socket.port();

        self.started = Some(Instant::now());
        self.role = Role::Server {
            socket: Box::new(socket),
            host,
            to_server: Vec::new(),
            to_host: Vec::new(),
            relay_told: None,
        };
        let on = if port == 0 { String::new() } else { format!(" on port {port}") };
        if let Some(host) = host {
            joined(&mut self.told, host, 0, &[]);
            self.told.push(CONNECTED);
            self.told.extend_from_slice(&host.to_le_bytes());
            bevy_log::info!("hosting{on}, as player {host}");
        } else {
            bevy_log::info!("serving{on}");
        }
        Ok(())
    }

    /// `server` on a UDP socket at `port` of every network, or of this computer alone where
    /// [`serve_here_only`](Self::serve_here_only) said so; with WebSockets on the TCP port of the
    /// same number, and through `relay` too where it is one over UDP.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Network`] where the port is taken, or the system will not give a socket.
    fn bind_udp(
        &self,
        port: u16,
        server: Server,
        relay: Option<(String, Way)>,
        project: Project,
    ) -> AbyssResult<UdpServer> {
        let address =
            SocketAddr::from((if self.here_only { [127, 0, 0, 1] } else { [0, 0, 0, 0] }, port));
        let mut udp = UdpServer::bind(address, server)
            .map_err(|why| AbyssError::Network(format!("cannot serve on port {port}: {why}")))?;
        let port = udp.local_addr().map_or(port, |address| address.port());
        // A browser's players join over WebSockets, on the TCP port of the same number.
        #[cfg(not(target_arch = "wasm32"))]
        match udp.listen_websockets() {
            Ok(at) if at.port() == port => {}
            Ok(at) => bevy_log::warn!(
                "TCP port {port} is taken, so a browser's players join on port {}",
                at.port()
            ),
            Err(why) => bevy_log::warn!(
                "no WebSockets are listened for, so a browser's players cannot join: {why}"
            ),
        }
        if let Some((name, Way::Udp(at))) = relay {
            udp.host_through(at, project, Duration::ZERO);
            bevy_log::info!("hosting through the relay at {name}");
        }
        Ok(udp)
    }

    /// Joins the server at `address` - `play.example.com:7777`, `192.168.1.20`, the port
    /// [`DEFAULT_PORT`] where it names none - as a player of `protocol`, with the connect `token`
    /// the game's backend made where it has one; its attempt and secret drawn from `random`, which
    /// the caller drew from the platform. Over UDP, or over a WebSocket where the address says
    /// `ws://` or `wss://`, and always in a browser ([`websocket_url`]). Whatever it did before is
    /// stopped first.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Network`] where the address names no machine, or the system will not give a
    /// socket; [`AbyssError::InvalidChoice`] for a token that is no connect token.
    pub fn join(
        &mut self,
        address: &str,
        protocol: u64,
        token: Option<&[u8]>,
        random: &[u8; 32],
    ) -> AbyssResult<()> {
        let token = token_of(token)?;
        let way = Way::to(address)?;
        self.stop();

        let setup = LinkSetup { protocol, connection: connection(), ..LinkSetup::default() };
        let client = client_of(setup, token, random);
        let cannot = |why: io::Error| AbyssError::Network(format!("cannot join {address}: {why}"));
        let socket = match &way {
            Way::Web(url) => {
                ClientSocket::Web(WsClient::connect(url, client, seed(random)).map_err(cannot)?)
            }
            Way::Udp(server) => {
                ClientSocket::Udp(UdpClient::connect(*server, client).map_err(cannot)?)
            }
        };
        self.play(socket);
        bevy_log::info!("joining {way}");
        Ok(())
    }

    /// Joins the game of `code` - six letters and digits, as its server's relay gave it - through
    /// the relay at `relay`, the engine's own ([`ENGINE_RELAY`], [`ENGINE_RELAY_PAGE`] in a browser)
    /// for none, as a player of `protocol`, with the connect `token` the game's backend made where it
    /// has one; its attempt and secret drawn from `random`. Over UDP, or over a WebSocket where the
    /// relay's address says `ws://` or `wss://`, and always in a browser. Whatever it did before is
    /// stopped first.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for what is no code, or a token that is no connect token;
    /// [`AbyssError::Network`] where the relay's address names no machine, or the system will not
    /// give a socket.
    pub fn join_code(
        &mut self,
        code: &str,
        relay: Option<&str>,
        protocol: u64,
        token: Option<&[u8]>,
        random: &[u8; 32],
    ) -> AbyssResult<()> {
        let token = token_of(token)?;
        let Some(parsed) = Code::parse(code) else {
            return Err(AbyssError::InvalidChoice(format!(
                "{code:?} is no code: a code is six letters and digits"
            )));
        };
        let relay = relay.map(str::trim).filter(|relay| !relay.is_empty());
        let relay = relay.unwrap_or(engine_relay());
        let way = Way::to(relay)?;
        self.stop();

        let setup = LinkSetup { protocol, connection: connection(), ..LinkSetup::default() };
        let client = client_of(setup, token, random);
        let cannot = |why: io::Error| {
            AbyssError::Network(format!("cannot reach the relay at {relay}: {why}"))
        };
        let socket = match &way {
            Way::Web(url) => ClientSocket::Web(
                WsClient::join_code(url, parsed, client, seed(random)).map_err(cannot)?,
            ),
            Way::Udp(at) => {
                ClientSocket::Udp(UdpClient::join_code(*at, parsed, client).map_err(cannot)?)
            }
        };
        self.play(socket);
        bevy_log::info!("joining the game {parsed} through the relay at {way}");
        Ok(())
    }

    /// Plays on `socket`, as a player whose server has not answered yet.
    fn play(&mut self, mut socket: ClientSocket) {
        socket.simulate(self.conditions);
        self.started = Some(Instant::now());
        self.role = Role::Client { socket: Box::new(socket), told: ClientStatus::Connecting };
    }

    /// Stops: a server lets every player go and a player leaves, each telling the other side, and
    /// a relay either goes through.
    pub fn stop(&mut self) {
        let now = self.now();
        match std::mem::take(&mut self.role) {
            Role::Off => {}
            Role::Server { mut socket, .. } => {
                // Its goodbyes said at once, not held as a worse network would.
                socket.simulate(Conditions::default());
                socket.server().disconnect_all();
                socket.write(now);
                socket.leave_relay();
                bevy_log::info!("stopped serving");
            }
            Role::Client { mut socket, .. } => {
                socket.simulate(Conditions::default());
                socket.client().disconnect();
                socket.write(now);
                socket.leave_relay();
                bevy_log::info!("left the server");
            }
        }
        self.told.clear();
        self.received.clear();
        self.replication.end();
        self.end_steps();
    }

    /// Forgets the steps shared with the other side: their inputs, a player's clock and what it
    /// predicted.
    fn end_steps(&mut self) {
        self.inputs.end();
        self.clock = clock::Clock::default();
        self.clocks_told.clear();
        self.prediction.end();
        self.rewind.end();
    }

    /// Lets `player` go, telling it so; nothing for a player the server does not have, or a host's
    /// own.
    pub fn kick(&mut self, player: ClientId) {
        if let Role::Server { socket, .. } = &mut self.role {
            socket.server().disconnect(player);
        }
    }

    /// How a connection is doing: a server's to `player`, or a player's to its server, whatever
    /// `player` is. None where there is no such connection: a player the server does not have, or a
    /// host's own, whose messages never cross the network.
    #[must_use]
    pub fn stats(&mut self, player: ClientId) -> Option<NetworkInfo> {
        match &mut self.role {
            Role::Off => None,
            Role::Server { socket, .. } => socket.server().network_info(player),
            Role::Client { socket, .. } => Some(socket.client().network_info()),
        }
    }

    /// Reads what arrived since the last frame, and hands it back as one batch (see the module's
    /// notes), kept until the next call.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Network`] where the socket can no longer be read; the network is stopped then.
    pub fn receive(&mut self) -> AbyssResult<&[u8]> {
        let now = self.now();
        self.received.clear();
        self.received.append(&mut self.told);

        let read = match &mut self.role {
            Role::Off => Ok(()),
            Role::Server { socket, host, to_server, to_host, relay_told } => {
                let read = socket.read(now);
                let relaying = socket.relaying();
                if relaying != *relay_told {
                    let given = match (relaying, socket.relay_key()) {
                        (Some(HostingStatus::Open(code)), Some(key)) => {
                            [code.as_str().as_bytes(), &key.0].concat()
                        }
                        _ => Vec::new(),
                    };
                    self.received.push(RELAY);
                    self.received.push(relay_status(relaying));
                    self.received.extend_from_slice(&(given.len() as u32).to_le_bytes());
                    self.received.extend_from_slice(&given);
                    *relay_told = relaying;
                }
                let server = socket.server();
                while let Some(event) = server.take_event() {
                    match event {
                        ServerEvent::Connected(player) => {
                            let account = server.account(player).unwrap_or_default();
                            let data = server.token_data(player).unwrap_or_default();
                            joined(&mut self.received, player, account, data);
                        }
                        ServerEvent::Disconnected(player, why) => {
                            self.received.push(LEFT);
                            self.received.extend_from_slice(&player.to_le_bytes());
                            self.received.push(reason(why));
                            self.inputs.left(player);
                            self.clocks_told.remove(&player);
                        }
                    }
                }
                let players: Vec<ClientId> = server.clients().collect();
                for player in players {
                    for channel in CHANNELS {
                        while let Some(message) = server.receive_message(player, channel) {
                            entry(&mut self.received, TO_SERVER, Some(player), &message);
                        }
                    }
                    while let Some(message) = server.receive_message(player, OWNED) {
                        self.replication.moves_arrived(player, message);
                    }
                    while let Some(message) = server.receive_message(player, STEPS) {
                        self.inputs.arrived(player, &message);
                    }
                }
                if let Some(host) = *host {
                    for message in to_server.drain(..) {
                        entry(&mut self.received, TO_SERVER, Some(host), &message);
                    }
                    for message in to_host.drain(..) {
                        entry(&mut self.received, TO_CLIENT, None, &message);
                    }
                }
                read
            }
            Role::Client { socket, told } => {
                let read = socket.read(now);
                let client = socket.client();
                for channel in CHANNELS {
                    while let Some(message) = client.receive_message(channel) {
                        entry(&mut self.received, TO_CLIENT, None, &message);
                    }
                }
                while let Some(message) = client.receive_message(REPLICATION) {
                    self.replication.arrived(message);
                }
                while let Some(message) = client.receive_message(STATE) {
                    self.replication.snapshot_arrived(message);
                }
                let round_trip = client.network_info().rtt;
                // Before the first step, a project's own is not known yet: its default till then.
                let step = if self.fixed_step > 0.0 {
                    self.fixed_step
                } else {
                    crate::time::TimeSettings::default().fixed_step
                };
                while let Some(message) = client.receive_message(STEPS) {
                    if let Some((server, measured, numbering, margin)) = clock_of(&message) {
                        self.clock.told(server, measured, numbering, margin, round_trip, step);
                    }
                }
                let status = client.status();
                if status != *told {
                    match status {
                        ClientStatus::Connected(player) => {
                            self.received.push(CONNECTED);
                            self.received.extend_from_slice(&player.to_le_bytes());
                        }
                        ClientStatus::Disconnected(why) => {
                            self.received.push(DISCONNECTED);
                            self.received.push(reason(why));
                            self.replication.end();
                            self.inputs.end();
                            self.clock = clock::Clock::default();
                            self.prediction.end();
                        }
                        ClientStatus::Connecting => {}
                    }
                    *told = status;
                }
                read
            }
        };

        if let Err(why) = read {
            self.stop();
            return Err(AbyssError::Network(format!("the network can no longer be read: {why}")));
        }
        Ok(&self.received)
    }

    /// Sends one batch of what the game sent this frame (see the module's notes), and what the
    /// connections have to say besides. What makes no sense for what it is doing - a player
    /// sending to another player - is dropped.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a batch cut short or of a kind it does not know, sending
    /// nothing of what followed.
    pub fn send(&mut self, batch: &[u8]) -> AbyssResult<()> {
        let now = self.now();
        let mut reader = Reader(batch);
        let result = loop {
            let Some(kind) = reader.byte() else {
                break Ok(());
            };
            let target = match kind {
                TO_SERVER => None,
                TO_PLAYER | TO_ALL => match reader.number() {
                    Some(player) => Some(player),
                    None => break Err(cut_short()),
                },
                other => {
                    break Err(AbyssError::InvalidChoice(format!(
                        "a network batch has no entry of kind {other}"
                    )));
                }
            };
            let (Some(channel), Some(message)) = (reader.byte(), reader.message()) else {
                break Err(cut_short());
            };
            if !CHANNELS.contains(&channel) {
                break Err(AbyssError::InvalidChoice(format!(
                    "a message is sent on channel 0 to 3, not {channel}"
                )));
            }
            let message = Bytes::copy_from_slice(message);

            match (&mut self.role, kind) {
                (Role::Server { socket, host, to_server, to_host, .. }, _) => {
                    match (kind, target) {
                        (TO_SERVER, _) if host.is_some() => to_server.push(message),
                        (TO_PLAYER, Some(player)) if Some(player) == *host => to_host.push(message),
                        (TO_PLAYER, Some(player)) => socket.server().send(player, channel, message),
                        (TO_ALL, Some(except)) => {
                            if host.is_some() && *host != Some(except) {
                                to_host.push(message.clone());
                            }
                            let except = (except != 0).then_some(except);
                            socket.server().broadcast(channel, message, except);
                        }
                        _ => {}
                    }
                }
                (Role::Client { socket, .. }, TO_SERVER) => socket.client().send(channel, message),
                _ => {}
            }
        };

        self.steps_out(now);
        match &mut self.role {
            Role::Server { socket, .. } => socket.write(now),
            Role::Client { socket, .. } => socket.write(now),
            Role::Off => {}
        }
        result
    }

    /// What crosses of the shared steps: a player's newest inputs to its server, and a server's
    /// clock to each player whose inputs said something new of it, and to every other one
    /// [`CLOCK_EVERY`]; nothing for a game with no inputs.
    fn steps_out(&mut self, now: Duration) {
        match &mut self.role {
            Role::Client { socket, .. } => {
                if let Some(datagram) = self.inputs.steps_out() {
                    socket.client().send(STEPS, Bytes::from(datagram));
                }
            }
            Role::Server { socket, host, .. } if self.inputs.any() && self.inputs.step() > 0 => {
                let server = socket.server();
                let players: Vec<ClientId> =
                    server.clients().filter(|player| Some(*player) != *host).collect();
                for player in players {
                    let measured = self.inputs.margin(player);
                    let told = self.clocks_told.get(&player);
                    if measured.is_none() && told.is_some_and(|told| now < *told + CLOCK_EVERY) {
                        continue;
                    }
                    let (step, numbering, margin) = measured.unwrap_or_default();
                    let mut said = Vec::with_capacity(21);
                    said.extend_from_slice(&self.inputs.step().to_le_bytes());
                    said.extend_from_slice(&step.to_le_bytes());
                    said.push(numbering);
                    let margin = margin.clamp(i64::from(i32::MIN), i64::from(i32::MAX)) as i32;
                    said.extend_from_slice(&margin.to_le_bytes());
                    server.send(player, STEPS, Bytes::from(said));
                    self.clocks_told.insert(player, now);
                }
            }
            _ => {}
        }
    }

    /// Makes the network worse than it is, on purpose: each datagram this side sends held for
    /// `conditions.delay` and a share of them lost, now and whenever it serves or joins; the default
    /// for the network as it is.
    pub fn simulate(&mut self, conditions: Conditions) {
        self.conditions = conditions;
        match &mut self.role {
            Role::Server { socket, .. } => socket.simulate(conditions),
            Role::Client { socket, .. } => socket.simulate(conditions),
            Role::Off => {}
        }
    }

    /// The worse network it makes on purpose; the default for none.
    #[must_use]
    pub fn conditions(&self) -> Conditions {
        self.conditions
    }

    /// Serves on this computer's own address alone from the next time it serves, where
    /// `here_only`, so only players on this computer join: what the engine's own tests serve on,
    /// as a firewall asks nothing of a server no other computer reaches. Every network otherwise.
    pub fn serve_here_only(&mut self, here_only: bool) {
        self.here_only = here_only;
    }

    /// Copies `component` of each [`Networked`](replication::Networked) entity from a server to its
    /// players, under `key`, the same in every copy of the game, each field naming an entity at the
    /// byte offsets `entities` crossing as that entity: to every player, or where `prediction_only`
    /// to the player that predicts the entity alone; see [`replication`] and [`prediction`].
    pub fn replicate(
        &mut self,
        world: &World,
        component: ComponentId,
        key: u64,
        entities: Vec<usize>,
        prediction_only: bool,
    ) {
        self.replication.copy(world, component, key, entities, prediction_only);
    }

    /// Makes `component` an input under `key`, the same in every copy of the game, its fields
    /// naming an entity at the byte offsets `entities` crossing as that entity; or with a `key` of
    /// 0, no longer. See [`inputs`].
    ///
    /// # Errors
    ///
    /// As [`inputs::Inputs::kind`].
    pub fn input_kind(
        &mut self,
        world: &mut World,
        component: ComponentId,
        key: u64,
        entities: Vec<usize>,
    ) -> AbyssResult<()> {
        self.inputs.kind(world, component, key, entities)
    }

    /// Commits this copy's fixed step `step`'s inputs, which `batch` holds, into the entities
    /// this player controls, and on a server each player's of the same step into the entities that
    /// player owns; a player keeps them to send its server, under the step's shared number once
    /// its clock has one. See [`inputs`].
    ///
    /// # Errors
    ///
    /// As [`inputs::Inputs::commit`].
    pub fn commit_inputs(&mut self, world: &mut World, step: u64, batch: &[u8]) -> AbyssResult<()> {
        let me = self.player();
        self.fixed_step = world.get_resource::<crate::time::TimeSettings>().map_or_else(
            || crate::time::TimeSettings::default().fixed_step,
            |time| time.fixed_step,
        );
        let shared = match self.role {
            Role::Client { .. } => self.clock.step(step),
            _ => Some(step),
        };
        let replication = &self.replication;
        let named = |id: u64| replication.entity_of(id);
        self.inputs.commit(world, shared.unwrap_or(0), me, batch, named)?;
        if let (Role::Client { .. }, Some(shared)) = (&self.role, shared) {
            let lag = self.replication.shown().map(|shown| shared as f64 - shown);
            self.inputs.keep(world, shared, self.clock.numbering(), lag, batch);
            self.prediction.inputs(shared, step, batch);
        }
        Ok(())
    }

    /// Begins this copy's fixed step `step`, before its input systems: what a server's snapshots
    /// say they are of. On a player with a correction due, the server's values are written into the
    /// copies it predicts, and the steps to run their predicted systems again for are returned, by
    /// this copy's own numbers: the first, and how many. None elsewhere. See [`prediction`].
    pub fn step_begin(&mut self, world: &mut World, step: u64) -> (u64, u64) {
        self.step = step;
        self.begin_taking(step);
        if !matches!(self.role, Role::Client { .. }) {
            return (0, 0);
        }
        self.clock.step(step);
        let now = self.now();
        let predicted = self.replication.predicted(world);
        let due = self.prediction.take_due(now);
        if due.is_some() {
            self.prediction.note_shown(world, predicted.iter().map(|&(_, entity)| entity));
        }
        let Some(due) = due else {
            return (0, 0);
        };
        for &(id, entity) in &predicted {
            if let Some(heard) = self.replication.heard_of(id).cloned() {
                self.replication.restore(world, entity, &heard);
            }
        }
        let replay = self.prediction.replay(due);
        if replay.1 == 0 {
            self.prediction.settle(world);
        } else if let Some(from) = self.prediction.shared_of(replay.0) {
            self.replication.park(world, from);
        }
        replay
    }

    /// Begins taking this copy's step `step`, or a replay's of it: no prefab spawned ahead in it yet.
    fn begin_taking(&mut self, step: u64) {
        self.taking = step;
        self.spawned.clear();
    }

    /// Writes the inputs this copy's step `step` was taken with into the copies it predicts, as a
    /// replay takes the step again.
    pub fn replay_inputs(&mut self, world: &mut World, step: u64) {
        self.begin_taking(step);
        let Some(batch) = self.prediction.inputs_of(step).map(<[u8]>::to_vec) else {
            return;
        };
        let entities: Vec<Entity> =
            self.replication.predicted(world).into_iter().map(|(_, entity)| entity).collect();
        self.inputs.replay(world, &batch, &entities);
    }

    /// Ends this copy's fixed step `step`, after its fixed systems, or a replay's of it: a player
    /// keeps what each copy it predicts is now, and a server each entity a player predicts, which
    /// it sends as the step left it.
    pub fn step_taken(&mut self, world: &mut World, step: u64) {
        if matches!(self.role, Role::Server { .. }) {
            self.replication.keep_stepped(world);
            // A player says what its screen showed only with its inputs: with none, nothing asks.
            if self.inputs.any() {
                let replication = &self.replication;
                self.rewind.keep(world, step, self.fixed_step, |id| replication.sent_of(id));
            }
            return;
        }
        if !matches!(self.role, Role::Client { .. }) {
            return;
        }
        self.replication.unpark(world);
        let states: Vec<(u64, replication::Values)> = self
            .replication
            .predicted(world)
            .into_iter()
            .map(|(id, entity)| (id, self.replication.state_of(world, entity)))
            .collect();
        if self.prediction.replaying() {
            self.prediction.kept_again(step, states);
            return;
        }
        if let Some(shared) = self.prediction.shared_of(step).or_else(|| self.clock.step(step)) {
            self.prediction.keep(shared, step, states);
        }
    }

    /// Where `player`'s screen showed a server's entities as the player set its inputs for the step
    /// last begun: each it did not move itself that was elsewhere then, and each under it, as
    /// [`rewind`] says. Empty elsewhere than on a server, for a host's own player, and for one that
    /// saw everything where it is; kept until the next call.
    pub fn seen_by(&mut self, world: &World, player: ClientId) -> &[u8] {
        let lag = match &self.role {
            Role::Server { host, .. } if *host != Some(player) => self.inputs.lag(player),
            _ => None,
        };
        self.rewind.seen_by(world, player, self.inputs.step(), lag, self.fixed_step)
    }

    /// Checks where players saw a server's entities no further back than `seconds`, kept across
    /// serving and joining; see [`rewind`].
    pub fn set_rewind_limit(&mut self, seconds: f64) {
        self.rewind.set_limit(seconds);
    }

    /// How far back, in seconds, a server checks where players saw its entities.
    #[must_use]
    pub fn rewind_limit(&self) -> f64 {
        self.rewind.limit()
    }

    /// Ends a replay: each copy put right drawn where it was, sliding to where it is; and the
    /// stand-ins spawned in the steps it ran again that it did not spawn again, as their bits, for
    /// the C# to despawn ([`replication::ahead`]), kept until the next call.
    pub fn replay_end(&mut self, world: &mut World) -> &[u64] {
        self.begin_taking(self.step);
        let unspawned = self.replication.unspawned();
        for &entity in &unspawned {
            self.prediction.forget_shown(entity);
        }
        self.prediction.settle(world);
        self.unspawned = unspawned.into_iter().map(Entity::to_bits).collect();
        &self.unspawned
    }

    /// What a predicted system's spawn of an instance of `prefab`, by its identity's halves, for the
    /// player `owner` does in this copy of the game, in the step being taken; see
    /// [`replication::ahead`]. A prefab of no identity is no networked one, and spawned ahead nowhere.
    pub fn spawn(&mut self, prefab: [u64; 2], owner: u64) -> replication::ahead::Spawn {
        use replication::ahead::Spawn;
        let networked = prefab != [0, 0] && owner != 0;
        match self.role {
            Role::Off => Spawn::Make,
            Role::Server { .. } => {
                if networked {
                    let made = replication::Made { step: self.step, nth: self.nth(owner, prefab) };
                    self.replication.spawn_marked(owner, prefab, made);
                }
                Spawn::Make
            }
            Role::Client { .. } => {
                let shared = self.prediction.shared_of(self.taking);
                let me = self.player();
                let (Some(step), true) = (shared, networked && owner == me) else {
                    return Spawn::Nothing;
                };
                let made = replication::Made { step, nth: self.nth(owner, prefab) };
                self.replication.spawn_ahead(prefab, made).map_or(Spawn::Make, Spawn::Again)
            }
        }
    }

    /// Which of `owner`'s spawns of `prefab` in the step being taken the next is, counted.
    fn nth(&mut self, owner: u64, prefab: [u64; 2]) -> u32 {
        let count = self.spawned.entry((owner, prefab)).or_default();
        *count += 1;
        *count - 1
    }

    /// The entity the C# made for the last spawn [`spawn`](Self::spawn) said to make.
    pub fn spawn_made(&mut self, entity: Entity) {
        let server = matches!(self.role, Role::Server { .. });
        self.replication.spawn_made(entity, server);
    }

    /// How many times a second this player's game put right the copies it predicts, over the last
    /// second: none for one that predicts none, or plays alone.
    pub fn corrections(&mut self) -> u32 {
        let now = self.now();
        self.prediction.corrections(now)
    }

    /// A player's numbering of the steps it shares with its server.
    #[must_use]
    pub fn clock(&self) -> &clock::Clock {
        &self.clock
    }

    /// The game's inputs, and what was last committed of them.
    #[must_use]
    pub fn inputs(&self) -> &inputs::Inputs {
        &self.inputs
    }

    /// A server's replication: what changed of its copied entities sent to its players, and
    /// everything to those that joined since; at most [`replication::RATE`] times a second, and
    /// nothing elsewhere. Sent with the next [`send`](Self::send).
    pub fn replicate_out(&mut self, world: &mut World) {
        let now = self.now();
        if let Role::Client { socket, .. } = &mut self.role {
            if self.replication.due(now) {
                let moved = self.replication.moved(world, now);
                if !moved.is_empty() {
                    socket.client().send(OWNED, moved);
                }
            }
            return;
        }
        let Role::Server { socket, host, .. } = &mut self.role else {
            return;
        };
        if !self.replication.due(now) {
            return;
        }
        let (gathered, told) = self.replication.gather(world, now, self.step);
        let server = socket.server();
        let connected: Vec<ClientId> =
            server.clients().filter(|player| Some(*player) != *host).collect();
        let (have, joined) = self.replication.audience(&connected);
        if !told.is_empty() {
            let told = Bytes::from(told);
            for player in have {
                server.send(player, REPLICATION, told.clone());
            }
        }
        let welcome = self.replication.welcome();
        if !welcome.is_empty() {
            let welcome = Bytes::from(welcome);
            for player in joined {
                server.send(player, REPLICATION, welcome.clone());
            }
        }
        for player in connected {
            let snapshot = self.replication.snapshot(player, &gathered);
            if !snapshot.is_empty() {
                server.send(player, STATE, snapshot);
            }
        }
    }

    /// A player's replication: what its server copied written into `world`, and the entities to
    /// build and despawn told the C# with what [`receive`](Self::receive) read.
    pub fn replicate_in(&mut self, world: &mut World) {
        match self.role {
            Role::Client { .. } => {
                let (now, me) = (self.now(), self.player());
                self.replication.read(world, &mut self.received, now, me);
                // What was kept of a stand-in is kept of the copy it became, checked as it is.
                for (number, id) in self.replication.take_adopted() {
                    self.prediction.rename(number, id);
                }
                if let Some(server) = self.replication.heard() {
                    let predicted: Vec<u64> =
                        self.replication.predicted(world).into_iter().map(|(id, _)| id).collect();
                    let unchecked = self.replication.prediction_only();
                    let replication = &self.replication;
                    let heard = |id| replication.heard_of(id);
                    self.prediction.check(server, &predicted, heard, &unchecked);
                }
            }
            Role::Server { .. } => {
                let now = self.now();
                self.replication.take_moves(world, now);
            }
            Role::Off => {}
        }
    }

    /// The entity a player made for the server's entity `id` (see [`SPAWN`]): what the server
    /// copied of it is written on it as it is built.
    pub fn bind(&mut self, world: &mut World, id: u64, entity: Entity) {
        self.replication.bind(world, id, entity);
    }

    /// An instance just built, `entity`: where it was spawned ahead, its owner's at once, and
    /// marked on a server or a stand-in on a player; see [`replication::ahead`].
    pub fn instance_built(&mut self, world: &mut World, entity: Entity) {
        self.replication.built(world, entity);
    }

    /// Gives a server's `entity` to `owner`, a player's number, as its [`Networked`](replication::Networked)
    /// says: as the server next compares, or once the entity is built.
    pub fn own(&mut self, entity: Entity, owner: u64) {
        self.replication.own(entity, owner);
    }

    /// The network's clock: how long since it started.
    fn now(&self) -> Duration {
        self.started.map_or(Duration::ZERO, |started| started.elapsed())
    }
}

impl Drop for Network {
    fn drop(&mut self) {
        self.stop();
    }
}

/// The channels a connection has: the game's messages', as [`DefaultChannel`] numbers them,
/// [`REPLICATION`], [`OWNED`], [`STATE`] and [`STEPS`].
fn connection() -> ConnectionConfig {
    let mut channels = DefaultChannel::config();
    channels.push(ChannelConfig {
        channel_id: REPLICATION,
        max_memory_usage_bytes: 5 * 1024 * 1024,
        send_type: SendType::ReliableOrdered { resend_time: Duration::from_millis(300) },
    });
    channels.push(ChannelConfig {
        channel_id: OWNED,
        max_memory_usage_bytes: 5 * 1024 * 1024,
        send_type: SendType::UnreliableSequenced,
    });
    channels.push(ChannelConfig {
        channel_id: STATE,
        max_memory_usage_bytes: 5 * 1024 * 1024,
        send_type: SendType::UnreliableSequenced,
    });
    channels.push(ChannelConfig {
        channel_id: STEPS,
        max_memory_usage_bytes: 1024 * 1024,
        send_type: SendType::UnreliableSequenced,
    });
    ConnectionConfig {
        server_channels_config: channels.clone(),
        client_channels_config: channels,
        ..ConnectionConfig::default()
    }
}

/// The WebSocket a player joins `address` over, where it joins over one: an address that says
/// `ws://` or `wss://` as it is; and in a browser, which has no UDP, any other at its port,
/// [`DEFAULT_PORT`] where it names none, over `wss://` on a page served over TLS, which may open
/// no other, and `ws://` elsewhere. None for one joined over UDP.
fn websocket_url(address: &str) -> Option<String> {
    let address = address.trim();
    if address.starts_with("ws://") || address.starts_with("wss://") {
        return Some(address.to_owned());
    }
    #[cfg(target_arch = "wasm32")]
    {
        let scheme = if crate::web::page_is_secure() { "wss" } else { "ws" };
        let at = if has_port(address) {
            address.to_owned()
        } else {
            format!("{address}:{DEFAULT_PORT}")
        };
        Some(format!("{scheme}://{at}"))
    }
    #[cfg(not(target_arch = "wasm32"))]
    None
}

/// The engine's own relay as this platform reaches it: over a WebSocket in a browser, over UDP
/// elsewhere.
fn engine_relay() -> &'static str {
    if cfg!(target_arch = "wasm32") { ENGINE_RELAY_PAGE } else { ENGINE_RELAY }
}

/// `address` as the first machine it names, a numbered one, or one its name finds: the port
/// [`DEFAULT_PORT`] where it says none.
fn resolved(address: &str) -> AbyssResult<SocketAddr> {
    found(address)?
        .next()
        .ok_or_else(|| AbyssError::Network(format!("{} names no machine", address.trim())))
}

/// `address` as the first machine on IPv4 it names, as [`resolved`] reads it: what a server's
/// socket, on IPv4, reaches.
fn resolved_ipv4(address: &str) -> AbyssResult<SocketAddr> {
    found(address)?
        .find(SocketAddr::is_ipv4)
        .ok_or_else(|| AbyssError::Network(format!("{} names no IPv4 machine", address.trim())))
}

/// The machines `address` names, as [`resolved`] reads it.
fn found(address: &str) -> AbyssResult<std::vec::IntoIter<SocketAddr>> {
    let address = address.trim();
    let with_port = if address.parse::<SocketAddr>().is_ok() || has_port(address) {
        address.to_owned()
    } else if address.contains(':') && !address.starts_with('[') {
        format!("[{address}]:{DEFAULT_PORT}")
    } else {
        format!("{address}:{DEFAULT_PORT}")
    };
    with_port
        .to_socket_addrs()
        .map_err(|why| AbyssError::Network(format!("{address} names no machine: {why}")))
}

/// Whether `address` ends in a port of its own: `name:7777`, `[::1]:7777`.
fn has_port(address: &str) -> bool {
    let Some((before, port)) = address.rsplit_once(':') else {
        return false;
    };
    port.parse::<u16>().is_ok() && (before.ends_with(']') || !before.contains(':'))
}

fn entry(batch: &mut Vec<u8>, kind: u8, from: Option<ClientId>, message: &[u8]) {
    batch.push(kind);
    if let Some(from) = from {
        batch.extend_from_slice(&from.to_le_bytes());
    }
    batch.extend_from_slice(&(message.len() as u32).to_le_bytes());
    batch.extend_from_slice(message);
}

fn cut_short() -> AbyssError {
    AbyssError::InvalidChoice("a network batch ends inside an entry".to_owned())
}

/// What a server said of its clock ([`clock`]): its last step, the step it measured a margin of
/// (0 for none), the numbering that step was of, and the margin; none for what is not that.
fn clock_of(said: &[u8]) -> Option<(u64, u64, u8, i64)> {
    let mut reader = Reader(said);
    let (server, measured) = (reader.number()?, reader.number()?);
    let (numbering, margin) = (reader.byte()?, reader.word()?);
    Some((server, measured, numbering, i64::from(margin as i32)))
}

/// Runs a player's fixed clock as fast as its [`clock::Clock`] says - up to a twentieth faster or
/// slower than the game's - by moving the time it has gathered toward its next step on by that
/// much of the frame's: its steps kept ahead of its server's by as much as they should be, the
/// game's own clock untouched.
fn nudge_fixed_clock(
    network: Option<Res<Network>>,
    game: Option<Res<Time<Virtual>>>,
    fixed: Option<ResMut<Time<Fixed>>>,
) {
    let (Some(network), Some(game), Some(mut fixed)) = (network, game, fixed) else {
        return;
    };
    let rate = network.clock.rate();
    let by = game.delta().mul_f64(rate.abs());
    if rate > 0.0 {
        fixed.accumulate_overstep(by);
    } else if rate < 0.0 {
        fixed.discard_overstep(by);
    }
}

/// Whether `world` plays as a player of a server elsewhere: where a predicted system sees only the
/// copies the player predicts ([`prediction`]).
pub(crate) fn predicts_only(world: &World) -> bool {
    world.get_resource::<Network>().is_some_and(|network| network.mode() == NetMode::Client)
}

/// Nudges a player's fixed clock each frame, before its steps are taken: see [`clock`]. And draws
/// the copies it predicts that were put right eased, as Transforms are propagated, and no longer
/// once they were: see [`prediction`].
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_transform::TransformSystems;
    app.add_systems(
        bevy_app::RunFixedMainLoop,
        nudge_fixed_clock.in_set(bevy_app::RunFixedMainLoopSystems::BeforeFixedMainLoop),
    );
    // After what else moves what is drawn - the clips, the tweens and the Spline Followers - and
    // before where everything is is worked out from it.
    let draw = draw_eased
        .after(crate::animation::AnimatorsSettled)
        .after(crate::tween::advance)
        .after(crate::spline::follow)
        .before(TransformSystems::Propagate);
    // And after the interface is styled, which ends what moves it, and before a document following
    // a point in the world reads where its copy is drawn.
    #[cfg(feature = "ui")]
    let draw = draw.after(crate::ui::canvas::settle_styled).before(crate::ui::follow::follow);
    app.add_systems(bevy_app::PostUpdate, (draw, undraw_eased.after(TransformSystems::Propagate)));
}

/// Draws each copy a player predicts that was put right where its easing says now.
fn draw_eased(network: Option<ResMut<Network>>, mut transforms: Query<&mut Transform>) {
    if let Some(mut network) = network {
        let now = network.now();
        network.prediction.draw(&mut transforms, now);
    }
}

/// Puts each copy drawn eased back where it is, once its Transform was propagated.
fn undraw_eased(
    network: Option<ResMut<Network>>,
    mut transforms: Query<&mut Transform>,
    predicted: Query<(), With<replication::Predicting>>,
) {
    if let Some(mut network) = network {
        network.prediction.undraw(&mut transforms, |entity| predicted.contains(entity));
    }
}

/// A [`JOINED`] entry: `player`, the `account` its token named, and the `data` it carried.
fn joined(batch: &mut Vec<u8>, player: ClientId, account: u64, data: &[u8]) {
    batch.push(JOINED);
    batch.extend_from_slice(&player.to_le_bytes());
    batch.extend_from_slice(&account.to_le_bytes());
    batch.extend_from_slice(&(data.len() as u32).to_le_bytes());
    batch.extend_from_slice(data);
}

/// A connect token for a server with `key`, letting in the player whose `account` the game's
/// backend names, carrying `data` of the backend's own to the server, good until `expires` (seconds
/// since 1970 began, UTC); its secrets drawn from `random`, which the caller drew from the platform.
/// See `abyss_net::token`.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for a key not 32 bytes long, or more data than a token carries.
pub fn make_token(
    key: &[u8],
    account: u64,
    data: &[u8],
    expires: u64,
    random: &[u8; 32],
) -> AbyssResult<Vec<u8>> {
    let key: Key = key.try_into().map_err(|_| {
        AbyssError::InvalidChoice(format!("a key is 32 bytes long, not {}", key.len()))
    })?;
    abyss_net::make_token(&key, account, data, expires, random).ok_or_else(|| {
        AbyssError::InvalidChoice(format!(
            "a token carries {MOST_TOKEN_DATA} bytes of data at most, not {}",
            data.len()
        ))
    })
}

/// A batch, read from the front.
struct Reader<'a>(&'a [u8]);

impl<'a> Reader<'a> {
    fn byte(&mut self) -> Option<u8> {
        let (&first, rest) = self.0.split_first()?;
        self.0 = rest;
        Some(first)
    }

    fn word(&mut self) -> Option<u32> {
        let (bytes, rest) = self.0.split_first_chunk::<4>()?;
        self.0 = rest;
        Some(u32::from_le_bytes(*bytes))
    }

    fn number(&mut self) -> Option<u64> {
        let (bytes, rest) = self.0.split_first_chunk::<8>()?;
        self.0 = rest;
        Some(u64::from_le_bytes(*bytes))
    }

    fn message(&mut self) -> Option<&'a [u8]> {
        let (length, rest) = self.0.split_first_chunk::<4>()?;
        let length = u32::from_le_bytes(*length) as usize;
        let message = rest.get(..length)?;
        self.0 = &rest[length..];
        Some(message)
    }
}

impl crate::world::AbyssWorld {
    /// The world's network, made as it is first asked for.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn network(&mut self) -> AbyssResult<bevy_ecs::change_detection::Mut<'_, Network>> {
        Ok(self.try_bevy_world_mut()?.get_resource_or_init::<Network>())
    }

    /// Runs `work` on the world's network and the world beside it, for what the network writes
    /// into the world: replication.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn with_network<T>(
        &mut self,
        work: impl FnOnce(&mut Network, &mut World) -> T,
    ) -> AbyssResult<T> {
        let world = self.try_bevy_world_mut()?;
        world.init_resource::<Network>();
        Ok(world.resource_scope(|world, mut network: Mut<Network>| work(&mut network, world)))
    }

    /// Reads what arrived, as [`Network::receive`] does, and what a server copied into the world
    /// ([`Network::replicate_in`]): the batch, kept until the next call.
    ///
    /// # Errors
    ///
    /// As [`Network::receive`].
    pub fn net_receive(&mut self) -> AbyssResult<&[u8]> {
        self.with_network(|network, world| {
            network.receive()?;
            network.replicate_in(world);
            Ok::<(), AbyssError>(())
        })??;
        Ok(&self.try_bevy_world()?.resource::<Network>().received)
    }

    /// Sends one batch, as [`Network::send`] does, after what a server copies of the world
    /// ([`Network::replicate_out`]).
    ///
    /// # Errors
    ///
    /// As [`Network::send`].
    pub fn net_send(&mut self, batch: &[u8]) -> AbyssResult<()> {
        self.with_network(|network, world| {
            network.replicate_out(world);
            network.send(batch)
        })?
    }

    /// Marks `entity`, just built as an instance of the prefab `prefab` (its identity's two halves),
    /// as one a server copies, where it is [`Networked`](replication::Networked) and the prefab is
    /// known.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn instance_built(&mut self, entity: u64, prefab: [u64; 2]) -> AbyssResult<()> {
        let entity = crate::world::entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        if prefab != [0, 0]
            && let Ok(mut found) = world.get_entity_mut(entity)
            && found.contains::<replication::Networked>()
        {
            found.insert(replication::NetPrefab(prefab));
        }
        // Only a world with a network spawns ahead: one that never asked for it is not given one.
        if world.contains_resource::<Network>() {
            world.resource_scope(|world, mut network: Mut<Network>| {
                network.instance_built(world, entity);
            });
        }
        Ok(())
    }

    /// What a predicted system's spawn of an instance of `prefab` for the player `owner` does here;
    /// see [`Network::spawn`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_spawn(
        &mut self,
        prefab: [u64; 2],
        owner: u64,
    ) -> AbyssResult<replication::ahead::Spawn> {
        self.with_network(|network, _| network.spawn(prefab, owner))
    }

    /// The entity the C# made for the last spawn [`net_spawn`](Self::net_spawn) said to make; see
    /// [`Network::spawn_made`].
    ///
    /// # Errors
    ///
    /// As [`net_bind`](Self::net_bind).
    pub fn net_spawn_made(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = crate::world::entity_of(entity)?;
        self.with_network(|network, _| network.spawn_made(entity))
    }

    /// Copies the component numbered `component` from a server to its players, under `key`, its
    /// fields naming an entity at the byte offsets `entities`, to the player that predicts an entity
    /// alone where `prediction_only`; see [`Network::replicate`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_replicate(
        &mut self,
        component: u32,
        key: u64,
        entities: &[u32],
        prediction_only: bool,
    ) -> AbyssResult<()> {
        let entities = entities.iter().map(|&at| at as usize).collect();
        let component = ComponentId::new(component as usize);
        self.with_network(|network, world| {
            network.replicate(world, component, key, entities, prediction_only);
        })
    }

    /// The entity a player made for the server's entity `id`; see [`Network::bind`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_bind(&mut self, id: u64, entity: u64) -> AbyssResult<()> {
        let entity = crate::world::entity_of(entity)?;
        self.with_network(|network, world| network.bind(world, id, entity))
    }

    /// Makes the network worse than it is, on purpose: each datagram sent held `delay` seconds and
    /// a `loss` share of them, 0 to 1, lost; see [`Network::simulate`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a delay outside 0 to 10 seconds or a loss outside 0 to 1, and
    /// as [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_simulate(&mut self, delay: f32, loss: f32) -> AbyssResult<()> {
        if !(0.0..=10.0).contains(&delay) || !(0.0..=1.0).contains(&loss) {
            return Err(AbyssError::InvalidChoice(format!(
                "a worse network holds what it sends 0 to 10 seconds and loses 0 to all of it, not {delay} s and {loss}"
            )));
        }
        let conditions = Conditions { delay: Duration::from_secs_f32(delay), loss };
        self.with_network(|network, _| network.simulate(conditions))
    }

    /// Makes the component numbered `component` an input under `key`, its fields naming an
    /// entity at the byte offsets `entities`, or with a `key` of 0 no longer; see
    /// [`Network::input_kind`].
    ///
    /// # Errors
    ///
    /// As [`Network::input_kind`] and [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_input_kind(
        &mut self,
        component: u32,
        key: u64,
        entities: &[u32],
    ) -> AbyssResult<()> {
        let entities = entities.iter().map(|&at| at as usize).collect();
        self.with_network(|network, world| {
            network.input_kind(world, ComponentId::new(component as usize), key, entities)
        })?
    }

    /// Commits fixed step `step`'s inputs, which `batch` holds; see [`Network::commit_inputs`].
    ///
    /// # Errors
    ///
    /// As [`Network::commit_inputs`] and [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_commit_inputs(&mut self, step: u64, batch: &[u8]) -> AbyssResult<()> {
        self.with_network(|network, world| network.commit_inputs(world, step, batch))?
    }

    /// Begins fixed step `step`, and gives the steps a replay runs again; see
    /// [`Network::step_begin`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_step_begin(&mut self, step: u64) -> AbyssResult<(u64, u64)> {
        self.with_network(|network, world| network.step_begin(world, step))
    }

    /// Writes the inputs of step `step` into the copies predicted, for a replay; see
    /// [`Network::replay_inputs`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_replay_inputs(&mut self, step: u64) -> AbyssResult<()> {
        self.with_network(|network, world| network.replay_inputs(world, step))
    }

    /// Ends fixed step `step`, or a replay's of it; see [`Network::step_taken`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_step_taken(&mut self, step: u64) -> AbyssResult<()> {
        self.with_network(|network, world| network.step_taken(world, step))
    }

    /// Ends a replay, and gives the stand-ins it did not spawn again, as their bits; see
    /// [`Network::replay_end`]. Kept until the next call.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_replay_end(&mut self) -> AbyssResult<&[u64]> {
        self.with_network(|network, world| {
            network.replay_end(world);
        })?;
        Ok(&self.try_bevy_world()?.resource::<Network>().unspawned)
    }

    /// Where the player `player` saw the server's entities as it set its inputs for the step last
    /// begun; see [`Network::seen_by`]. Kept until the next call.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_seen_by(&mut self, player: u64) -> AbyssResult<&[u8]> {
        let world = self.try_bevy_world_mut()?;
        world.init_resource::<Network>();
        world.resource_scope(|world, mut network: Mut<Network>| {
            network.seen_by(world, player);
        });
        Ok(self.try_bevy_world()?.resource::<Network>().rewind.answer())
    }

    /// Checks where players saw the server's entities no further back than `seconds`, 0 to
    /// [`rewind::MOST_LIMIT`]; see [`Network::set_rewind_limit`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for a number of seconds outside that, and as
    /// [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn net_rewind_limit(&mut self, seconds: f32) -> AbyssResult<()> {
        if !(0.0..=rewind::MOST_LIMIT as f32).contains(&seconds) {
            return Err(AbyssError::InvalidChoice(format!(
                "a server checks where players saw its entities 0 to {} seconds back, not {seconds}",
                rewind::MOST_LIMIT
            )));
        }
        self.with_network(|network, _| network.set_rewind_limit(f64::from(seconds)))
    }

    /// Gives a server's `entity` to the player `owner`; see [`Network::own`].
    ///
    /// # Errors
    ///
    /// As [`net_bind`](Self::net_bind).
    pub fn net_own(&mut self, entity: u64, owner: u64) -> AbyssResult<()> {
        let entity = crate::world::entity_of(entity)?;
        self.with_network(|network, _| network.own(entity, owner))
    }
}

pub mod clock;
pub mod inputs;
pub mod prediction;
pub mod replication;
pub mod rewind;

#[cfg(test)]
mod tests;
