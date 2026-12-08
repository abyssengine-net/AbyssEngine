//! Datagrams over UDP: a [`Server`] or a [`Client`] on a socket of its own, read and written once a
//! frame without waiting.
//!
//! # A reset that is not one
//!
//! On Windows a UDP socket's read fails with `ConnectionReset` when a datagram it sent earlier came
//! back as unreachable - a player's game closed while the server still wrote to it (WSAECONNRESET,
//! "the remote host was unreachable" for a datagram socket). Nothing is broken, and the next read
//! goes on, so the read loop does.

use std::io;
use std::net::{Ipv4Addr, Ipv6Addr, SocketAddr, UdpSocket};
use std::time::Duration;

use crate::link::{Client, Server};

/// The largest datagram read: more than any the engine sends, a packet of 1,400 bytes and its
/// header ([`crate::link`]).
const LARGEST: usize = 1500;

/// A server on a UDP socket.
#[derive(Debug)]
pub struct UdpServer {
    socket: UdpSocket,
    server: Server,
    buffer: Vec<u8>,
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
        Ok(Self { socket, server, buffer: vec![0; LARGEST] })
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
        for (to, datagram) in self.server.take_datagrams() {
            if let Err(error) = self.socket.send_to(&datagram, to) {
                log::warn!("a datagram to {to} was not sent: {error}");
            }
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
}

impl UdpClient {
    /// `client` on a socket of its own, the system's pick of port, talking to `server`.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no socket.
    pub fn connect(server: SocketAddr, client: Client) -> io::Result<Self> {
        let any: SocketAddr = match server {
            SocketAddr::V4(_) => (Ipv4Addr::UNSPECIFIED, 0).into(),
            SocketAddr::V6(_) => (Ipv6Addr::UNSPECIFIED, 0).into(),
        };
        let socket = UdpSocket::bind(any)?;
        socket.set_nonblocking(true)?;
        Ok(Self { socket, client, server, buffer: vec![0; LARGEST] })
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
        for datagram in self.client.take_datagrams() {
            if let Err(error) = self.socket.send_to(&datagram, self.server) {
                log::warn!("a datagram to the server was not sent: {error}");
            }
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
            Server::new(setup.clone(), 4, Duration::ZERO),
        )
        .unwrap();
        let address = server.local_addr().unwrap();
        let mut client =
            UdpClient::connect(address, Client::new(setup, 9, Duration::ZERO)).unwrap();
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
