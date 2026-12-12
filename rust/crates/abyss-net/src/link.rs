//! Who is connected to whom: a game's server and its players, over datagrams, each connection
//! sealed ([`crate::secure`]).
//!
//! # Joining
//!
//! 1. The player asks ([`REQUEST`]), giving the game's protocol and its own random number for this
//!    attempt, and its connect token where the server takes players with one ([`crate::token`]).
//!    A request is padded to [`REQUEST_BYTES`], so no answer is larger than what asked for it: a
//!    request made in another's name does not have the server flood them.
//! 2. The server answers with a cookie ([`CHALLENGE`]): what it needs to take the player, sealed
//!    with a key of its own and bound to the address that asked, so the server keeps nothing for a
//!    request. A server open to anyone gives its part of agreeing the keys too.
//! 3. The player gives the cookie back ([`RESPONSE`]), signed with its key to the server: the
//!    token's, or agreed with an open server by X25519, its own part given with it. Only a player
//!    at the address that asked has the cookie, so a request in another's name takes no seat.
//! 4. The server takes the player ([`ACCEPTED`], sealed), giving its number.
//!
//! A server refuses at 1 or 3 ([`DENIED`]): another protocol, no room, a token missing, expired,
//! spent or made with another key.
//!
//! # A datagram
//!
//! Two bytes that say it is the engine's, [`MAGIC`], then its kind, then what that carries; a
//! sealed one carries its number, in as few bytes as it needs, which the high bits of its kind's
//! byte count, what it carries encrypted, and the tag that signs it all.
//!
//! | Kind | Sent by | Sealed | Carries |
//! | --- | --- | --- | --- |
//! | [`REQUEST`] | a player, until answered | no | the protocol, the attempt, whether with a token, the token's expiry, nonce and sealed part; zeros to [`REQUEST_BYTES`] |
//! | [`CHALLENGE`] | the server | no | the attempt, an open server's part of agreeing the keys, the cookie |
//! | [`RESPONSE`] | a player, until answered | signed | the attempt, its part of agreeing the keys with an open server, the cookie |
//! | [`ACCEPTED`] | the server | yes | the attempt, the player's number |
//! | [`DENIED`] | the server | no | the attempt, why |
//! | [`PAYLOAD`] | either | yes | one of the connection's packets ([`Connection`]) |
//! | [`KEEP_ALIVE`] | either, when it has sent nothing for a while | yes | nothing |
//! | [`DISCONNECT`] | either, a few times over | yes | nothing |
//!
//! An answer is to one attempt, and a player taken from an address the server has a player at, by
//! another attempt, is the same machine starting again, so the old player is let go.
//!
//! # Randomness and time
//!
//! What must be unguessable - an attempt, a side's X25519 secret, a server's key for its cookies -
//! is drawn from 32 random bytes each side is made with, which the caller draws from the platform.
//! A token's expiry is checked against the server's clock of the world, in seconds since 1970.
//!
//! [`Connection`]: crate::Connection

use std::collections::{HashMap, VecDeque};
use std::net::{IpAddr, SocketAddr};
use std::time::{Duration, SystemTime, UNIX_EPOCH};

use bytes::Bytes;
use chacha20poly1305::ChaCha20Poly1305;

use crate::secure::{self, Exchange, Key, Opener, SEQUENCE, Sealer, TAG, derive};
use crate::token::{self, ConnectToken, MOST_TOKEN_DATA, SEALED_PART, TOKEN_NONCE};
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
/// The server's cookie, to be given back.
pub const CHALLENGE: u8 = 7;
/// The cookie given back.
pub const RESPONSE: u8 = 8;

/// How long a request is, padded: longer than any answer to it.
pub const REQUEST_BYTES: usize = 1024;

/// Whether a request carries a token.
const OPEN: u8 = 0;
const WITH_TOKEN: u8 = 1;

/// Why a server refused a player, as [`DENIED`] carries it.
const DENIED_FULL: u8 = 1;
const DENIED_PROTOCOL: u8 = 2;
const DENIED_TOKEN: u8 = 3;

/// How many times a leaving side says so, as a datagram may be lost and nothing answers this one.
const DISCONNECT_REPEATS: usize = 3;

/// The bytes before what a datagram carries.
const HEADER: usize = MAGIC.len() + 1;

/// How long a cookie is good for after the server made it.
const COOKIE_LIFETIME: Duration = Duration::from_secs(5);

/// What an open server's cookie holds: when it was made, in milliseconds of the server's clock,
/// and the attempt.
const OPEN_COOKIE: usize = 16;

/// What the cookie of a server that takes tokens holds besides: the account, the connection's two
/// keys, the token's tag and expiry, the data's length and the data.
const TOKEN_COOKIE: usize = OPEN_COOKIE + 8 + 64 + TAG + 8 + 2 + MOST_TOKEN_DATA;

/// How long a cookie is as it crosses: its number, what it holds sealed, its tag.
const fn cookie_bytes(open: bool) -> usize {
    8 + if open { OPEN_COOKIE } else { TOKEN_COOKIE } + TAG
}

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
    attempt: u64,
    account: u64,
    data: Vec<u8>,
    sealer: Sealer,
    opener: Opener,
    connection: Connection,
    last_received: Duration,
    last_sent: Duration,
}

/// A game's server: the players at their addresses, each with its [`Connection`].
pub struct Server {
    setup: LinkSetup,
    max_clients: usize,
    /// The key of the connect tokens it takes players with; none for a server open to anyone.
    key: Option<Key>,
    exchange: Exchange,
    cookies: ChaCha20Poly1305,
    next_cookie: u64,
    /// The tokens that took a seat, by their tags, each until it expires.
    spent: HashMap<[u8; TAG], u64>,
    last_swept: Duration,
    peers: HashMap<SocketAddr, Peer>,
    addresses: HashMap<ClientId, SocketAddr>,
    next_id: ClientId,
    now: Duration,
    events: VecDeque<ServerEvent>,
    outgoing: Vec<(SocketAddr, Vec<u8>)>,
    /// What the last sealed datagram carried, opened.
    opened: Vec<u8>,
}

impl std::fmt::Debug for Server {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Server")
            .field("takes_tokens", &self.key.is_some())
            .field("peers", &self.peers)
            .finish_non_exhaustive()
    }
}

impl Server {
    /// A server for up to `max_clients` players, taking only those with a connect token made with
    /// `key` where it has one, its secrets drawn from `random`, its clock at `now`.
    pub fn new(
        setup: LinkSetup,
        max_clients: usize,
        key: Option<Key>,
        random: &[u8; 32],
        now: Duration,
    ) -> Self {
        Self {
            setup,
            max_clients,
            key,
            exchange: Exchange::new(derive("abyss-net 1 server secret", &[random])),
            cookies: secure::cipher(&derive("abyss-net 1 cookie key", &[random])),
            next_cookie: 0,
            spent: HashMap::new(),
            last_swept: now,
            peers: HashMap::new(),
            addresses: HashMap::new(),
            next_id: 1,
            now,
            events: VecDeque::new(),
            outgoing: Vec::new(),
            opened: Vec::new(),
        }
    }

    /// Takes a datagram that came from `from`. What is not the engine's, is not sealed by the
    /// player at that address, or comes from no player and asks nothing, is dropped.
    pub fn receive(&mut self, from: SocketAddr, datagram: &[u8]) {
        let Some((kind, _)) = opened(datagram) else {
            return;
        };
        match kind {
            REQUEST => self.requested(from, datagram),
            RESPONSE => self.responded(from, datagram),
            PAYLOAD | KEEP_ALIVE | DISCONNECT => self.sealed(from, kind, datagram),
            _ => {}
        }
    }

    /// A player asking to join: answered with a cookie where the protocol is the game's and the
    /// token, where it takes them, is good; refused otherwise.
    fn requested(&mut self, from: SocketAddr, datagram: &[u8]) {
        if datagram.len() != REQUEST_BYTES {
            return;
        }
        let body = &datagram[HEADER..];
        let (Some(protocol), Some(attempt)) = (number(body, 0), number(body, 8)) else {
            return;
        };
        if protocol != self.setup.protocol {
            self.deny(from, attempt, DENIED_PROTOCOL);
            return;
        }

        let mut cookie = [0u8; TOKEN_COOKIE];
        cookie[..8].copy_from_slice(&millis(self.now).to_be_bytes());
        cookie[8..16].copy_from_slice(&attempt.to_be_bytes());
        let held = match (self.key, body[16]) {
            (None, OPEN) => OPEN_COOKIE,
            (Some(key), WITH_TOKEN) => {
                let Some(admitted) = self.admitted(from, attempt, &key, &body[17..]) else {
                    self.deny(from, attempt, DENIED_TOKEN);
                    return;
                };
                let mut at = OPEN_COOKIE;
                for part in [
                    &admitted.0.account.to_be_bytes()[..],
                    &admitted.0.to_server,
                    &admitted.0.to_client,
                    &admitted.0.tag,
                    &admitted.1.to_be_bytes(),
                    &(admitted.0.data.len() as u16).to_be_bytes(),
                    &admitted.0.data,
                ] {
                    cookie[at..at + part.len()].copy_from_slice(part);
                    at += part.len();
                }
                TOKEN_COOKIE
            }
            (None, _) => {
                log::debug!("refused a player at {from}: it gave a token to a server open to all");
                self.deny(from, attempt, DENIED_TOKEN);
                return;
            }
            (Some(_), _) => {
                log::debug!("refused a player at {from}: it gave no token");
                self.deny(from, attempt, DENIED_TOKEN);
                return;
            }
        };

        let mut challenge = head(CHALLENGE, 8 + 32 + cookie_bytes(false));
        challenge.extend_from_slice(&attempt.to_be_bytes());
        if self.key.is_none() {
            challenge.extend_from_slice(self.exchange.public());
        }
        let number = self.next_cookie;
        self.next_cookie += 1;
        let cookie = &mut cookie[..held];
        if let Some(tag) = secure::seal(&self.cookies, number, &address_bytes(from), cookie) {
            challenge.extend_from_slice(&number.to_be_bytes());
            challenge.extend_from_slice(cookie);
            challenge.extend_from_slice(&tag);
            self.outgoing.push((from, challenge));
        }
    }

    /// What the token a request carries in `rest` - its expiry, its nonce, its sealed part - tells
    /// a server with `key`, and when it expires; nothing for one made with another key, changed,
    /// expired, or spent by a player other than the one at `from` by `attempt`.
    fn admitted(
        &self,
        from: SocketAddr,
        attempt: u64,
        key: &Key,
        rest: &[u8],
    ) -> Option<(token::Admitted, u64)> {
        let expires = number(rest, 0)?;
        let nonce = rest.get(8..8 + TOKEN_NONCE)?;
        let sealed = rest.get(8 + TOKEN_NONCE..8 + TOKEN_NONCE + SEALED_PART)?;
        let Some(admitted) = token::admit(key, expires, nonce, sealed) else {
            log::debug!("refused a token from {from}: made with another key, or changed");
            return None;
        };
        if expires <= unix_seconds() {
            log::debug!("refused a token from {from}: it expired");
            return None;
        }
        if self.spent.contains_key(&admitted.tag) && !self.seated(from, attempt) {
            log::debug!("refused a token from {from}: it took a seat already");
            return None;
        }
        Some((admitted, expires))
    }

    /// Whether the player at `from` is seated by `attempt`.
    fn seated(&self, from: SocketAddr, attempt: u64) -> bool {
        self.peers.get(&from).is_some_and(|peer| peer.attempt == attempt)
    }

    /// A player giving its cookie back: taken where the cookie is one this server made for that
    /// address, lately, and the player signed it with the connection's key; dropped otherwise.
    fn responded(&mut self, from: SocketAddr, datagram: &[u8]) {
        let open = self.key.is_none();
        let public = if open { 32 } else { 0 };
        let signed = HEADER + 8 + public + cookie_bytes(open);
        if !(signed + 1 + TAG..=signed + SEQUENCE + TAG).contains(&datagram.len()) {
            return;
        }
        let body = &datagram[HEADER..signed];
        let Some(attempt) = number(body, 0) else {
            return;
        };
        let crossed = &body[8 + public..];
        let Some(cookie_number) = number(crossed, 0) else {
            return;
        };
        let length = if open { OPEN_COOKIE } else { TOKEN_COOKIE };
        let mut held = [0u8; TOKEN_COOKIE];
        let held = &mut held[..length];
        held.copy_from_slice(&crossed[8..8 + length]);
        if !secure::open(
            &self.cookies,
            cookie_number,
            &address_bytes(from),
            held,
            &crossed[8 + length..],
        ) {
            return;
        }
        let (Some(made), Some(asked)) = (number(held, 0), number(held, 8)) else {
            return;
        };
        if asked != attempt || millis(self.now).saturating_sub(made) > millis(COOKIE_LIFETIME) {
            return;
        }

        // Taken already: its answer was lost, and is given again.
        let now = self.now;
        if let Some(peer) = self.peers.get_mut(&from)
            && peer.attempt == attempt
        {
            if peer.opener.open(datagram, signed, &mut self.opened).is_some() {
                peer.last_received = now;
                let answer = accepted(&mut peer.sealer, attempt, peer.id);
                self.outgoing.push((from, answer));
            }
            return;
        }

        let (to_server, to_client, account, data, token) = if open {
            let Ok(theirs) = <[u8; 32]>::try_from(&body[8..40]) else {
                return;
            };
            let ours = self.exchange.public();
            let Some((to_server, to_client)) = self.exchange.agree(&theirs, &theirs, ours) else {
                return;
            };
            (to_server, to_client, 0, Vec::new(), None)
        } else {
            // As `requested` wrote it: the account, the two keys, the tag, the expiry, the data.
            let at = OPEN_COOKIE;
            let (Some(account), Some(expires)) = (number(held, at), number(held, at + 72 + TAG))
            else {
                return;
            };
            let length =
                usize::from(u16::from_be_bytes([held[at + 80 + TAG], held[at + 81 + TAG]]));
            let data = held[at + 82 + TAG..].get(..length).unwrap_or_default().to_vec();
            let key = |from: usize| -> Option<Key> { held[from..from + 32].try_into().ok() };
            let (Some(to_server), Some(to_client), Ok(tag)) =
                (key(at + 8), key(at + 40), <[u8; TAG]>::try_from(&held[at + 72..at + 72 + TAG]))
            else {
                return;
            };
            (to_server, to_client, account, data, Some((tag, expires)))
        };
        let mut opener = Opener::new(&to_server);
        if opener.open(datagram, signed, &mut self.opened).is_none() {
            return;
        }

        if let Some((tag, _)) = token
            && self.spent.contains_key(&tag)
        {
            log::debug!("refused a token from {from}: it took a seat already");
            self.deny(from, attempt, DENIED_TOKEN);
            return;
        }
        // The same machine starting again: the player it was is gone.
        if self.peers.contains_key(&from) {
            self.forget(from, DisconnectReason::DisconnectedByClient);
        }
        if self.peers.len() >= self.max_clients {
            self.deny(from, attempt, DENIED_FULL);
            return;
        }
        if let Some((tag, expires)) = token {
            self.spent.insert(tag, expires);
        }

        let id = self.next_id;
        self.next_id += 1;
        let mut sealer = Sealer::new(&to_client);
        let answer = accepted(&mut sealer, attempt, id);
        let mut connection = Connection::new_from_server(self.setup.connection.clone());
        connection.set_connected();
        self.peers.insert(
            from,
            Peer {
                id,
                attempt,
                account,
                data,
                sealer,
                opener,
                connection,
                last_received: now,
                last_sent: now,
            },
        );
        self.addresses.insert(id, from);
        self.outgoing.push((from, answer));
        self.events.push_back(ServerEvent::Connected(id));
        match crate::relay::place_of(&from) {
            Some(_) => log::info!("player {id} joined through the relay"),
            None => log::info!("player {id} joined from {from}"),
        }
    }

    /// A sealed datagram from the player at `from`: read where that player sealed it.
    fn sealed(&mut self, from: SocketAddr, kind: u8, datagram: &[u8]) {
        let now = self.now;
        let Some(peer) = self.peers.get_mut(&from) else {
            return;
        };
        let Some(body) = peer.opener.open(datagram, HEADER, &mut self.opened) else {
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

    fn deny(&mut self, to: SocketAddr, attempt: u64, why: u8) {
        let mut datagram = head(DENIED, 9);
        datagram.extend_from_slice(&attempt.to_be_bytes());
        datagram.push(why);
        self.outgoing.push((to, datagram));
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
    /// connection failed, forgets the tokens that expired, and packs what each player is sent.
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

        if !self.spent.is_empty() && now.saturating_sub(self.last_swept) >= Duration::from_secs(1) {
            let unix = unix_seconds();
            self.spent.retain(|_, expires| *expires > unix);
            self.last_swept = now;
        }

        for (&address, peer) in &mut self.peers {
            let packets = peer.connection.get_packets_to_send();
            if packets.is_empty() {
                if now.saturating_sub(peer.last_sent) >= self.setup.keep_alive {
                    self.outgoing.push((address, sealed(&mut peer.sealer, KEEP_ALIVE, &[])));
                    peer.last_sent = now;
                }
                continue;
            }
            for packet in packets {
                self.outgoing.push((address, sealed(&mut peer.sealer, PAYLOAD, &packet)));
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

    /// Whether it takes only players with a connect token.
    pub fn takes_tokens(&self) -> bool {
        self.key.is_some()
    }

    /// The account `client`'s connect token named: 0 for a player of a server open to anyone.
    pub fn account(&self, client: ClientId) -> Option<u64> {
        Some(self.peer(client)?.account)
    }

    /// What of the backend's own `client`'s connect token carried: nothing for a player of a
    /// server open to anyone.
    pub fn token_data(&self, client: ClientId) -> Option<&[u8]> {
        Some(&self.peer(client)?.data)
    }

    /// How `client`'s connection is doing: its round trip, its loss, its bytes a second.
    pub fn network_info(&self, client: ClientId) -> Option<NetworkInfo> {
        Some(self.peer(client)?.connection.network_info())
    }

    /// What happened to the players since this was last asked, one at a time, in order.
    pub fn take_event(&mut self) -> Option<ServerEvent> {
        self.events.pop_front()
    }

    /// The datagrams to send, each with its address, as they were packed.
    pub fn take_datagrams(&mut self) -> std::vec::Drain<'_, (SocketAddr, Vec<u8>)> {
        self.outgoing.drain(..)
    }

    fn peer(&self, client: ClientId) -> Option<&Peer> {
        self.peers.get(self.addresses.get(&client)?)
    }

    fn peer_mut(&mut self, client: ClientId) -> Option<&mut Peer> {
        let address = self.addresses.get(&client)?;
        self.peers.get_mut(address)
    }

    fn say_goodbye(&mut self, address: SocketAddr) {
        if let Some(peer) = self.peers.get_mut(&address) {
            for _ in 0..DISCONNECT_REPEATS {
                self.outgoing.push((address, sealed(&mut peer.sealer, DISCONNECT, &[])));
            }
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
    /// Asking the server, which has not taken it yet.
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
    token: Option<ConnectToken>,
    attempt: u64,
    /// Its part of agreeing the keys with a server open to anyone; none where it has a token.
    exchange: Option<Exchange>,
    /// Its sealing and opening of the connection's two ways, once it has the keys: the token's at
    /// once, or agreed with an open server as it answers.
    sealer: Option<Sealer>,
    opener: Option<Opener>,
    /// The open server's part the keys were agreed with.
    agreed_with: Option<Key>,
    /// The server's cookie, given back until it takes the player, and since when.
    cookie: Option<(Vec<u8>, Duration)>,
    status: ClientStatus,
    connection: Connection,
    started: Duration,
    now: Duration,
    last_received: Duration,
    last_sent: Duration,
    last_request: Option<Duration>,
    /// How long the system has refused every datagram sent to the server while the game ran, and
    /// when it last refused one, as the transport says ([`sent`](Self::sent)); none while they go.
    refused: Option<(Duration, Duration)>,
    outgoing: Vec<Vec<u8>>,
    /// What the last sealed datagram carried, opened.
    opened: Vec<u8>,
}

impl Client {
    /// How often a player asks to join, or gives its cookie back, until the server answers.
    const ASK_EVERY: Duration = Duration::from_millis(100);

    /// How long a player gives a cookie back before it asks again: the server's answers lost, or
    /// the server started again.
    const RESPOND_FOR: Duration = Duration::from_secs(2);

    /// How long a player still joining goes on asking while the system refuses to send to the
    /// server, before it gives up, counted while the game runs: on iOS the system refuses until the
    /// player answers whether the game may reach the local network (Apple's TN3179), and stops the
    /// game while its question is up.
    pub const WAIT_FOR_SYSTEM: Duration = Duration::from_secs(30);

    /// The most of one gap between two refusals counted as waited: a longer one is a game that did
    /// not run meanwhile, as iOS stops one while its question is up.
    const REFUSALS_APART: Duration = Duration::from_secs(1);

    /// A player of a server open to anyone, which asks to join at its first
    /// [`update`](Self::update), its attempt and secret drawn from `random`, its clock at `now`.
    pub fn new(setup: LinkSetup, random: &[u8; 32], now: Duration) -> Self {
        Self::start(setup, None, random, now)
    }

    /// A player joining with `token` a server that takes players with one.
    pub fn with_token(
        setup: LinkSetup,
        token: ConnectToken,
        random: &[u8; 32],
        now: Duration,
    ) -> Self {
        Self::start(setup, Some(token), random, now)
    }

    fn start(
        setup: LinkSetup,
        token: Option<ConnectToken>,
        random: &[u8; 32],
        now: Duration,
    ) -> Self {
        let drawn: [u8; 40] = derive("abyss-net 1 player", &[random]);
        let attempt = number(&drawn, 0).unwrap_or_default();
        let (exchange, sealer, opener) = match &token {
            Some(token) => {
                (None, Some(Sealer::new(&token.to_server)), Some(Opener::new(&token.to_client)))
            }
            None => {
                let secret: Key = drawn[8..].try_into().unwrap_or_default();
                (Some(Exchange::new(secret)), None, None)
            }
        };
        let connection = Connection::new(setup.connection.clone());
        Self {
            setup,
            token,
            attempt,
            exchange,
            sealer,
            opener,
            agreed_with: None,
            cookie: None,
            status: ClientStatus::Connecting,
            connection,
            started: now,
            now,
            last_received: now,
            last_sent: now,
            last_request: None,
            refused: None,
            outgoing: Vec::new(),
            opened: Vec::new(),
        }
    }

    /// Takes a datagram that came from the server.
    pub fn receive(&mut self, datagram: &[u8]) {
        let Some((kind, body)) = opened(datagram) else {
            return;
        };

        match (kind, self.status) {
            (CHALLENGE, ClientStatus::Connecting) => self.challenged(body),
            (ACCEPTED, ClientStatus::Connecting) => {
                let Some(opener) = &mut self.opener else {
                    return;
                };
                let Some(body) = opener.open(datagram, HEADER, &mut self.opened) else {
                    return;
                };
                if let (Some(attempt), Some(id)) = (number(body, 0), number(body, 8))
                    && attempt == self.attempt
                {
                    self.status = ClientStatus::Connected(id);
                    self.connection.set_connected();
                    self.last_received = self.now;
                    self.cookie = None;
                    log::info!("joined the server as player {id}");
                }
            }
            (DENIED, ClientStatus::Connecting) => {
                if number(body, 0) == Some(self.attempt) {
                    let reason = match body.get(8) {
                        Some(&DENIED_FULL) => DisconnectReason::ServerFull,
                        Some(&DENIED_TOKEN) => DisconnectReason::TokenRefused,
                        _ => DisconnectReason::OtherProtocol,
                    };
                    self.status = ClientStatus::Disconnected(reason);
                    log::warn!("the server refused to take this player: {reason}");
                }
            }
            (PAYLOAD | KEEP_ALIVE | DISCONNECT, ClientStatus::Connected(_)) => {
                let Some(opener) = &mut self.opener else {
                    return;
                };
                let Some(body) = opener.open(datagram, HEADER, &mut self.opened) else {
                    return;
                };
                self.last_received = self.now;
                match kind {
                    PAYLOAD => self.connection.process_packet(body),
                    DISCONNECT => {
                        self.status =
                            ClientStatus::Disconnected(DisconnectReason::DisconnectedByServer);
                        log::info!("the server let this player go");
                    }
                    _ => {}
                }
            }
            _ => {}
        }
    }

    /// The server's cookie, given back from the next [`update`](Self::update) on; a server open to
    /// anyone has the keys agreed with its part first.
    fn challenged(&mut self, body: &[u8]) {
        if number(body, 0) != Some(self.attempt) {
            return;
        }
        let mut cookie = &body[8..];
        if let Some(exchange) = &self.exchange {
            let Some(Ok(server)) = body.get(8..40).map(<[u8; 32]>::try_from) else {
                return;
            };
            if self.agreed_with != Some(server) {
                let Some((to_server, to_client)) =
                    exchange.agree(&server, exchange.public(), &server)
                else {
                    return;
                };
                self.sealer = Some(Sealer::new(&to_server));
                self.opener = Some(Opener::new(&to_client));
                self.agreed_with = Some(server);
            }
            cookie = &body[40..];
        }

        match &mut self.cookie {
            // A later answer's is as good.
            Some((held, _)) => *held = cookie.to_vec(),
            None => {
                self.cookie = Some((cookie.to_vec(), self.now));
                self.last_request = None;
            }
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

    /// What the system did with the datagrams the transport last sent: whether any went, or it
    /// refused them all - no way to the server, or on iOS the game not let onto the local network.
    /// While it refuses, a player still joining asks on for [`WAIT_FOR_SYSTEM`](Self::WAIT_FOR_SYSTEM)
    /// rather than its timeout, and once they go, the server has its whole timeout to answer; a
    /// connection that ends while it refuses ends [`Unreachable`](DisconnectReason::Unreachable).
    pub fn sent(&mut self, went: bool) {
        match (went, self.refused) {
            (true, Some(_)) => {
                self.refused = None;
                if self.status == ClientStatus::Connecting {
                    self.started = self.now;
                }
            }
            (true, None) => {}
            (false, None) => self.refused = Some((Duration::ZERO, self.now)),
            (false, Some((waited, last))) => {
                let apart = self.now.saturating_sub(last).min(Self::REFUSALS_APART);
                self.refused = Some((waited + apart, self.now));
            }
        }
    }

    /// Moves the clock on to `now`: asks to join, or gives the cookie back, again while unanswered,
    /// gives up after the timeout, and packs what is sent.
    pub fn update(&mut self, now: Duration) {
        self.advance(now);

        match self.status {
            ClientStatus::Disconnected(_) => {}
            ClientStatus::Connecting => {
                if let Some((waited, _)) = self.refused {
                    if waited > Self::WAIT_FOR_SYSTEM {
                        self.status = ClientStatus::Disconnected(DisconnectReason::Unreachable);
                        log::warn!(
                            "the system would not send to the server: no way to it, or the game may not reach the local network"
                        );
                        return;
                    }
                } else if now.saturating_sub(self.started) > self.setup.timeout {
                    self.status = ClientStatus::Disconnected(DisconnectReason::TimedOut);
                    log::warn!("the server did not answer");
                    return;
                }
                if let Some((_, since)) = &self.cookie
                    && now.saturating_sub(*since) > Self::RESPOND_FOR
                {
                    self.cookie = None;
                    self.last_request = None;
                }
                if self
                    .last_request
                    .is_some_and(|asked| now.saturating_sub(asked) < Self::ASK_EVERY)
                {
                    return;
                }
                let datagram = match (&self.cookie, &mut self.sealer) {
                    (Some((cookie, _)), Some(sealer)) => response(
                        self.attempt,
                        self.exchange.as_ref().map(Exchange::public),
                        cookie,
                        sealer,
                    ),
                    _ => request(self.setup.protocol, self.attempt, self.token.as_ref()),
                };
                self.outgoing.push(datagram);
                self.last_request = Some(now);
            }
            ClientStatus::Connected(_) => {
                if let Some(reason) = self.connection.disconnect_reason() {
                    self.leave(reason);
                    return;
                }
                if now.saturating_sub(self.last_received) > self.setup.timeout {
                    if self.refused.is_some() {
                        self.status = ClientStatus::Disconnected(DisconnectReason::Unreachable);
                        log::warn!(
                            "the system stopped sending to the server: no way to it, or the game may no longer reach the local network"
                        );
                    } else {
                        self.status = ClientStatus::Disconnected(DisconnectReason::TimedOut);
                        log::warn!("nothing came from the server for too long");
                    }
                    return;
                }
                let Some(sealer) = &mut self.sealer else {
                    return;
                };
                let packets = self.connection.get_packets_to_send();
                if packets.is_empty() {
                    if now.saturating_sub(self.last_sent) >= self.setup.keep_alive {
                        self.outgoing.push(sealed(sealer, KEEP_ALIVE, &[]));
                        self.last_sent = now;
                    }
                } else {
                    for packet in packets {
                        self.outgoing.push(sealed(sealer, PAYLOAD, &packet));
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

    /// The connection under it is gone - a WebSocket closed or failed - so the player is too, at
    /// once rather than after its timeout.
    pub fn lost(&mut self) {
        if !matches!(self.status, ClientStatus::Disconnected(_)) {
            log::warn!("the connection to the server was lost");
        }
        self.end(DisconnectReason::Transport);
    }

    /// The transport ends the player's connection for `reason`, at once and without a word to the
    /// server, which it cannot reach: a relay refused it, or closed its game. Nothing for one ended
    /// already.
    pub fn end(&mut self, reason: DisconnectReason) {
        if !matches!(self.status, ClientStatus::Disconnected(_)) {
            self.status = ClientStatus::Disconnected(reason);
        }
    }

    fn leave(&mut self, reason: DisconnectReason) {
        if matches!(self.status, ClientStatus::Connected(_))
            && let Some(sealer) = &mut self.sealer
        {
            for _ in 0..DISCONNECT_REPEATS {
                self.outgoing.push(sealed(sealer, DISCONNECT, &[]));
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

/// A player's request: `protocol`, its `attempt`, and its token where it has one, padded.
fn request(protocol: u64, attempt: u64, token: Option<&ConnectToken>) -> Vec<u8> {
    let mut datagram = head(REQUEST, REQUEST_BYTES - HEADER);
    datagram.extend_from_slice(&protocol.to_be_bytes());
    datagram.extend_from_slice(&attempt.to_be_bytes());
    match token {
        None => datagram.push(OPEN),
        Some(token) => {
            datagram.push(WITH_TOKEN);
            datagram.extend_from_slice(&token.expires.to_be_bytes());
            datagram.extend_from_slice(&token.nonce);
            datagram.extend_from_slice(&token.sealed);
        }
    }
    datagram.resize(REQUEST_BYTES, 0);
    datagram
}

/// A player's cookie given back for `attempt`, with its part of agreeing the keys where it has one,
/// signed with `sealer`.
fn response(attempt: u64, public: Option<&Key>, cookie: &[u8], sealer: &mut Sealer) -> Vec<u8> {
    let mut datagram = head(RESPONSE, 8 + 32 + cookie.len() + SEQUENCE + TAG);
    datagram.extend_from_slice(&attempt.to_be_bytes());
    if let Some(public) = public {
        datagram.extend_from_slice(public);
    }
    datagram.extend_from_slice(cookie);
    sealer.seal_onto(&mut datagram, &[]);
    datagram
}

/// The server's taking the player of `attempt` as `id`.
fn accepted(sealer: &mut Sealer, attempt: u64, id: ClientId) -> Vec<u8> {
    let mut body = [0u8; 16];
    body[..8].copy_from_slice(&attempt.to_be_bytes());
    body[8..].copy_from_slice(&id.to_be_bytes());
    sealed(sealer, ACCEPTED, &body)
}

/// A datagram of `kind` carrying `body`, sealed.
fn sealed(sealer: &mut Sealer, kind: u8, body: &[u8]) -> Vec<u8> {
    let mut datagram = head(kind, SEQUENCE + body.len() + TAG);
    sealer.seal_onto(&mut datagram, body);
    datagram
}

/// A datagram of `kind` with room for `capacity` bytes more.
fn head(kind: u8, capacity: usize) -> Vec<u8> {
    let mut datagram = Vec::with_capacity(HEADER + capacity);
    datagram.extend_from_slice(&MAGIC);
    datagram.push(kind);
    datagram
}

/// A datagram's kind and body, or nothing for one that is not the engine's. A sealed datagram's
/// kind byte says how long its number is in its high bits (`secure`), which are not its kind.
fn opened(datagram: &[u8]) -> Option<(u8, &[u8])> {
    let rest = datagram.strip_prefix(&MAGIC)?;
    rest.split_first().map(|(&kind, body)| (kind & 0x0F, body))
}

/// The eight bytes at `at` as a number, as they were written: most significant first.
fn number(body: &[u8], at: usize) -> Option<u64> {
    let bytes: [u8; 8] = body.get(at..at + 8)?.try_into().ok()?;
    Some(u64::from_be_bytes(bytes))
}

/// An address as a cookie is bound to it: its IP as IPv6 would write it, and its port.
fn address_bytes(address: SocketAddr) -> [u8; 18] {
    let ip = match address.ip() {
        IpAddr::V4(ip) => ip.to_ipv6_mapped(),
        IpAddr::V6(ip) => ip,
    };
    let mut bytes = [0u8; 18];
    bytes[..16].copy_from_slice(&ip.octets());
    bytes[16..].copy_from_slice(&address.port().to_be_bytes());
    bytes
}

fn millis(time: Duration) -> u64 {
    u64::try_from(time.as_millis()).unwrap_or(u64::MAX)
}

/// The world's clock, in seconds since 1970 began: what a token's expiry is in.
fn unix_seconds() -> u64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map_or(0, |since| since.as_secs())
}

#[cfg(test)]
mod tests;
