//! Who is connected to whom: a game's server and its players, over datagrams.
//!
//! # A datagram
//!
//! Two bytes that say it is the engine's, [`MAGIC`], then what it is, then what that carries:
//!
//! | Kind | Sent by | Carries |
//! | --- | --- | --- |
//! | [`REQUEST`] | a player, until answered | the game's protocol, the player's nonce |
//! | [`ACCEPTED`] | the server | the nonce, the player's id |
//! | [`DENIED`] | the server | the nonce, why |
//! | [`PAYLOAD`] | either | one of the connection's packets ([`Connection`]) |
//! | [`KEEP_ALIVE`] | either, when it has sent nothing for a while | nothing |
//! | [`DISCONNECT`] | either, a few times over | nothing |
//!
//! The nonce is a player's own random number for one attempt to join: an answer is to that attempt,
//! and a request from an address the server already has a player at, with another nonce, is the
//! same machine starting again, so the old player is let go.
//!
//! # Not yet
//!
//! Nothing is encrypted, and a server takes whoever asks with its protocol: what a game on a LAN,
//! or one testing, plays with. Connect tokens a backend signs, and encryption, come before games
//! play over the internet.
//!
//! [`Connection`]: crate::Connection

use std::collections::{HashMap, VecDeque};
use std::net::SocketAddr;
use std::time::Duration;

use bytes::Bytes;

use crate::{Connection, ConnectionConfig, DisconnectReason, NetworkInfo};

/// A player, by the server's number for it: never 0, never given twice by one server.
pub type ClientId = u64;

/// What every datagram of the engine's begins with, so a stray one is dropped at a glance.
pub const MAGIC: [u8; 2] = *b"AB";

/// A player asks to join.
pub const REQUEST: u8 = 1;
/// The server takes the player.
pub const ACCEPTED: u8 = 2;
/// The server refuses the player.
pub const DENIED: u8 = 3;
/// One of a connection's packets.
pub const PAYLOAD: u8 = 4;
/// Still there, with nothing to say.
pub const KEEP_ALIVE: u8 = 5;
/// Leaving.
pub const DISCONNECT: u8 = 6;

/// Why a server refused a player, as [`DENIED`] carries it.
const DENIED_FULL: u8 = 1;
const DENIED_PROTOCOL: u8 = 2;

/// How many times a leaving side says so, as a datagram may be lost and nothing answers this one.
const DISCONNECT_REPEATS: usize = 3;

/// The bytes before what a datagram carries.
const HEADER: usize = MAGIC.len() + 1;

/// What one side of a connection is set up with: the same on the server and its players but for the
/// channels, which each side reads the other's way round.
#[derive(Debug, Clone)]
pub struct LinkSetup {
    /// The game's protocol: a number its build makes of the messages it sends, so a player of
    /// another version is refused rather than misread.
    pub protocol: u64,
    /// The channels and how many bytes a frame may send.
    pub connection: ConnectionConfig,
    /// How long the other side may say nothing before it is taken as gone.
    pub timeout: Duration,
    /// How long a side may send nothing before it says it is still there.
    pub keep_alive: Duration,
}

impl Default for LinkSetup {
    fn default() -> Self {
        Self {
            protocol: 0,
            connection: ConnectionConfig::default(),
            timeout: Duration::from_secs(10),
            keep_alive: Duration::from_millis(500),
        }
    }
}

/// What happened to a server's players.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ServerEvent {
    /// A player joined.
    Connected(ClientId),
    /// A player left, or was let go.
    Disconnected(ClientId, DisconnectReason),
}

/// One player, as the server keeps it.
#[derive(Debug)]
struct Peer {
    id: ClientId,
    nonce: u64,
    connection: Connection,
    last_received: Duration,
    last_sent: Duration,
}

/// A game's server: the players at their addresses, each with its [`Connection`].
#[derive(Debug)]
pub struct Server {
    setup: LinkSetup,
    max_clients: usize,
    peers: HashMap<SocketAddr, Peer>,
    addresses: HashMap<ClientId, SocketAddr>,
    next_id: ClientId,
    now: Duration,
    events: VecDeque<ServerEvent>,
    outgoing: Vec<(SocketAddr, Vec<u8>)>,
}

impl Server {
    /// A server for up to `max_clients` players, its clock at `now`.
    pub fn new(setup: LinkSetup, max_clients: usize, now: Duration) -> Self {
        Self {
            setup,
            max_clients,
            peers: HashMap::new(),
            addresses: HashMap::new(),
            next_id: 1,
            now,
            events: VecDeque::new(),
            outgoing: Vec::new(),
        }
    }

    /// Takes a datagram that came from `from`. What is not the engine's, or comes from no player
    /// and asks nothing, is dropped.
    pub fn receive(&mut self, from: SocketAddr, datagram: &[u8]) {
        let Some((&kind, body)) = opened(datagram) else {
            return;
        };

        if kind == REQUEST {
            self.requested(from, body);
            return;
        }

        let now = self.now;
        let Some(peer) = self.peers.get_mut(&from) else {
            return;
        };
        peer.last_received = now;
        match kind {
            PAYLOAD => peer.connection.process_packet(body),
            DISCONNECT => {
                let id = peer.id;
                self.forget(from, DisconnectReason::DisconnectedByClient);
                log::info!("player {id} left");
            }
            _ => {}
        }
    }

    /// A player asking to join: taken where the protocol is the game's and there is room, refused
    /// otherwise; asked again, answered again.
    fn requested(&mut self, from: SocketAddr, body: &[u8]) {
        let (Some(protocol), Some(nonce)) = (number(body, 0), number(body, 8)) else {
            return;
        };

        if protocol != self.setup.protocol {
            self.outgoing.push((from, denied(nonce, DENIED_PROTOCOL)));
            return;
        }

        match self.peers.get(&from) {
            // Its answer was lost: the same again.
            Some(peer) if peer.nonce == nonce => {
                let id = peer.id;
                self.outgoing.push((from, accepted(nonce, id)));
                return;
            }
            // The same machine starting again: the player it was is gone.
            Some(_) => self.forget(from, DisconnectReason::DisconnectedByClient),
            None => {}
        }

        if self.peers.len() >= self.max_clients {
            self.outgoing.push((from, denied(nonce, DENIED_FULL)));
            return;
        }

        let id = self.next_id;
        self.next_id += 1;
        let mut connection = Connection::new_from_server(self.setup.connection.clone());
        connection.set_connected();
        self.peers.insert(
            from,
            Peer { id, nonce, connection, last_received: self.now, last_sent: self.now },
        );
        self.addresses.insert(id, from);
        self.outgoing.push((from, accepted(nonce, id)));
        self.events.push_back(ServerEvent::Connected(id));
        log::info!("player {id} joined from {from}");
    }

    /// Moves the clock on to `now` and no more: done before what arrived is read, so an answer is
    /// timed to when it is read rather than to when this side last sent. [`update`](Self::update)
    /// does it too.
    pub fn advance(&mut self, now: Duration) {
        let delta = now.saturating_sub(self.now);
        self.now = now;
        for peer in self.peers.values_mut() {
            peer.connection.update(delta);
        }
    }

    /// Moves the clock on to `now`: lets go of the players who said nothing for too long, or whose
    /// connection failed, and packs what each is sent.
    pub fn update(&mut self, now: Duration) {
        self.advance(now);

        let mut gone = Vec::new();
        for (&address, peer) in &mut self.peers {
            if let Some(reason) = peer.connection.disconnect_reason() {
                gone.push((address, reason));
            } else if now.saturating_sub(peer.last_received) > self.setup.timeout {
                gone.push((address, DisconnectReason::TimedOut));
            }
        }
        for (address, reason) in gone {
            if reason != DisconnectReason::TimedOut {
                self.say_goodbye(address);
            }
            let id = self.peers.get(&address).map(|peer| peer.id);
            self.forget(address, reason);
            if let Some(id) = id {
                log::info!("player {id} was let go: {reason}");
            }
        }

        for (&address, peer) in &mut self.peers {
            let packets = peer.connection.get_packets_to_send();
            if packets.is_empty() {
                if now.saturating_sub(peer.last_sent) >= self.setup.keep_alive {
                    self.outgoing.push((address, framed(KEEP_ALIVE, &[])));
                    peer.last_sent = now;
                }
                continue;
            }
            for packet in packets {
                self.outgoing.push((address, framed(PAYLOAD, &packet)));
            }
            peer.last_sent = now;
        }
    }

    /// Sends `message` to `client` on `channel`, packed at the next [`update`](Self::update);
    /// nothing for a player who is gone.
    pub fn send(&mut self, client: ClientId, channel: u8, message: impl Into<Bytes>) {
        if let Some(peer) = self.peer_mut(client) {
            peer.connection.send_message(channel, message);
        }
    }

    /// Sends `message` to every player on `channel`, `except` one where it names one.
    pub fn broadcast(&mut self, channel: u8, message: impl Into<Bytes>, except: Option<ClientId>) {
        let message = message.into();
        for peer in self.peers.values_mut().filter(|peer| Some(peer.id) != except) {
            peer.connection.send_message(channel, message.clone());
        }
    }

    /// The next message `client` sent on `channel`, in the order the channel keeps.
    pub fn receive_message(&mut self, client: ClientId, channel: u8) -> Option<Bytes> {
        self.peer_mut(client)?.connection.receive_message(channel)
    }

    /// Lets `client` go, telling it so.
    pub fn disconnect(&mut self, client: ClientId) {
        if let Some(&address) = self.addresses.get(&client) {
            self.say_goodbye(address);
            self.forget(address, DisconnectReason::DisconnectedByServer);
        }
    }

    /// Lets every player go, telling each: what a server does as it stops.
    pub fn disconnect_all(&mut self) {
        let clients: Vec<ClientId> = self.addresses.keys().copied().collect();
        for client in clients {
            self.disconnect(client);
        }
    }

    /// The players connected now, in no order.
    pub fn clients(&self) -> impl Iterator<Item = ClientId> + '_ {
        self.addresses.keys().copied()
    }

    /// Sets aside the next player's number for one the server has no connection to: a host's own
    /// player, whose messages never cross the network.
    pub fn reserve(&mut self) -> ClientId {
        let id = self.next_id;
        self.next_id += 1;
        id
    }

    /// How many players are connected.
    pub fn client_count(&self) -> usize {
        self.peers.len()
    }

    /// How `client`'s connection is doing: its round trip, its loss, its bytes a second.
    pub fn network_info(&self, client: ClientId) -> Option<NetworkInfo> {
        let address = self.addresses.get(&client)?;
        Some(self.peers.get(address)?.connection.network_info())
    }

    /// What happened to the players since this was last asked, one at a time, in order.
    pub fn take_event(&mut self) -> Option<ServerEvent> {
        self.events.pop_front()
    }

    /// The datagrams to send, each with its address, as they were packed.
    pub fn take_datagrams(&mut self) -> std::vec::Drain<'_, (SocketAddr, Vec<u8>)> {
        self.outgoing.drain(..)
    }

    fn peer_mut(&mut self, client: ClientId) -> Option<&mut Peer> {
        let address = self.addresses.get(&client)?;
        self.peers.get_mut(address)
    }

    fn say_goodbye(&mut self, address: SocketAddr) {
        for _ in 0..DISCONNECT_REPEATS {
            self.outgoing.push((address, framed(DISCONNECT, &[])));
        }
    }

    fn forget(&mut self, address: SocketAddr, reason: DisconnectReason) {
        if let Some(peer) = self.peers.remove(&address) {
            self.addresses.remove(&peer.id);
            self.events.push_back(ServerEvent::Disconnected(peer.id, reason));
        }
    }
}

/// Where a player is in joining.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ClientStatus {
    /// Asking the server, which has not answered yet.
    Connecting,
    /// Taken, by the server's number for it.
    Connected(ClientId),
    /// Refused, let go, or never answered.
    Disconnected(DisconnectReason),
}

/// A player's side: one server, and the [`Connection`] to it.
#[derive(Debug)]
pub struct Client {
    setup: LinkSetup,
    nonce: u64,
    status: ClientStatus,
    connection: Connection,
    started: Duration,
    now: Duration,
    last_received: Duration,
    last_sent: Duration,
    last_request: Option<Duration>,
    outgoing: Vec<Vec<u8>>,
}

impl Client {
    /// How often a player asks to join until the server answers.
    const ASK_EVERY: Duration = Duration::from_millis(100);

    /// A player that asks to join at its first [`update`](Self::update), `nonce` its own random
    /// number for this attempt, its clock at `now`.
    pub fn new(setup: LinkSetup, nonce: u64, now: Duration) -> Self {
        let connection = Connection::new(setup.connection.clone());
        Self {
            setup,
            nonce,
            status: ClientStatus::Connecting,
            connection,
            started: now,
            now,
            last_received: now,
            last_sent: now,
            last_request: None,
            outgoing: Vec::new(),
        }
    }

    /// Takes a datagram that came from the server.
    pub fn receive(&mut self, datagram: &[u8]) {
        let Some((&kind, body)) = opened(datagram) else {
            return;
        };
        if matches!(self.status, ClientStatus::Disconnected(_)) {
            return;
        }

        match kind {
            ACCEPTED if self.status == ClientStatus::Connecting => {
                if let (Some(nonce), Some(id)) = (number(body, 0), number(body, 8))
                    && nonce == self.nonce
                {
                    self.status = ClientStatus::Connected(id);
                    self.connection.set_connected();
                    self.last_received = self.now;
                    log::info!("joined the server as player {id}");
                }
            }
            DENIED if self.status == ClientStatus::Connecting => {
                if number(body, 0) == Some(self.nonce) {
                    let reason = match body.get(8) {
                        Some(&DENIED_FULL) => DisconnectReason::ServerFull,
                        _ => DisconnectReason::OtherProtocol,
                    };
                    self.status = ClientStatus::Disconnected(reason);
                    log::warn!("the server refused to take this player: {reason}");
                }
            }
            PAYLOAD if matches!(self.status, ClientStatus::Connected(_)) => {
                self.last_received = self.now;
                self.connection.process_packet(body);
            }
            KEEP_ALIVE => self.last_received = self.now,
            DISCONNECT if matches!(self.status, ClientStatus::Connected(_)) => {
                self.status = ClientStatus::Disconnected(DisconnectReason::DisconnectedByServer);
                log::info!("the server let this player go");
            }
            _ => {}
        }
    }

    /// Moves the clock on to `now` and no more: done before what arrived is read, so an answer is
    /// timed to when it is read rather than to when this side last sent. [`update`](Self::update)
    /// does it too.
    pub fn advance(&mut self, now: Duration) {
        let delta = now.saturating_sub(self.now);
        self.now = now;
        if matches!(self.status, ClientStatus::Connected(_)) {
            self.connection.update(delta);
        }
    }

    /// Moves the clock on to `now`: asks to join again while unanswered, gives up after the
    /// timeout, and packs what is sent.
    pub fn update(&mut self, now: Duration) {
        self.advance(now);

        match self.status {
            ClientStatus::Disconnected(_) => {}
            ClientStatus::Connecting => {
                if now.saturating_sub(self.started) > self.setup.timeout {
                    self.status = ClientStatus::Disconnected(DisconnectReason::TimedOut);
                    log::warn!("the server did not answer");
                } else if self
                    .last_request
                    .is_none_or(|asked| now.saturating_sub(asked) >= Self::ASK_EVERY)
                {
                    let mut body = [0u8; 16];
                    body[..8].copy_from_slice(&self.setup.protocol.to_be_bytes());
                    body[8..].copy_from_slice(&self.nonce.to_be_bytes());
                    self.outgoing.push(framed(REQUEST, &body));
                    self.last_request = Some(now);
                }
            }
            ClientStatus::Connected(_) => {
                if let Some(reason) = self.connection.disconnect_reason() {
                    self.leave(reason);
                    return;
                }
                if now.saturating_sub(self.last_received) > self.setup.timeout {
                    self.status = ClientStatus::Disconnected(DisconnectReason::TimedOut);
                    log::warn!("nothing came from the server for too long");
                    return;
                }
                let packets = self.connection.get_packets_to_send();
                if packets.is_empty() {
                    if now.saturating_sub(self.last_sent) >= self.setup.keep_alive {
                        self.outgoing.push(framed(KEEP_ALIVE, &[]));
                        self.last_sent = now;
                    }
                } else {
                    for packet in packets {
                        self.outgoing.push(framed(PAYLOAD, &packet));
                    }
                    self.last_sent = now;
                }
            }
        }
    }

    /// Sends `message` to the server on `channel`, packed at the next [`update`](Self::update);
    /// held until the player is connected, and dropped once it is not.
    pub fn send(&mut self, channel: u8, message: impl Into<Bytes>) {
        if !matches!(self.status, ClientStatus::Disconnected(_)) {
            self.connection.send_message(channel, message);
        }
    }

    /// The next message the server sent on `channel`, in the order the channel keeps.
    pub fn receive_message(&mut self, channel: u8) -> Option<Bytes> {
        self.connection.receive_message(channel)
    }

    /// Leaves the server, telling it so.
    pub fn disconnect(&mut self) {
        self.leave(DisconnectReason::DisconnectedByClient);
    }

    fn leave(&mut self, reason: DisconnectReason) {
        if matches!(self.status, ClientStatus::Connected(_)) {
            for _ in 0..DISCONNECT_REPEATS {
                self.outgoing.push(framed(DISCONNECT, &[]));
            }
        }
        if !matches!(self.status, ClientStatus::Disconnected(_)) {
            self.status = ClientStatus::Disconnected(reason);
        }
    }

    /// Where it is in joining.
    pub fn status(&self) -> ClientStatus {
        self.status
    }

    /// How its connection is doing: its round trip, its loss, its bytes a second.
    pub fn network_info(&self) -> NetworkInfo {
        self.connection.network_info()
    }

    /// The datagrams to send to the server, as they were packed.
    pub fn take_datagrams(&mut self) -> std::vec::Drain<'_, Vec<u8>> {
        self.outgoing.drain(..)
    }
}

/// A datagram of `kind` carrying `body`.
fn framed(kind: u8, body: &[u8]) -> Vec<u8> {
    let mut datagram = Vec::with_capacity(HEADER + body.len());
    datagram.extend_from_slice(&MAGIC);
    datagram.push(kind);
    datagram.extend_from_slice(body);
    datagram
}

/// A datagram's kind and body, or nothing for one that is not the engine's.
fn opened(datagram: &[u8]) -> Option<(&u8, &[u8])> {
    let rest = datagram.strip_prefix(&MAGIC)?;
    rest.split_first()
}

/// The eight bytes at `at` as a number, as they were written: most significant first.
fn number(body: &[u8], at: usize) -> Option<u64> {
    let bytes: [u8; 8] = body.get(at..at + 8)?.try_into().ok()?;
    Some(u64::from_be_bytes(bytes))
}

fn accepted(nonce: u64, id: ClientId) -> Vec<u8> {
    let mut body = [0u8; 16];
    body[..8].copy_from_slice(&nonce.to_be_bytes());
    body[8..].copy_from_slice(&id.to_be_bytes());
    framed(ACCEPTED, &body)
}

fn denied(nonce: u64, why: u8) -> Vec<u8> {
    let mut body = [0u8; 9];
    body[..8].copy_from_slice(&nonce.to_be_bytes());
    body[8] = why;
    framed(DENIED, &body)
}

#[cfg(test)]
mod tests;
