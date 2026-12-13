//! The relay a game's players play through when they cannot reach its host: a host behind a home
//! router or in a browser, a player in a browser. Each side connects out to it - over UDP, or a
//! WebSocket where it has no UDP - and it passes their datagrams along, sealed between them,
//! reading none.
//!
//! Its protocol and its games are abyss-net's ([`abyss_net::relay`]); this is its sockets: UDP on a
//! port, and WebSockets on the TCP port of the same number, which a proxy in front of it may answer
//! TLS for; and, beside the engine's backend, the port its service connects to ([`service`]). One
//! thread, waiting on its UDP socket a moment at a time.

use std::io;
use std::net::{SocketAddr, UdpSocket};
use std::time::{Duration, Instant};

use abyss_net::relay::{Limits, Relay};
use abyss_net::ws::{self, WebSockets};

pub mod service;

use service::Service;

/// How long the relay waits for a datagram before it reads its WebSockets again: what a datagram over
/// a WebSocket may wait, at most, when no UDP comes.
const WAIT: Duration = Duration::from_millis(2);

/// The most datagrams read from UDP before the WebSockets are read: so a flood of UDP never keeps a
/// browser's players waiting.
const MOST_AT_ONCE: usize = 256;

/// The largest datagram read: more than a relayed one, a packet of the link's and the relay's few
/// bytes before it.
const LARGEST: usize = 2048;

/// A relay on a UDP socket and on WebSockets.
pub struct RelayServer {
    socket: UdpSocket,
    websockets: WebSockets,
    relay: Relay,
    buffer: Vec<u8>,
    /// What came over WebSockets, handed to the relay once they are read.
    arrived: Vec<(SocketAddr, Vec<u8>)>,
    started: Instant,
    service: Option<Service>,
}

impl std::fmt::Debug for RelayServer {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("RelayServer").field("relay", &self.relay).finish_non_exhaustive()
    }
}

/// Sends `datagram` to `to`: over its WebSocket for a side on one, over UDP for the rest. One the
/// system will not send is lost, as a datagram may be.
fn send(socket: &UdpSocket, websockets: &mut WebSockets, to: SocketAddr, datagram: &[u8]) {
    if ws::is_marked(&to) {
        websockets.send(to, datagram);
    } else {
        let _ = socket.send_to(datagram, to);
    }
}

impl RelayServer {
    /// A relay on `address` - `0.0.0.0:7777` for every network, port 0 for one the system picks -
    /// and on WebSockets on the TCP port of the same number, or one the system picks where that is
    /// taken; taking up to `limits`, its codes drawn from `random`.
    ///
    /// # Errors
    ///
    /// The system's, where it will not give the address.
    pub fn bind(address: SocketAddr, limits: Limits, random: &[u8; 32]) -> io::Result<Self> {
        let socket = UdpSocket::bind(address)?;
        socket.set_read_timeout(Some(WAIT))?;
        let mut tcp = socket.local_addr()?;
        let websockets = WebSockets::bind(tcp).or_else(|_| {
            tcp.set_port(0);
            WebSockets::bind(tcp)
        })?;
        Ok(Self {
            socket,
            websockets,
            relay: Relay::new(limits, random, Duration::ZERO),
            buffer: vec![0; LARGEST],
            arrived: Vec::new(),
            started: Instant::now(),
            service: None,
        })
    }

    /// The relay with its service's port at `address`: it carries a project's games only once the
    /// service that connects there allowed the project, and tells it what happens
    /// ([`service`]). Only the service may reach the address.
    ///
    /// # Errors
    ///
    /// The system's, where it will not give the address.
    pub fn with_service(self, address: SocketAddr) -> io::Result<Self> {
        let service = Service::bind(address)?;
        Ok(Self { relay: self.relay.with_service(), service: Some(service), ..self })
    }

    /// Takes each WebSocket's machine from the `X-Forwarded-For` the proxy in front of it writes:
    /// for a relay whose WebSockets only the proxy reaches.
    pub fn behind_proxy(&mut self) {
        self.websockets.behind_proxy();
    }

    /// Its service's port, where it has one.
    #[must_use]
    pub fn service(&self) -> Option<&Service> {
        self.service.as_ref()
    }

    /// Where its UDP socket listens.
    ///
    /// # Errors
    ///
    /// The system's.
    pub fn local_addr(&self) -> io::Result<SocketAddr> {
        self.socket.local_addr()
    }

    /// Where its WebSockets are listened for.
    ///
    /// # Errors
    ///
    /// The system's.
    pub fn websocket_addr(&self) -> io::Result<SocketAddr> {
        self.websockets.local_addr()
    }

    /// The relay, for its games and players.
    #[must_use]
    pub fn relay(&self) -> &Relay {
        &self.relay
    }

    /// Waits a moment for a datagram, then passes on every one that came, over UDP and WebSockets,
    /// lets go the sides that said nothing for too long, and talks with its service: what the relay
    /// does over and over.
    ///
    /// # Errors
    ///
    /// The system's, where the UDP socket can no longer be read.
    pub fn pump(&mut self) -> io::Result<()> {
        let Self { socket, websockets, relay, buffer, arrived, started, service } = self;
        relay.update(started.elapsed(), |to, datagram| send(socket, websockets, to, datagram));
        for _ in 0..MOST_AT_ONCE {
            match socket.recv_from(buffer) {
                Ok((length, from)) => relay.receive(from, &buffer[..length], |to, datagram| {
                    send(socket, websockets, to, datagram);
                }),
                Err(error)
                    if matches!(
                        error.kind(),
                        io::ErrorKind::WouldBlock | io::ErrorKind::TimedOut
                    ) =>
                {
                    break;
                }
                // A datagram sent earlier came back as unreachable (Windows): the next read goes on.
                Err(error) if error.kind() == io::ErrorKind::ConnectionReset => {}
                Err(error) => return Err(error),
            }
            relay.update(started.elapsed(), |to, datagram| send(socket, websockets, to, datagram));
        }
        let mut closed = Vec::new();
        websockets.read(
            |from, datagram| arrived.push((from, datagram.to_vec())),
            |from| {
                closed.push(from);
            },
        );
        for (from, datagram) in arrived.drain(..) {
            relay.receive(from, &datagram, |to, datagram| send(socket, websockets, to, datagram));
        }
        // A page closed is its host's game over, or its player's place let go, at once rather than
        // once it has been quiet too long.
        for from in closed {
            relay.gone(from, |to, datagram| send(socket, websockets, to, datagram));
        }
        websockets.flush();
        if let Some(service) = service {
            service.pump(relay);
        }
        Ok(())
    }
}

#[cfg(test)]
mod tests;
