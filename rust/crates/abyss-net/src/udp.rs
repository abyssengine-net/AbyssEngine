//! Datagrams over UDP: a [`Server`] or a [`Client`] on a socket of its own, read and written once a
//! frame without waiting.
//!
//! # A reset that is not one
//!
//! On Windows a UDP socket's read fails with `ConnectionReset` when a datagram it sent earlier came
//! back as unreachable - a player's game closed while the server still wrote to it (WSAECONNRESET,
//! "the remote host was unreachable" for a datagram socket). Nothing is broken, and the next read
//! goes on, so the read loop does.
//!
//! # A system that will not send
//!
//! The system may refuse a datagram: no way to its address, or on iOS a game the player has not
//! let onto the local network, which it refuses while it asks them too (`EHOSTUNREACH` either way).
//! Each address refused is said in the log once, and again once its datagrams go, not once a
//! datagram. A player's transport tells its [`Client`] whether they went
//! ([`Client::sent`]), so it waits for the player's answer and says why it ended.
//!
//! # A worse network, on purpose
//!
//! [`Conditions`] make a socket's sending worse than the network is, to try a game as players far
//! away play it on one machine: each datagram held for a while before it goes, and a share of them
//! lost, as the dice say.
//!
//! # Through a relay
//!
//! A server may host through a relay as well ([`UdpServer::host_through`]), from the same socket:
//! what comes from the relay's address is the relay's, and what goes to a relayed player goes to
//! the relay. A player joins a game there by its code ([`UdpClient::join_code`]). See
//! [`crate::relay`].

use std::collections::{HashSet, VecDeque};
use std::io;
use std::net::{Ipv4Addr, Ipv6Addr, SocketAddr, UdpSocket};
use std::time::Duration;

use crate::link::{Client, Server};
use crate::relay::{self, Code, HostKey, Hosting, HostingStatus, Joining, Project};
#[cfg(not(target_arch = "wasm32"))]
use crate::ws::WebSockets;

/// The largest datagram read: more than any the engine sends, a packet of 1,400 bytes and its
/// header ([`crate::link`]).
const LARGEST: usize = 1500;

/// A network worse than the one there is: what a socket's sending is made, to try a game on one
/// machine as players far away would play it. The default is the network as it is.
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct Conditions {
    /// How long each datagram sent is held before it goes.
    pub delay: Duration,
    /// The share of datagrams sent that are lost, 0 to 1.
    pub loss: f32,
}

/// What [`Conditions`] make of a socket's sending: the datagrams held, each with when it goes and
/// where, and the dice that lose some.
#[derive(Debug)]
pub(crate) struct Held {
    conditions: Conditions,
    waiting: VecDeque<(Duration, SocketAddr, Vec<u8>)>,
    dice: u64,
}

impl Held {
    pub(crate) fn new(seed: u64) -> Self {
        // xorshift has no state of zero.
        Self { conditions: Conditions::default(), waiting: VecDeque::new(), dice: seed | 1 }
    }

    /// Sends `datagrams`, given `now`, as the conditions say - those lost left out, the rest held
    /// for the delay - and those held that are due; all in the order given.
    pub(crate) fn pass(
        &mut self,
        now: Duration,
        datagrams: impl IntoIterator<Item = (SocketAddr, Vec<u8>)>,
        mut send: impl FnMut(SocketAddr, &[u8]),
    ) {
        for (to, datagram) in datagrams {
            if self.lost() {
                continue;
            }
            if self.conditions.delay.is_zero() && self.waiting.is_empty() {
                send(to, &datagram);
            } else {
                self.waiting.push_back((now + self.conditions.delay, to, datagram));
            }
        }
        while self.waiting.front().is_some_and(|(due, ..)| *due <= now) {
            if let Some((_, to, datagram)) = self.waiting.pop_front() {
                send(to, &datagram);
            }
        }
    }

    /// Whether the next datagram is lost.
    fn lost(&mut self) -> bool {
        if self.conditions.loss <= 0.0 {
            return false;
        }
        self.dice ^= self.dice << 13;
        self.dice ^= self.dice >> 7;
        self.dice ^= self.dice << 17;
        let roll = (self.dice >> 11) as f64 / (1u64 << 53) as f64;
        roll < f64::from(self.conditions.loss)
    }

    /// Makes the network `conditions`; with no delay, what is held goes at once.
    pub(crate) fn make(&mut self, conditions: Conditions, mut send: impl FnMut(SocketAddr, &[u8])) {
        self.conditions = conditions;
        if conditions.delay.is_zero() {
            for (_, to, datagram) in self.waiting.drain(..) {
                send(to, &datagram);
            }
        }
    }
}

/// What became of a datagram handed to the system.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Sent {
    /// It went.
    Went,
    /// The system refuses to send to its address (see the module's notes).
    Refused,
    /// It was not sent for another reason, such as a full buffer: lost, as a datagram can be.
    Dropped,
}

/// The addresses the system will not send to, each said in the log once until a datagram to it
/// goes again.
#[derive(Debug, Default)]
struct Refusals {
    addresses: HashSet<SocketAddr>,
}

impl Refusals {
    /// The most addresses kept: a server's players gone and never back would grow it for good, and
    /// one said twice costs only a line.
    const MOST: usize = 256;

    /// Sends `datagram` to `to` on `socket`; one the system will not send is dropped, as a lost one.
    fn send(&mut self, socket: &UdpSocket, to: SocketAddr, datagram: &[u8]) -> Sent {
        let (sent, said) = self.note(to, socket.send_to(datagram, to));
        match said {
            Some(Said::NotSent(error)) => log::warn!("datagrams to {to} are not sent: {error}"),
            Some(Said::GoAgain) => log::info!("datagrams to {to} go again"),
            None => {}
        }
        sent
    }

    /// What became of a datagram to `to`, by what the system said, and what is to be said of it.
    fn note(&mut self, to: SocketAddr, result: io::Result<usize>) -> (Sent, Option<Said>) {
        match result {
            Ok(_) => (Sent::Went, self.addresses.remove(&to).then_some(Said::GoAgain)),
            Err(error) => {
                let sent = match error.kind() {
                    io::ErrorKind::HostUnreachable
                    | io::ErrorKind::NetworkUnreachable
                    | io::ErrorKind::PermissionDenied => Sent::Refused,
                    _ => Sent::Dropped,
                };
                if self.addresses.len() >= Self::MOST {
                    self.addresses.clear();
                }
                (sent, self.addresses.insert(to).then_some(Said::NotSent(error)))
            }
        }
    }
}

/// What the log is to say of an address's datagrams.
#[derive(Debug)]
enum Said {
    /// The first not sent since they last went, and why.
    NotSent(io::Error),
    /// They go again.
    GoAgain,
}

/// A seed for the dice, different each run.
fn seed() -> u64 {
    std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_or(0x9E37_79B9_7F4A_7C15, |since| since.as_nanos() as u64)
}

/// A port number drawn from the dynamic ports, 49152 to 65535 (RFC 6335), which Windows and macOS
/// pick from too and any system lets a program bind. A fresh `RandomState`'s keys are std's draw
/// from the system's randomness, moved on by each one made, where the clock would give two draws in
/// one of its ticks the same number; it need not be a number nobody can guess.
#[cfg(not(target_arch = "wasm32"))]
fn dynamic_port() -> u16 {
    use std::hash::BuildHasher;
    const FIRST: u16 = 49152;
    let drawn = std::collections::hash_map::RandomState::new().hash_one(());
    FIRST + (drawn % u64::from(u16::MAX - FIRST + 1)) as u16
}

/// A server on a UDP socket, and on WebSockets where it listens for them too
/// ([`listen_websockets`](Self::listen_websockets)), and through a relay where it hosts through one
/// ([`host_through`](Self::host_through)): its players over any of them.
#[derive(Debug)]
pub struct UdpServer {
    server: Server,
    buffer: Vec<u8>,
    held: Held,
    outlets: Outlets,
    /// Whether the system picked its socket's port and nothing has crossed it yet: a socket that may
    /// still be swapped for another the system picks, as no player has seen it.
    fresh: bool,
}

/// Where a server's datagrams go out: its UDP socket, its WebSockets, its relay.
#[derive(Debug)]
struct Outlets {
    socket: UdpSocket,
    refusals: Refusals,
    #[cfg(not(target_arch = "wasm32"))]
    websockets: Option<WebSockets>,
    /// The relay it hosts through, at its address.
    relay: Option<(SocketAddr, Hosting)>,
}

impl Outlets {
    /// Sends `datagram` to `to`: through the relay for a relayed player, over its WebSocket for a
    /// player on one, over UDP for the rest.
    fn send(&mut self, to: SocketAddr, datagram: &[u8]) {
        if relay::place_of(&to).is_some() {
            if let Some((relay, hosting)) = &mut self.relay
                && let Some(framed) = hosting.frame(to, datagram)
            {
                self.refusals.send(&self.socket, *relay, framed);
            }
            return;
        }
        #[cfg(not(target_arch = "wasm32"))]
        if let Some(websockets) = &mut self.websockets
            && crate::ws::is_marked(&to)
        {
            websockets.send(to, datagram);
            return;
        }
        self.refusals.send(&self.socket, to, datagram);
    }

    /// Writes what the WebSockets hold unsent.
    fn flush(&mut self) {
        #[cfg(not(target_arch = "wasm32"))]
        if let Some(websockets) = &mut self.websockets {
            websockets.flush();
        }
    }
}

impl UdpServer {
    /// `server` on a socket at `address`: `0.0.0.0:7777` for every network on port 7777, port 0
    /// for one the system picks.
    ///
    /// # Errors
    ///
    /// The system's, where it will not give the address: one in use, or not this machine's.
    pub fn bind(address: SocketAddr, server: Server) -> io::Result<Self> {
        let socket = UdpSocket::bind(address)?;
        socket.set_nonblocking(true)?;
        Ok(Self {
            server,
            buffer: vec![0; LARGEST],
            held: Held::new(seed()),
            outlets: Outlets {
                socket,
                refusals: Refusals::default(),
                #[cfg(not(target_arch = "wasm32"))]
                websockets: None,
                relay: None,
            },
            fresh: address.port() == 0,
        })
    }

    /// Listens for WebSockets too, on the TCP port of the UDP socket's number: where a browser's
    /// players join, a page having no UDP. A port the system picked whose TCP port is taken moves to
    /// a number drawn from the dynamic ports where both are free, so a browser's players find the
    /// game where its other players do; a port named whose TCP port is taken, or one no draw freed,
    /// listens on a TCP port the system picks. Where it listens.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no TCP port at all, or will not make a socket nonblocking.
    #[cfg(not(target_arch = "wasm32"))]
    pub fn listen_websockets(&mut self) -> io::Result<SocketAddr> {
        // Enough that ports taken, by other programs or in the blocks a system keeps, never outlast them.
        const DRAWS: usize = 16;
        let mut address = self.outlets.socket.local_addr()?;
        let mut websockets = WebSockets::bind(address);
        // Drawn rather than picked again by the system: Windows picks ports in order, and keeps
        // blocks of a hundred TCP ports, and of UDP ports, for Hyper-V and WSL that its picks of
        // the other kind do not avoid, so the picks after one in such a block are in it too.
        for _ in 1..DRAWS {
            if websockets.is_ok() || !self.fresh {
                break;
            }
            let drawn = SocketAddr::new(address.ip(), dynamic_port());
            let Ok(socket) = UdpSocket::bind(drawn) else {
                continue;
            };
            websockets = WebSockets::bind(drawn);
            if websockets.is_ok() {
                socket.set_nonblocking(true)?;
                self.outlets.socket = socket;
            }
        }
        let websockets = websockets.or_else(|_| {
            address.set_port(0);
            WebSockets::bind(address)
        })?;
        let listening = websockets.local_addr()?;
        self.outlets.websockets = Some(websockets);
        Ok(listening)
    }

    /// Hosts a game of `project` through the relay at `relay` too, from `now`: asks it for a game,
    /// whose code players join by ([`relaying`](Self::relaying)), from the same socket.
    pub fn host_through(&mut self, relay: SocketAddr, project: Project, now: Duration) {
        self.outlets.relay = Some((relay, Hosting::new(now, project)));
    }

    /// What its relay is doing for it; none where it hosts through none.
    #[must_use]
    pub fn relaying(&self) -> Option<HostingStatus> {
        self.outlets.relay.as_ref().map(|(_, hosting)| hosting.status())
    }

    /// The key its relay gave it with its game ([`Hosting::key`]); none until it has one.
    #[must_use]
    pub fn relay_key(&self) -> Option<HostKey> {
        self.outlets.relay.as_ref().and_then(|(_, hosting)| hosting.key())
    }

    /// Tells its relay it leaves, ending its game there; nothing where it hosts through none.
    pub fn leave_relay(&mut self) {
        self.fresh = false;
        let Outlets { socket, refusals, relay, .. } = &mut self.outlets;
        if let Some((at, hosting)) = relay.take()
            && let Some(bye) = hosting.bye()
        {
            refusals.send(socket, at, bye);
        }
    }

    /// Makes its sending `conditions`: a worse network, or with the default, the network as it is,
    /// what is held sent at once.
    pub fn simulate(&mut self, conditions: Conditions) {
        self.fresh = false;
        let outlets = &mut self.outlets;
        self.held.make(conditions, |to, datagram| outlets.send(to, datagram));
        outlets.flush();
    }

    /// Where the socket listens: the port the system picked, where it was asked to.
    ///
    /// # Errors
    ///
    /// The system's.
    pub fn local_addr(&self) -> io::Result<SocketAddr> {
        self.outlets.socket.local_addr()
    }

    /// The server, for what is sent and what arrived.
    pub fn server(&mut self) -> &mut Server {
        &mut self.server
    }

    /// Moves the server's clock on to `now`, then reads every datagram waiting and hands it to the
    /// server: what a frame does first.
    ///
    /// # Errors
    ///
    /// The system's, where the socket can no longer be read.
    pub fn read(&mut self, now: Duration) -> io::Result<()> {
        self.fresh = false;
        self.server.advance(now);
        let Self { server, buffer, outlets, .. } = self;
        #[cfg(not(target_arch = "wasm32"))]
        if let Some(websockets) = &mut outlets.websockets {
            // A player whose WebSocket closed is let go by its goodbye, or by its silence.
            websockets.read(|from, datagram| server.receive(from, datagram), |_| {});
        }
        loop {
            match outlets.socket.recv_from(buffer) {
                Ok((length, from)) => match &mut outlets.relay {
                    Some((relay, hosting)) if from == *relay => {
                        hosting.receive(&buffer[..length], |from, datagram| {
                            server.receive(from, datagram);
                        });
                    }
                    _ => server.receive(from, &buffer[..length]),
                },
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => return Ok(()),
                Err(error) if error.kind() == io::ErrorKind::ConnectionReset => {}
                Err(error) => return Err(error),
            }
        }
    }

    /// Moves the server's clock on to `now` and sends what it packed, and what its relay is to be
    /// asked: what a frame does last. A datagram the system will not send is said in the log and
    /// dropped, as a lost one.
    pub fn write(&mut self, now: Duration) {
        self.fresh = false;
        self.server.update(now);
        let Self { server, held, outlets, .. } = self;
        if let Some((relay, hosting)) = &mut outlets.relay
            && let Some(ask) = hosting.update(now)
        {
            outlets.refusals.send(&outlets.socket, *relay, ask);
        }
        held.pass(now, server.take_datagrams(), |to, datagram| outlets.send(to, datagram));
        outlets.flush();
    }

    /// Reads, then moves the clock on and sends: a frame with nothing in between.
    ///
    /// # Errors
    ///
    /// As [`read`](Self::read).
    pub fn pump(&mut self, now: Duration) -> io::Result<()> {
        self.read(now)?;
        self.write(now);
        Ok(())
    }
}

/// A player on a UDP socket, talking to one server, or to a relay it joined a game of by its code.
#[derive(Debug)]
pub struct UdpClient {
    socket: UdpSocket,
    client: Client,
    /// The server's address, or the relay's.
    server: SocketAddr,
    buffer: Vec<u8>,
    held: Held,
    refusals: Refusals,
    relay: Option<Joining>,
}

impl UdpClient {
    /// `client` on a socket of its own, the system's pick of port, talking to `server`.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no socket.
    pub fn connect(server: SocketAddr, client: Client) -> io::Result<Self> {
        // On this computer alone for a server on it, which no firewall asks about, as Windows'
        // does of a socket open to the network; on every address for one elsewhere.
        let any: SocketAddr = match server {
            SocketAddr::V4(at) if at.ip().is_loopback() => (Ipv4Addr::LOCALHOST, 0).into(),
            SocketAddr::V6(at) if at.ip().is_loopback() => (Ipv6Addr::LOCALHOST, 0).into(),
            SocketAddr::V4(_) => (Ipv4Addr::UNSPECIFIED, 0).into(),
            SocketAddr::V6(_) => (Ipv6Addr::UNSPECIFIED, 0).into(),
        };
        let socket = UdpSocket::bind(any)?;
        socket.set_nonblocking(true)?;
        Ok(Self {
            socket,
            client,
            server,
            buffer: vec![0; LARGEST],
            held: Held::new(seed()),
            refusals: Refusals::default(),
            relay: None,
        })
    }

    /// `client` joining the game of `code` through the relay at `relay`, on a socket of its own.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no socket.
    pub fn join_code(relay: SocketAddr, code: Code, client: Client) -> io::Result<Self> {
        let mut joining = Self::connect(relay, client)?;
        joining.relay = Some(Joining::new(code));
        Ok(joining)
    }

    /// Makes its sending `conditions`: a worse network, or with the default, the network as it is,
    /// what is held sent at once.
    pub fn simulate(&mut self, conditions: Conditions) {
        let mut sent = Vec::new();
        let Self { socket, refusals, held, .. } = self;
        held.make(conditions, |to, datagram| sent.push(refusals.send(socket, to, datagram)));
        self.tell(&sent);
    }

    /// Tells the player what the system did with what was just sent: whether any of it went, or
    /// the system refused it all.
    fn tell(&mut self, sent: &[Sent]) {
        if sent.contains(&Sent::Went) {
            self.client.sent(true);
        } else if sent.contains(&Sent::Refused) {
            self.client.sent(false);
        }
    }

    /// The player, for what is sent and what arrived.
    pub fn client(&mut self) -> &mut Client {
        &mut self.client
    }

    /// Moves the player's clock on to `now`, then reads every datagram waiting from the server -
    /// anything from anywhere else is dropped - and hands it to the player: what a frame does
    /// first.
    ///
    /// # Errors
    ///
    /// The system's, where the socket can no longer be read.
    pub fn read(&mut self, now: Duration) -> io::Result<()> {
        self.client.advance(now);
        loop {
            match self.socket.recv_from(&mut self.buffer) {
                Ok((length, from)) if from == self.server => {
                    let datagram = &self.buffer[..length];
                    match &mut self.relay {
                        Some(joining) => relay::deliver(joining, &mut self.client, datagram),
                        None => self.client.receive(datagram),
                    }
                }
                Ok(_) => {}
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => return Ok(()),
                Err(error) if error.kind() == io::ErrorKind::ConnectionReset => {}
                Err(error) => return Err(error),
            }
        }
    }

    /// Moves the player's clock on to `now` and sends what it packed, and what its relay is to be
    /// asked: what a frame does last.
    pub fn write(&mut self, now: Duration) {
        self.client.update(now);
        let mut sent = Vec::new();
        let Self { socket, client, server, held, refusals, relay, .. } = self;
        if let Some(ask) = relay.as_mut().and_then(|joining| joining.update(now)) {
            sent.push(refusals.send(socket, *server, ask));
        }
        let datagrams = client.take_datagrams().filter_map(|datagram| match relay {
            Some(joining) => joining.frame(&datagram).map(<[u8]>::to_vec),
            None => Some(datagram),
        });
        let datagrams = datagrams.map(|datagram| (*server, datagram));
        held.pass(now, datagrams, |to, datagram| sent.push(refusals.send(socket, to, datagram)));
        self.tell(&sent);
    }

    /// Tells the relay it joined a game through that it leaves; nothing where it joined none.
    pub fn leave_relay(&mut self) {
        if let Some(bye) = self.relay.take().as_ref().and_then(Joining::bye) {
            self.refusals.send(&self.socket, self.server, bye);
        }
    }

    /// Reads, then moves the clock on and sends: a frame with nothing in between.
    ///
    /// # Errors
    ///
    /// As [`read`](Self::read).
    pub fn pump(&mut self, now: Duration) -> io::Result<()> {
        self.read(now)?;
        self.write(now);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use std::time::Instant;

    use super::*;

    /// Held datagrams go once their delay is over, in order; with no delay, at once; a share of them
    /// lost as the loss says; and what is held goes at once as the delay is taken away.
    #[test]
    fn conditions_hold_and_lose_what_is_sent() {
        let to: SocketAddr = (Ipv4Addr::LOCALHOST, 1).into();
        let mut held = Held::new(7);
        let mut sent = Vec::new();
        held.pass(Duration::ZERO, [(to, vec![1])], |_, datagram| sent.push(datagram[0]));
        assert_eq!(sent, [1]);

        held.make(Conditions { delay: Duration::from_millis(100), loss: 0.0 }, |_, _| {});
        held.pass(Duration::from_millis(10), [(to, vec![2]), (to, vec![3])], |_, datagram| {
            sent.push(datagram[0])
        });
        held.pass(Duration::from_millis(50), [(to, vec![4])], |_, datagram| sent.push(datagram[0]));
        assert_eq!(sent, [1]);
        held.pass(Duration::from_millis(110), [], |_, datagram| sent.push(datagram[0]));
        assert_eq!(sent, [1, 2, 3]);
        held.make(Conditions::default(), |_, datagram| sent.push(datagram[0]));
        assert_eq!(sent, [1, 2, 3, 4]);

        held.make(Conditions { delay: Duration::ZERO, loss: 0.25 }, |_, _| {});
        let mut arrived = 0;
        let many = (0..4000).map(|_| (to, vec![0]));
        held.pass(Duration::from_secs(1), many, |_, _| arrived += 1);
        assert!((2800..3200).contains(&arrived), "{arrived} of 4000 arrived");
    }

    /// An address the system will not send to is said once, not once a datagram, and again once
    /// its datagrams go; a refusal is told apart from a datagram merely dropped.
    #[test]
    fn a_refused_address_is_said_once_until_it_goes_again() {
        let (to, other): (SocketAddr, SocketAddr) =
            ((Ipv4Addr::new(192, 168, 0, 20), 7777).into(), (Ipv4Addr::LOCALHOST, 7777).into());
        let refused = || Err(io::Error::from(io::ErrorKind::HostUnreachable));
        let mut refusals = Refusals::default();

        let (sent, said) = refusals.note(to, refused());
        assert_eq!(sent, Sent::Refused);
        assert!(matches!(said, Some(Said::NotSent(_))));
        for _ in 0..100 {
            assert!(matches!(refusals.note(to, refused()), (Sent::Refused, None)));
        }
        assert!(matches!(refusals.note(other, refused()), (Sent::Refused, Some(_))), "its own");

        assert!(matches!(refusals.note(to, Ok(40)), (Sent::Went, Some(Said::GoAgain))));
        assert!(matches!(refusals.note(to, Ok(40)), (Sent::Went, None)));
        assert!(matches!(refusals.note(to, refused()), (Sent::Refused, Some(_))), "said again");

        let full = Err(io::Error::from(io::ErrorKind::WouldBlock));
        assert!(matches!(refusals.note(other, full), (Sent::Dropped, None)));
    }

    use crate::DefaultChannel;
    use crate::link::{ClientStatus, LinkSetup, ServerEvent};

    /// A server and a player on this machine's own network, on real sockets: the player joins,
    /// messages cross both ways, and leaving is told.
    #[test]
    fn a_player_on_this_machine_joins_and_talks() {
        let setup = LinkSetup { protocol: 42, ..LinkSetup::default() };
        let started = Instant::now();
        let mut server = UdpServer::bind(
            (Ipv4Addr::LOCALHOST, 0).into(),
            Server::new(setup.clone(), 4, None, &[1; 32], Duration::ZERO),
        )
        .unwrap();
        let address = server.local_addr().unwrap();
        let mut client =
            UdpClient::connect(address, Client::new(setup, &[9; 32], Duration::ZERO)).unwrap();
        // On this computer's own address, as its server is: no firewall asks about it.
        assert!(client.socket.local_addr().unwrap().ip().is_loopback());
        let channel: u8 = DefaultChannel::ReliableOrdered.into();

        let pump = |server: &mut UdpServer, client: &mut UdpClient| {
            let now = started.elapsed();
            client.pump(now).unwrap();
            server.pump(now).unwrap();
            std::thread::sleep(Duration::from_millis(2));
        };

        while client.client().status() == ClientStatus::Connecting {
            assert!(started.elapsed() < Duration::from_secs(5), "the server did not answer");
            pump(&mut server, &mut client);
        }
        assert_eq!(client.client().status(), ClientStatus::Connected(1));
        assert_eq!(server.server().take_event(), Some(ServerEvent::Connected(1)));

        client.client().send(channel, &b"ping"[..]);
        let ping = loop {
            pump(&mut server, &mut client);
            if let Some(message) = server.server().receive_message(1, channel) {
                break message;
            }
            assert!(started.elapsed() < Duration::from_secs(5), "the ping did not arrive");
        };
        assert_eq!(&ping[..], b"ping");

        server.server().send(1, channel, &b"pong"[..]);
        let pong = loop {
            pump(&mut server, &mut client);
            if let Some(message) = client.client().receive_message(channel) {
                break message;
            }
            assert!(started.elapsed() < Duration::from_secs(5), "the pong did not arrive");
        };
        assert_eq!(&pong[..], b"pong");

        client.client().disconnect();
        pump(&mut server, &mut client);
        pump(&mut server, &mut client);
        assert_eq!(server.server().client_count(), 0);
    }

    /// A port the system picked whose TCP port of the same number is taken is drawn again, so its
    /// WebSockets listen on its number; a port named, or one datagrams have crossed, keeps its
    /// number, its WebSockets listening on another.
    #[test]
    fn websockets_listen_on_the_number_of_a_picked_port() {
        let server = || Server::new(LinkSetup::default(), 4, None, &[1; 32], Duration::ZERO);

        let (mut picked, first, taken) = picked_with_its_tcp_port_held(server);
        let listening = picked.listen_websockets().unwrap();
        let now = picked.local_addr().unwrap();
        assert_ne!(now, first, "picked again");
        assert_eq!(listening.port(), now.port());

        // The socket it gave up is closed, so the number can be named.
        let mut named = UdpServer::bind(first, server()).unwrap();
        let elsewhere = named.listen_websockets().unwrap();
        assert_eq!(named.local_addr().unwrap(), first);
        assert_ne!(elsewhere.port(), first.port());

        let (mut used, kept, _also_taken) = picked_with_its_tcp_port_held(server);
        used.pump(Duration::ZERO).unwrap();
        assert_ne!(used.listen_websockets().unwrap().port(), kept.port());
        assert_eq!(used.local_addr().unwrap(), kept);
        drop(taken);
    }

    /// A server on a port the system picked, its address, and the TCP port of the same number,
    /// held here: one another socket of this machine's holds by chance may be let go while a
    /// test still counts on it being taken, as tests running beside it bind and close ports.
    fn picked_with_its_tcp_port_held(
        server: impl Fn() -> Server,
    ) -> (UdpServer, SocketAddr, std::net::TcpListener) {
        for _ in 0..100 {
            let picked = UdpServer::bind((Ipv4Addr::LOCALHOST, 0).into(), server()).unwrap();
            let address = picked.local_addr().unwrap();
            if let Ok(held) = std::net::TcpListener::bind(address) {
                return (picked, address, held);
            }
        }
        panic!("no port picked had its TCP port free");
    }

    /// Windows picks UDP ports in order, and keeps blocks of a hundred TCP ports for Hyper-V and
    /// WSL (`netsh interface ipv4 show excludedportrange protocol=tcp`) that its UDP picks do not
    /// avoid: a port picked in such a block, picked again in order, finds the next numbers in it
    /// too. Here the numbers after the one picked are taken, as such a block's are.
    #[test]
    fn websockets_listen_on_the_number_of_a_picked_port_past_a_block_of_taken_ones() {
        let server = Server::new(LinkSetup::default(), 4, None, &[1; 32], Duration::ZERO);
        let mut picked = UdpServer::bind((Ipv4Addr::LOCALHOST, 0).into(), server).unwrap();
        let first = picked.local_addr().unwrap().port();
        let _taken: Vec<_> = (first..=first.saturating_add(100))
            .filter_map(|port| std::net::TcpListener::bind((Ipv4Addr::LOCALHOST, port)).ok())
            .collect();

        let listening = picked.listen_websockets().unwrap();
        assert_eq!(listening.port(), picked.local_addr().unwrap().port());
    }
}
