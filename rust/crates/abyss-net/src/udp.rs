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

use std::collections::{HashSet, VecDeque};
use std::io;
use std::net::{Ipv4Addr, Ipv6Addr, SocketAddr, UdpSocket};
use std::time::Duration;

use crate::link::{Client, Server};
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

/// A server on a UDP socket, and on WebSockets where it listens for them too
/// ([`listen_websockets`](Self::listen_websockets)), its players over either.
#[derive(Debug)]
pub struct UdpServer {
    socket: UdpSocket,
    server: Server,
    buffer: Vec<u8>,
    held: Held,
    refusals: Refusals,
    #[cfg(not(target_arch = "wasm32"))]
    websockets: Option<WebSockets>,
}

/// Sends `datagram` to `to`: over its WebSocket for a player on one, over UDP for the rest.
#[cfg(not(target_arch = "wasm32"))]
fn route(
    socket: &UdpSocket,
    refusals: &mut Refusals,
    websockets: &mut Option<WebSockets>,
    to: SocketAddr,
    datagram: &[u8],
) {
    match websockets {
        Some(websockets) if crate::ws::is_marked(&to) => websockets.send(to, datagram),
        _ => {
            refusals.send(socket, to, datagram);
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
            socket,
            server,
            buffer: vec![0; LARGEST],
            held: Held::new(seed()),
            refusals: Refusals::default(),
            #[cfg(not(target_arch = "wasm32"))]
            websockets: None,
        })
    }

    /// Listens for WebSockets too, on the TCP port of the UDP socket's number, or one the system
    /// picks where that is taken: where a browser's players join, a page having no UDP. Where it
    /// listens.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no TCP port at all.
    #[cfg(not(target_arch = "wasm32"))]
    pub fn listen_websockets(&mut self) -> io::Result<SocketAddr> {
        let mut address = self.socket.local_addr()?;
        let websockets = WebSockets::bind(address).or_else(|_| {
            address.set_port(0);
            WebSockets::bind(address)
        })?;
        let listening = websockets.local_addr()?;
        self.websockets = Some(websockets);
        Ok(listening)
    }

    /// Makes its sending `conditions`: a worse network, or with the default, the network as it is,
    /// what is held sent at once.
    pub fn simulate(&mut self, conditions: Conditions) {
        #[cfg(not(target_arch = "wasm32"))]
        {
            let Self { socket, refusals, websockets, held, .. } = self;
            held.make(conditions, |to, datagram| route(socket, refusals, websockets, to, datagram));
            if let Some(websockets) = websockets {
                websockets.flush();
            }
        }
        #[cfg(target_arch = "wasm32")]
        {
            let Self { socket, refusals, held, .. } = self;
            held.make(conditions, |to, datagram| {
                refusals.send(socket, to, datagram);
            });
        }
    }

    /// Where the socket listens: the port the system picked, where it was asked to.
    ///
    /// # Errors
    ///
    /// The system's.
    pub fn local_addr(&self) -> io::Result<SocketAddr> {
        self.socket.local_addr()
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
        self.server.advance(now);
        #[cfg(not(target_arch = "wasm32"))]
        if let Some(websockets) = &mut self.websockets {
            let server = &mut self.server;
            websockets.read(|from, datagram| server.receive(from, datagram));
        }
        loop {
            match self.socket.recv_from(&mut self.buffer) {
                Ok((length, from)) => self.server.receive(from, &self.buffer[..length]),
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => return Ok(()),
                Err(error) if error.kind() == io::ErrorKind::ConnectionReset => {}
                Err(error) => return Err(error),
            }
        }
    }

    /// Moves the server's clock on to `now` and sends what it packed: what a frame does last. A
    /// datagram the system will not send is said in the log and dropped, as a lost one.
    pub fn write(&mut self, now: Duration) {
        self.server.update(now);
        #[cfg(not(target_arch = "wasm32"))]
        {
            let Self { socket, refusals, websockets, held, server, .. } = self;
            held.pass(now, server.take_datagrams(), |to, datagram| {
                route(socket, refusals, websockets, to, datagram);
            });
            if let Some(websockets) = websockets {
                websockets.flush();
            }
        }
        #[cfg(target_arch = "wasm32")]
        {
            let Self { socket, refusals, held, server, .. } = self;
            held.pass(now, server.take_datagrams(), |to, datagram| {
                refusals.send(socket, to, datagram);
            });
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

/// A player on a UDP socket, talking to one server.
#[derive(Debug)]
pub struct UdpClient {
    socket: UdpSocket,
    client: Client,
    server: SocketAddr,
    buffer: Vec<u8>,
    held: Held,
    refusals: Refusals,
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
        })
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
                    self.client.receive(&self.buffer[..length]);
                }
                Ok(_) => {}
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => return Ok(()),
                Err(error) if error.kind() == io::ErrorKind::ConnectionReset => {}
                Err(error) => return Err(error),
            }
        }
    }

    /// Moves the player's clock on to `now` and sends what it packed: what a frame does last.
    pub fn write(&mut self, now: Duration) {
        self.client.update(now);
        let mut sent = Vec::new();
        let Self { socket, client, server, held, refusals, .. } = self;
        let datagrams = client.take_datagrams().map(|datagram| (*server, datagram));
        held.pass(now, datagrams, |to, datagram| sent.push(refusals.send(socket, to, datagram)));
        self.tell(&sent);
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
}
