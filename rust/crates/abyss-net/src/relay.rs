//! Players joining a server through a relay: what a game plays over when its players cannot reach
//! its host - one behind a home router, or in a browser, which cannot listen - or the player is in
//! a browser, which reaches only WebSockets: each side connecting out to the relay, which passes
//! their datagrams along.
//!
//! # Who does what
//!
//! - A server hosting through the relay ([`Hosting`]) asks it for a game ([`OPEN`]) until it is
//!   given one, with the [`Code`] its players join by; then it says it is still there every second
//!   ([`ALIVE`]), and goodbye as it stops ([`BYE`]).
//! - A player ([`Joining`]) asks to join the game of a code ([`JOIN`]) until it is taken or refused,
//!   then sends its datagrams to the relay ([`DATA`]), which passes each to the host with the
//!   player's place in the game ([`FROM`]); what the host sends a place ([`TO`]) reaches its player.
//! - The relay ([`Relay`]) keeps the games by code, the hosts and players by address, and lets a side
//!   go that has said nothing for [`Limits::quiet`].
//!
//! What it passes are the link's datagrams ([`crate::link`]), sealed between a player and its
//! server: the relay reads none of them, and one it changed or made up is dropped by the side it
//! reached.
//!
//! # A relayed player at its server
//!
//! A server takes each relayed player at a stand-in address ([`stand_in`]): marked as a WebSocket's
//! player's is ([`crate::ws::marked`]) but with a mark of its own, and the player's place in the
//! game for its port. A game never gives a place twice, so a player gone and one come after are
//! never taken for one.
//!
//! # Asked long, answered short
//!
//! What asks the relay for something ([`OPEN`], [`JOIN`]) is padded to [`ASK_BYTES`], longer than any
//! answer, so an address forged to make the relay answer someone else gets them less than was sent;
//! a datagram from an address the relay does not know is answered with [`CLOSED`], one byte. Codes
//! are drawn from the relay's own secret, and a machine whose codes keep finding no game is refused
//! for a while ([`Limits::misses_per_minute`]).
//!
//! # Datagrams
//!
//! A kind byte, then what the kind carries; numbers little-endian.
//!
//! | Kind | Sent by | Carries |
//! | --- | --- | --- |
//! | [`OPEN`] | a host | `ABRL`, [`VERSION`], padding to [`ASK_BYTES`] |
//! | [`JOIN`] | a player | `ABRL`, [`VERSION`], the code's six symbols, padding |
//! | [`ALIVE`] | a host | nothing |
//! | [`TO`] | a host | the player's place (`u16`), a datagram for it |
//! | [`DATA`] | a player, and the relay to one | a datagram |
//! | [`BYE`] | a host or a player | nothing |
//! | [`OPENED`] | the relay, to a host | the code's six symbols |
//! | [`JOINED`] | the relay, to a player | nothing |
//! | [`REFUSED`] | the relay | why ([`Refusal`], `u8`) |
//! | [`FROM`] | the relay, to a host | the player's place (`u16`), its datagram |
//! | [`CLOSED`] | the relay | nothing: no such game, or it ended |

use std::collections::HashMap;
use std::fmt;
use std::net::{IpAddr, Ipv6Addr, SocketAddr, SocketAddrV6};
use std::time::Duration;

use crate::error::DisconnectReason;
use crate::link::Client;
use crate::secure::derive;

/// The version of this protocol: a side of another is refused ([`Refusal::OtherVersion`]).
pub const VERSION: u8 = 1;

/// What every ask starts with after its kind, so the relay drops what is not one.
const MAGIC: [u8; 4] = *b"ABRL";

/// How long an ask is, padded: longer than any answer.
pub const ASK_BYTES: usize = 96;

/// The port a relay listens on where it is told none: UDP, and WebSockets on the TCP port of the
/// same number.
pub const DEFAULT_PORT: u16 = 7777;

/// A host asks for a game.
pub const OPEN: u8 = 1;
/// A player asks to join a game.
pub const JOIN: u8 = 2;
/// A host is still there.
pub const ALIVE: u8 = 3;
/// A host's datagram for one of its players.
pub const TO: u8 = 4;
/// A player's datagram for its host, or the host's for the player.
pub const DATA: u8 = 5;
/// A host or a player leaves.
pub const BYE: u8 = 6;
/// The relay gives a host its game.
pub const OPENED: u8 = 7;
/// The relay takes a player into a game.
pub const JOINED: u8 = 8;
/// The relay refuses what was asked.
pub const REFUSED: u8 = 9;
/// A player's datagram, given its host.
pub const FROM: u8 = 10;
/// The relay has no game for the side that sent it: none, or it ended.
pub const CLOSED: u8 = 11;

/// How many symbols a code has.
pub const CODE_LENGTH: usize = 6;

/// The symbols a code is written in: digits and capital letters, but for 0, 1, I and O, which are
/// read for each other. Thirty-two, five bits each.
const SYMBOLS: &[u8; 32] = b"23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

/// The flow label that marks a relayed player's stand-in address, which neither a UDP player's nor
/// a WebSocket's has.
const MARK: u32 = 0x524C;

/// The code a game is joined by: six symbols, such as `K7Q2MX`.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
pub struct Code([u8; CODE_LENGTH]);

impl Code {
    /// The code `text` writes, its case ignored, and spaces and dashes in it skipped; none for text
    /// that is not six of the code's symbols.
    #[must_use]
    pub fn parse(text: &str) -> Option<Self> {
        let mut symbols = [0u8; CODE_LENGTH];
        let mut count = 0;
        for byte in text.bytes().filter(|byte| !matches!(byte, b' ' | b'-')) {
            let byte = byte.to_ascii_uppercase();
            if count == CODE_LENGTH || !SYMBOLS.contains(&byte) {
                return None;
            }
            symbols[count] = byte;
            count += 1;
        }
        (count == CODE_LENGTH).then_some(Self(symbols))
    }

    /// The code as it is written.
    #[must_use]
    pub fn as_str(&self) -> &str {
        // Every symbol is ASCII.
        std::str::from_utf8(&self.0).unwrap_or_default()
    }

    /// The code of the first six bytes of `bytes`, written as it is sent; none for bytes that are not
    /// six of its symbols.
    fn read(bytes: &[u8]) -> Option<Self> {
        let symbols: [u8; CODE_LENGTH] = bytes.get(..CODE_LENGTH)?.try_into().ok()?;
        symbols.iter().all(|symbol| SYMBOLS.contains(symbol)).then_some(Self(symbols))
    }

    /// A code of five bits of `bits` a symbol.
    fn of_bits(bits: u64) -> Self {
        Self(std::array::from_fn(|at| SYMBOLS[(bits >> (5 * at)) as usize & 31]))
    }
}

impl fmt::Display for Code {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(self.as_str())
    }
}

impl fmt::Debug for Code {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(f, "Code({self})")
    }
}

/// Why the relay refused what was asked.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[repr(u8)]
pub enum Refusal {
    /// No game has the code: it never had, or the game ended.
    NoSuchGame = 1,
    /// The game has no room for another player.
    Full = 2,
    /// The relay takes no more for now: too many games, or too many asks from this machine.
    Busy = 3,
    /// The relay speaks another version of this protocol.
    OtherVersion = 4,
}

impl Refusal {
    /// The refusal of a byte the relay sent; [`Busy`](Self::Busy) for one it does not name.
    fn of(byte: u8) -> Self {
        match byte {
            1 => Self::NoSuchGame,
            2 => Self::Full,
            4 => Self::OtherVersion,
            _ => Self::Busy,
        }
    }
}

/// The address a server takes the relayed player at `place` in its game at.
#[must_use]
pub fn stand_in(place: u16) -> SocketAddr {
    SocketAddr::V6(SocketAddrV6::new(Ipv6Addr::UNSPECIFIED, place, MARK, 0))
}

/// The place in the game of the relayed player at `address`; none for an address of no relayed
/// player.
#[must_use]
pub fn place_of(address: &SocketAddr) -> Option<u16> {
    match address {
        SocketAddr::V6(address) if address.flowinfo() == MARK => Some(address.port()),
        _ => None,
    }
}

/// Writes into `frame` an ask of `kind`, with `code` where it names one, padded.
fn ask(frame: &mut Vec<u8>, kind: u8, code: Option<&Code>) {
    frame.clear();
    frame.push(kind);
    frame.extend_from_slice(&MAGIC);
    frame.push(VERSION);
    if let Some(code) = code {
        frame.extend_from_slice(&code.0);
    }
    frame.resize(ASK_BYTES, 0);
}

/// The version an ask of `datagram` speaks, and what follows it; none for a datagram that is no
/// ask, or is shorter than one is padded to.
fn asked(datagram: &[u8]) -> Option<(u8, &[u8])> {
    if datagram.len() < ASK_BYTES || datagram.get(1..5) != Some(&MAGIC[..]) {
        return None;
    }
    Some((datagram[5], &datagram[6..]))
}

/// Writes into `frame` a datagram of `kind` for or from the player at `place`.
fn placed<'a>(frame: &'a mut Vec<u8>, kind: u8, place: u16, datagram: &[u8]) -> &'a [u8] {
    frame.clear();
    frame.push(kind);
    frame.extend_from_slice(&place.to_le_bytes());
    frame.extend_from_slice(datagram);
    frame
}

/// How long a side asks again while unanswered.
const ASK_EVERY: Duration = Duration::from_millis(250);

/// What a host's relay is doing for it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum HostingStatus {
    /// Asking it for a game.
    Opening,
    /// It carries the game, which players join by its code.
    Open(Code),
    /// It refused a game.
    Refused(Refusal),
    /// It did not answer.
    NoAnswer,
    /// It no longer has the game: it started again, or took the host as gone.
    Lost,
}

/// A server's side of hosting through a relay: asking for a game, then each datagram between it and
/// a relayed player put into what the relay reads, or taken out of it. Sans-IO, as the link is: the
/// server's transport sends and reads.
#[derive(Debug)]
pub struct Hosting {
    status: HostingStatus,
    started: Duration,
    last_sent: Option<Duration>,
    frame: Vec<u8>,
}

impl Hosting {
    /// How often a host says it is still there.
    pub const ALIVE_EVERY: Duration = Duration::from_secs(1);

    /// How long a host asks for a game before it takes the relay as not answering.
    pub const GIVE_UP: Duration = Duration::from_secs(10);

    /// Hosting through a relay, asking it for a game from `now`.
    #[must_use]
    pub fn new(now: Duration) -> Self {
        Self { status: HostingStatus::Opening, started: now, last_sent: None, frame: Vec::new() }
    }

    /// What the relay is doing for it.
    #[must_use]
    pub fn status(&self) -> HostingStatus {
        self.status
    }

    /// What to send the relay at `now`: the ask for a game again while it is unanswered, and that
    /// the host is still there while it has one; none between them, and once there is no game.
    pub fn update(&mut self, now: Duration) -> Option<&[u8]> {
        let every = match self.status {
            HostingStatus::Opening if now.saturating_sub(self.started) > Self::GIVE_UP => {
                self.status = HostingStatus::NoAnswer;
                log::warn!("the relay did not answer");
                return None;
            }
            HostingStatus::Opening => ASK_EVERY,
            HostingStatus::Open(_) => Self::ALIVE_EVERY,
            _ => return None,
        };
        if self.last_sent.is_some_and(|sent| now.saturating_sub(sent) < every) {
            return None;
        }
        self.last_sent = Some(now);
        match self.status {
            HostingStatus::Opening => ask(&mut self.frame, OPEN, None),
            _ => {
                self.frame.clear();
                self.frame.push(ALIVE);
            }
        }
        Some(&self.frame)
    }

    /// Takes a datagram that came from the relay: a player's handed to `deliver` with its stand-in
    /// address, and the relay's answers kept.
    pub fn receive(&mut self, datagram: &[u8], mut deliver: impl FnMut(SocketAddr, &[u8])) {
        match (self.status, datagram) {
            (HostingStatus::Open(_), [FROM, low, high, rest @ ..]) => {
                deliver(stand_in(u16::from_le_bytes([*low, *high])), rest);
            }
            (HostingStatus::Opening, [OPENED, rest @ ..]) => {
                if let Some(code) = Code::read(rest) {
                    self.status = HostingStatus::Open(code);
                    log::info!("the relay carries the game: players join by the code {code}");
                }
            }
            (HostingStatus::Opening, [REFUSED, why, ..]) => {
                let why = Refusal::of(*why);
                self.status = HostingStatus::Refused(why);
                log::warn!("the relay refused a game: {why:?}");
            }
            (HostingStatus::Open(_), [CLOSED, ..]) => {
                self.status = HostingStatus::Lost;
                log::warn!("the relay no longer has the game");
            }
            _ => {}
        }
    }

    /// `datagram` for the relayed player at `to` as the relay reads it; none for an address of no
    /// relayed player, or no game.
    pub fn frame(&mut self, to: SocketAddr, datagram: &[u8]) -> Option<&[u8]> {
        let place = place_of(&to)?;
        matches!(self.status, HostingStatus::Open(_))
            .then(|| placed(&mut self.frame, TO, place, datagram))
    }

    /// What tells the relay the host leaves, ending its game; none where it has none.
    #[must_use]
    pub fn bye(&self) -> Option<&'static [u8]> {
        matches!(self.status, HostingStatus::Opening | HostingStatus::Open(_)).then_some(&[BYE])
    }

    /// Takes the way to the relay as gone, as a WebSocket to it that closed or never opened: a game
    /// it had is lost, and one it asked for not answered.
    pub fn cut_off(&mut self) {
        match self.status {
            HostingStatus::Opening => {
                self.status = HostingStatus::NoAnswer;
                log::warn!("the relay could not be reached");
            }
            HostingStatus::Open(_) => {
                self.status = HostingStatus::Lost;
                log::warn!("the connection to the relay was lost");
            }
            _ => {}
        }
    }
}

/// Where a player is in joining a game through a relay.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum JoiningStatus {
    /// Asking the relay to join.
    Asking,
    /// In the game: its datagrams pass to the host.
    Joined,
    /// The relay refused.
    Refused(Refusal),
    /// The relay no longer has the game: its host left, or was taken as gone.
    Closed,
}

/// A player's side of joining a game through a relay by its code: asking to join, then each datagram
/// between it and the host put into what the relay reads, or taken out of it. Sans-IO.
#[derive(Debug)]
pub struct Joining {
    code: Code,
    status: JoiningStatus,
    last_asked: Option<Duration>,
    frame: Vec<u8>,
}

impl Joining {
    /// Joining the game of `code`.
    #[must_use]
    pub fn new(code: Code) -> Self {
        Self { code, status: JoiningStatus::Asking, last_asked: None, frame: Vec::new() }
    }

    /// Where it is in joining.
    #[must_use]
    pub fn status(&self) -> JoiningStatus {
        self.status
    }

    /// Why the player's connection ends, as the relay said: refused, or the game closed; none while
    /// it asks or plays.
    #[must_use]
    pub fn ended(&self) -> Option<DisconnectReason> {
        match self.status {
            JoiningStatus::Asking | JoiningStatus::Joined => None,
            JoiningStatus::Refused(Refusal::NoSuchGame) => Some(DisconnectReason::NoSuchGame),
            JoiningStatus::Refused(Refusal::Full) => Some(DisconnectReason::ServerFull),
            JoiningStatus::Refused(Refusal::Busy) => Some(DisconnectReason::RelayBusy),
            JoiningStatus::Refused(Refusal::OtherVersion) => Some(DisconnectReason::OtherProtocol),
            JoiningStatus::Closed => Some(DisconnectReason::DisconnectedByServer),
        }
    }

    /// The ask to join to send at `now`, again while unanswered; none between them, and once
    /// answered.
    pub fn update(&mut self, now: Duration) -> Option<&[u8]> {
        if self.status != JoiningStatus::Asking
            || self.last_asked.is_some_and(|asked| now.saturating_sub(asked) < ASK_EVERY)
        {
            return None;
        }
        self.last_asked = Some(now);
        ask(&mut self.frame, JOIN, Some(&self.code));
        Some(&self.frame)
    }

    /// Takes a datagram that came from the relay: the host's datagram it carries, or none for an
    /// answer, which is kept.
    pub fn receive<'a>(&mut self, datagram: &'a [u8]) -> Option<&'a [u8]> {
        match (self.status, datagram) {
            (JoiningStatus::Joined, [DATA, rest @ ..]) => return Some(rest),
            (JoiningStatus::Asking, [JOINED, ..]) => self.status = JoiningStatus::Joined,
            (JoiningStatus::Asking, [REFUSED, why, ..]) => {
                let why = Refusal::of(*why);
                self.status = JoiningStatus::Refused(why);
                log::warn!("the relay refused to join the game {}: {why:?}", self.code);
            }
            (JoiningStatus::Joined, [CLOSED, ..]) => self.status = JoiningStatus::Closed,
            _ => {}
        }
        None
    }

    /// `datagram` for the host as the relay reads it; none until the player is in the game.
    pub fn frame(&mut self, datagram: &[u8]) -> Option<&[u8]> {
        if self.status != JoiningStatus::Joined {
            return None;
        }
        self.frame.clear();
        self.frame.push(DATA);
        self.frame.extend_from_slice(datagram);
        Some(&self.frame)
    }

    /// What tells the relay the player leaves; none where it is in no game.
    #[must_use]
    pub fn bye(&self) -> Option<&'static [u8]> {
        (self.status == JoiningStatus::Joined).then_some(&[BYE])
    }
}

/// Hands the datagram that came from the relay to `client`, what the relay said kept in `joining`,
/// and ends the client where the relay refused it or closed its game.
pub(crate) fn deliver(joining: &mut Joining, client: &mut Client, datagram: &[u8]) {
    if let Some(datagram) = joining.receive(datagram) {
        client.receive(datagram);
    }
    if let Some(reason) = joining.ended() {
        client.end(reason);
    }
}

/// What a relay takes, at most.
#[derive(Debug, Clone)]
pub struct Limits {
    /// Players in one game, its host not counted.
    pub players_per_game: usize,
    /// Games at once.
    pub games: usize,
    /// Games hosted from one machine (an IP address) at once: players behind one router share one.
    pub games_per_machine: usize,
    /// Asks to join from one machine that find no game, in a minute, before its asks are refused
    /// for the rest of it: a code is not guessed.
    pub misses_per_minute: u32,
    /// Bytes a second each player's datagrams may carry each way, over time.
    pub bytes_per_second: u32,
    /// Bytes each player's datagrams may carry each way at once, over [`bytes_per_second`](Self::bytes_per_second).
    pub burst: u32,
    /// How long a host or a player may say nothing before it is taken as gone: a host's game ends.
    pub quiet: Duration,
}

impl Default for Limits {
    fn default() -> Self {
        Self {
            players_per_game: 16,
            games: 10_000,
            games_per_machine: 16,
            misses_per_minute: 20,
            bytes_per_second: 64 * 1024,
            burst: 256 * 1024,
            quiet: Duration::from_secs(10),
        }
    }
}

/// Bytes a side may still send: filled over time to a most, taken as it sends.
#[derive(Debug)]
struct Bucket {
    bytes: f64,
    at: Duration,
}

impl Bucket {
    fn full(limits: &Limits, now: Duration) -> Self {
        Self { bytes: f64::from(limits.burst), at: now }
    }

    /// Whether `length` bytes may go at `now`, taken where they may.
    fn take(&mut self, length: usize, now: Duration, limits: &Limits) -> bool {
        let filled = now.saturating_sub(self.at).as_secs_f64() * f64::from(limits.bytes_per_second);
        self.bytes = (self.bytes + filled).min(f64::from(limits.burst));
        self.at = now;
        let length = length as f64;
        if self.bytes < length {
            return false;
        }
        self.bytes -= length;
        true
    }
}

/// A game the relay carries.
#[derive(Debug)]
struct Game {
    host: SocketAddr,
    /// Each player's address by its place.
    players: HashMap<u16, SocketAddr>,
    next_place: u16,
    heard: Duration,
    opened: Duration,
    /// Bytes passed either way, and the most players it had at once, said as it ends.
    bytes: u64,
    most_players: usize,
}

/// A player in a game the relay carries.
#[derive(Debug)]
struct Player {
    code: Code,
    place: u16,
    heard: Duration,
    /// What the player may send its host, and what the host may send it.
    up: Bucket,
    down: Bucket,
}

/// How a machine's asks to join went this minute: when it began, and how many found no game.
#[derive(Debug, Clone, Copy)]
struct Misses {
    since: Duration,
    count: u32,
}

/// A relay: the games it carries, their hosts and players by address, and what passes between them.
/// Sans-IO, as the link is: it is handed each datagram that came and the time, and hands what to send
/// to the `send` it is given.
#[derive(Debug)]
pub struct Relay {
    limits: Limits,
    secret: [u8; 32],
    drawn: u64,
    games: HashMap<Code, Game>,
    hosts: HashMap<SocketAddr, Code>,
    players: HashMap<SocketAddr, Player>,
    /// Games hosted from each machine.
    hosted: HashMap<IpAddr, usize>,
    misses: HashMap<IpAddr, Misses>,
    frame: Vec<u8>,
    now: Duration,
    last_swept: Duration,
}

impl Relay {
    /// How many machines' misses are kept at most: addresses made up by the million would otherwise
    /// fill the relay's memory.
    const MOST_MISSES: usize = 100_000;

    /// A minute: how long a machine's misses are counted together.
    const MINUTE: Duration = Duration::from_secs(60);

    /// A relay taking up to `limits`, its codes drawn from `random`, which the caller drew from the
    /// platform, its clock at `now`.
    #[must_use]
    pub fn new(limits: Limits, random: &[u8; 32], now: Duration) -> Self {
        Self {
            limits,
            secret: derive("abyss-net 1 relay secret", &[random]),
            drawn: 0,
            games: HashMap::new(),
            hosts: HashMap::new(),
            players: HashMap::new(),
            hosted: HashMap::new(),
            misses: HashMap::new(),
            frame: Vec::new(),
            now,
            last_swept: now,
        }
    }

    /// How many games it carries.
    #[must_use]
    pub fn games(&self) -> usize {
        self.games.len()
    }

    /// How many players are in its games, their hosts not counted.
    #[must_use]
    pub fn players(&self) -> usize {
        self.players.len()
    }

    /// Moves the clock on to `now`, and once a second lets go the hosts and players that said
    /// nothing for too long, telling a gone host's players its game closed through `send`.
    pub fn update(&mut self, now: Duration, mut send: impl FnMut(SocketAddr, &[u8])) {
        self.now = now;
        if now.saturating_sub(self.last_swept) < Duration::from_secs(1) {
            return;
        }
        self.last_swept = now;
        let quiet = self.limits.quiet;
        let gone: Vec<Code> = self
            .games
            .iter()
            .filter(|(_, game)| now.saturating_sub(game.heard) > quiet)
            .map(|(code, _)| *code)
            .collect();
        for code in gone {
            self.close(code, &mut send);
        }
        let left: Vec<SocketAddr> = self
            .players
            .iter()
            .filter(|(_, player)| now.saturating_sub(player.heard) > quiet)
            .map(|(address, _)| *address)
            .collect();
        for address in left {
            self.leave(address);
        }
        self.misses.retain(|_, misses| now.saturating_sub(misses.since) < Self::MINUTE);
    }

    /// Takes a datagram that came from `from`, handing what it answers or passes on to `send`.
    pub fn receive(
        &mut self,
        from: SocketAddr,
        datagram: &[u8],
        mut send: impl FnMut(SocketAddr, &[u8]),
    ) {
        let Some((&kind, rest)) = datagram.split_first() else {
            return;
        };
        match kind {
            OPEN => self.open(from, datagram, &mut send),
            JOIN => self.join(from, datagram, &mut send),
            ALIVE => match self.hosts.get(&from).and_then(|code| self.games.get_mut(code)) {
                Some(game) => game.heard = self.now,
                None => send(from, &[CLOSED]),
            },
            TO => self.pass_to_player(from, rest, &mut send),
            DATA => self.pass_to_host(from, rest, &mut send),
            BYE => {
                if let Some(code) = self.hosts.get(&from).copied() {
                    self.close(code, &mut send);
                } else {
                    self.leave(from);
                }
            }
            _ => {}
        }
    }

    /// Takes the side at `from` as gone, as though it said goodbye: one whose WebSocket closed. A
    /// host's game ends, its players told; a player's place is let go.
    pub fn gone(&mut self, from: SocketAddr, send: impl FnMut(SocketAddr, &[u8])) {
        self.receive(from, &[BYE], send);
    }

    fn open(
        &mut self,
        from: SocketAddr,
        datagram: &[u8],
        send: &mut impl FnMut(SocketAddr, &[u8]),
    ) {
        let Some((version, _)) = asked(datagram) else {
            return;
        };
        if version != VERSION {
            send(from, &[REFUSED, Refusal::OtherVersion as u8]);
            return;
        }
        // Asked again, its answer lost.
        if let Some(code) = self.hosts.get(&from) {
            let mut answer = [OPENED; 1 + CODE_LENGTH];
            answer[1..].copy_from_slice(&code.0);
            send(from, &answer);
            return;
        }
        // One socket is a host or a player, never both.
        if self.players.contains_key(&from) {
            return;
        }
        let hosted = self.hosted.get(&from.ip()).copied().unwrap_or_default();
        if self.games.len() >= self.limits.games || hosted >= self.limits.games_per_machine {
            send(from, &[REFUSED, Refusal::Busy as u8]);
            return;
        }
        let code = loop {
            self.drawn += 1;
            let bits: [u8; 8] =
                derive("abyss-net 1 relay code", &[&self.secret, &self.drawn.to_le_bytes()]);
            let code = Code::of_bits(u64::from_le_bytes(bits));
            if !self.games.contains_key(&code) {
                break code;
            }
        };
        let game = Game {
            host: from,
            players: HashMap::new(),
            next_place: 1,
            heard: self.now,
            opened: self.now,
            bytes: 0,
            most_players: 0,
        };
        self.games.insert(code, game);
        self.hosts.insert(from, code);
        *self.hosted.entry(from.ip()).or_default() += 1;
        log::info!("a game opened; {} now", self.games.len());
        let mut answer = [OPENED; 1 + CODE_LENGTH];
        answer[1..].copy_from_slice(&code.0);
        send(from, &answer);
    }

    fn join(
        &mut self,
        from: SocketAddr,
        datagram: &[u8],
        send: &mut impl FnMut(SocketAddr, &[u8]),
    ) {
        let Some((version, rest)) = asked(datagram) else {
            return;
        };
        if version != VERSION {
            send(from, &[REFUSED, Refusal::OtherVersion as u8]);
            return;
        }
        if self.hosts.contains_key(&from) {
            return;
        }
        let code = Code::read(rest);
        if let Some(player) = self.players.get(&from) {
            // Asked again, its answer lost; or asking for another game, leaving this one.
            if Some(player.code) == code {
                send(from, &[JOINED]);
                return;
            }
            self.leave(from);
        }
        let machine = from.ip();
        if self.misses.get(&machine).is_some_and(|misses| {
            misses.count >= self.limits.misses_per_minute
                && self.now.saturating_sub(misses.since) < Self::MINUTE
        }) {
            send(from, &[REFUSED, Refusal::Busy as u8]);
            return;
        }
        let Some((code, game)) = code.and_then(|code| Some(code).zip(self.games.get_mut(&code)))
        else {
            self.missed(machine);
            send(from, &[REFUSED, Refusal::NoSuchGame as u8]);
            return;
        };
        if game.players.len() >= self.limits.players_per_game || game.next_place == u16::MAX {
            send(from, &[REFUSED, Refusal::Full as u8]);
            return;
        }
        let place = game.next_place;
        game.next_place += 1;
        game.players.insert(place, from);
        game.most_players = game.most_players.max(game.players.len());
        let (up, down) =
            (Bucket::full(&self.limits, self.now), Bucket::full(&self.limits, self.now));
        self.players.insert(from, Player { code, place, heard: self.now, up, down });
        send(from, &[JOINED]);
    }

    /// Counts an ask from `machine` that found no game.
    fn missed(&mut self, machine: IpAddr) {
        if self.misses.len() >= Self::MOST_MISSES {
            self.misses.clear();
        }
        let now = self.now;
        let misses = self.misses.entry(machine).or_insert(Misses { since: now, count: 0 });
        if now.saturating_sub(misses.since) >= Self::MINUTE {
            *misses = Misses { since: now, count: 0 };
        }
        misses.count += 1;
    }

    /// A host's datagram for the player at the place it names.
    fn pass_to_player(
        &mut self,
        from: SocketAddr,
        rest: &[u8],
        send: &mut impl FnMut(SocketAddr, &[u8]),
    ) {
        let Some(game) = self.hosts.get(&from).and_then(|code| self.games.get_mut(code)) else {
            send(from, &[CLOSED]);
            return;
        };
        game.heard = self.now;
        let [low, high, datagram @ ..] = rest else {
            return;
        };
        let Some(to) = game.players.get(&u16::from_le_bytes([*low, *high])).copied() else {
            return;
        };
        let Some(player) = self.players.get_mut(&to) else {
            return;
        };
        if !player.down.take(datagram.len(), self.now, &self.limits) {
            return;
        }
        game.bytes += datagram.len() as u64;
        self.frame.clear();
        self.frame.push(DATA);
        self.frame.extend_from_slice(datagram);
        send(to, &self.frame);
    }

    /// A player's datagram for its host.
    fn pass_to_host(
        &mut self,
        from: SocketAddr,
        datagram: &[u8],
        send: &mut impl FnMut(SocketAddr, &[u8]),
    ) {
        let Some(player) = self.players.get_mut(&from) else {
            send(from, &[CLOSED]);
            return;
        };
        player.heard = self.now;
        if !player.up.take(datagram.len(), self.now, &self.limits) {
            return;
        }
        let Some(game) = self.games.get_mut(&player.code) else {
            return;
        };
        game.bytes += datagram.len() as u64;
        send(game.host, placed(&mut self.frame, FROM, player.place, datagram));
    }

    /// Ends the game of `code`, telling its players.
    fn close(&mut self, code: Code, send: &mut impl FnMut(SocketAddr, &[u8])) {
        let Some(game) = self.games.remove(&code) else {
            return;
        };
        self.hosts.remove(&game.host);
        let machine = game.host.ip();
        if let Some(hosted) = self.hosted.get_mut(&machine) {
            *hosted -= 1;
            if *hosted == 0 {
                self.hosted.remove(&machine);
            }
        }
        for address in game.players.values() {
            self.players.remove(address);
            send(*address, &[CLOSED]);
        }
        let minutes = self.now.saturating_sub(game.opened).as_secs_f64() / 60.0;
        log::info!(
            "a game closed after {minutes:.1} minutes, {} players at most, {:.1} MB passed; {} now",
            game.most_players,
            game.bytes as f64 / 1_000_000.0,
            self.games.len()
        );
    }

    /// Takes the player at `address` out of its game.
    fn leave(&mut self, address: SocketAddr) {
        let Some(player) = self.players.remove(&address) else {
            return;
        };
        if let Some(game) = self.games.get_mut(&player.code) {
            game.players.remove(&player.place);
        }
    }
}

#[cfg(test)]
mod tests;
