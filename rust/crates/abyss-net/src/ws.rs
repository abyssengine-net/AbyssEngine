//! Datagrams over WebSockets: what a browser's player joins a server over, as a page has no UDP, and
//! what a desktop player joins over where it names a `ws://` address.
//!
//! A binary message is one datagram, which the link above seals and numbers as it does UDP's
//! ([`crate::link`]): a WebSocket delivering them all, in order, only makes them surer.
//!
//! # A server's
//!
//! [`WebSockets`] listens on a TCP port beside a server's UDP socket (`UdpServer::listen_websockets`)
//! and takes each connection whose handshake finishes, without waiting for any: a player at its TCP
//! address, marked as a WebSocket's ([`marked`]) so that it is never taken for a UDP player at the
//! same address and port. A handshake that has not finished within [`HANDSHAKE_TIME`] is let go, as
//! are those past [`HANDSHAKES`] at once, so connections that never speak hold nothing for long.
//! Behind a proxy, every connection comes from the proxy's machine, so it takes each player's from
//! what the proxy says (`WebSockets::behind_proxy`).
//!
//! # A player's
//!
//! [`WsClient`]. On a desktop, over the system's TCP with tungstenite, its connection and handshake
//! made on a thread of their own so a frame never waits for a server far away or not there. In a
//! browser, the page's WebSocket (`abyss:web/web-socket`, which the page's script answers, as it does
//! C#'s `ClientWebSocket`). Plain `ws://` either way on a desktop; a browser opens `wss://` too, whose
//! TLS a proxy in front of the server answers. A connection that closes or fails is told the player at
//! once ([`Client::lost`]) rather than after its timeout.
//!
//! # A host's
//!
//! [`WsServer`]: a server whose players all come through a relay, on one WebSocket to it - a
//! browser's, as a page cannot listen. A connection to the relay that closes is its game lost.

use std::io;
use std::net::{IpAddr, SocketAddr};
use std::time::Duration;

use crate::link::{Client, Server};
use crate::relay::{self, Code, HostKey, Hosting, HostingStatus, Joining, Project};
use crate::udp::{Conditions, Held};

/// What marks a WebSocket's player's address: its flow label, which no UDP player's has.
const MARK: u32 = 0x5753;

/// How long a server waits for a connection's handshake to finish.
pub const HANDSHAKE_TIME: Duration = Duration::from_secs(5);

/// How many handshakes a server carries on at once; one more lets the oldest go.
pub const HANDSHAKES: usize = 64;

/// A WebSocket's player's address as a server keeps it: its TCP address as IPv6 writes it, marked.
#[must_use]
pub fn marked(address: SocketAddr) -> SocketAddr {
    let ip = match address.ip() {
        IpAddr::V4(ip) => ip.to_ipv6_mapped(),
        IpAddr::V6(ip) => ip,
    };
    SocketAddr::V6(std::net::SocketAddrV6::new(ip, address.port(), MARK, 0))
}

/// Whether `address` is a WebSocket's player's.
#[must_use]
pub fn is_marked(address: &SocketAddr) -> bool {
    matches!(address, SocketAddr::V6(address) if address.flowinfo() == MARK)
}

#[cfg(not(target_arch = "wasm32"))]
mod native {
    use std::collections::HashMap;
    use std::io::{self, ErrorKind};
    use std::net::{IpAddr, SocketAddr, TcpListener, TcpStream, ToSocketAddrs};
    use std::sync::{Arc, OnceLock};
    use std::thread::JoinHandle;
    use std::time::Instant;

    use tungstenite::handshake::server::{
        Callback, ErrorResponse, Request, Response, ServerHandshake,
    };
    use tungstenite::handshake::{HandshakeError, MidHandshake};
    use tungstenite::protocol::WebSocketConfig;
    use tungstenite::{Bytes, Error, Message, WebSocket};

    use super::{HANDSHAKE_TIME, HANDSHAKES, marked};

    /// The largest message a WebSocket of the engine's takes: far more than a datagram it sends, a
    /// packet of 1,400 bytes and its header.
    const LARGEST_MESSAGE: usize = 16 * 1024;

    /// How many bytes a WebSocket of the engine's holds unsent before it is taken as stuck.
    const MOST_UNSENT: usize = 1024 * 1024;

    /// What every WebSocket of the engine's is made with: small buffers, a message no larger than a
    /// datagram is, and what is written sent at once.
    pub(super) fn config() -> WebSocketConfig {
        WebSocketConfig::default()
            .read_buffer_size(4096)
            .write_buffer_size(0)
            .max_write_buffer_size(MOST_UNSENT)
            .max_message_size(Some(LARGEST_MESSAGE))
            .max_frame_size(Some(LARGEST_MESSAGE))
    }

    /// Where a handshake's request says it came from, for a listener behind a proxy: the last
    /// address of its `X-Forwarded-For`, the one the proxy in front of it wrote.
    struct Forwarded(Option<Arc<OnceLock<IpAddr>>>);

    impl Callback for Forwarded {
        fn on_request(
            self,
            request: &Request,
            response: Response,
        ) -> Result<Response, ErrorResponse> {
            if let Some(said) = self.0 {
                let last = request.headers().get_all("x-forwarded-for").iter().next_back();
                let machine = last
                    .and_then(|value| value.to_str().ok())
                    .and_then(|value| value.rsplit(',').next())
                    .and_then(|value| value.trim().parse().ok());
                if let Some(machine) = machine {
                    let _ = said.set(machine);
                }
            }
            Ok(response)
        }
    }

    type Shaking = MidHandshake<ServerHandshake<TcpStream, Forwarded>>;

    /// A connection still shaking hands: its TCP address, when it began, and where its request said
    /// it came from.
    type Handshake = (SocketAddr, Instant, Arc<OnceLock<IpAddr>>, Shaking);

    /// A player's marked address: its TCP address, its machine the one its request said where it
    /// said one.
    fn player(tcp: SocketAddr, said: &OnceLock<IpAddr>) -> SocketAddr {
        marked(SocketAddr::new(said.get().copied().unwrap_or(tcp.ip()), tcp.port()))
    }

    /// A server's WebSockets: the players connected over them, by their marked addresses, the
    /// connections still shaking hands, and those let go since they were last read.
    pub struct WebSockets {
        listener: TcpListener,
        shaking: Vec<Handshake>,
        open: HashMap<SocketAddr, WebSocket<TcpStream>>,
        gone: Vec<SocketAddr>,
        behind_proxy: bool,
    }

    impl std::fmt::Debug for WebSockets {
        fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
            f.debug_struct("WebSockets")
                .field("listener", &self.listener)
                .field("open", &self.open.len())
                .finish_non_exhaustive()
        }
    }

    impl WebSockets {
        /// WebSockets listened for at `address`.
        ///
        /// # Errors
        ///
        /// The system's, where it will not give the address.
        pub fn bind(address: SocketAddr) -> io::Result<Self> {
            let listener = TcpListener::bind(address)?;
            listener.set_nonblocking(true)?;
            Ok(Self {
                listener,
                shaking: Vec::new(),
                open: HashMap::new(),
                gone: Vec::new(),
                behind_proxy: false,
            })
        }

        /// From now on takes each player's machine from the `X-Forwarded-For` its handshake
        /// carries, as a proxy in front of the listener writes it: for a listener only the proxy
        /// reaches, as anyone else could write any.
        pub fn behind_proxy(&mut self) {
            self.behind_proxy = true;
        }

        /// Where it listens.
        ///
        /// # Errors
        ///
        /// The system's.
        pub fn local_addr(&self) -> io::Result<SocketAddr> {
            self.listener.local_addr()
        }

        /// How many players are connected over WebSockets.
        #[must_use]
        pub fn connected(&self) -> usize {
            self.open.len()
        }

        /// Takes the connections waiting and carries their handshakes on, then hands each datagram
        /// that came to `deliver`, with the marked address of the player it came from. A connection
        /// closed, failed or sending what is no datagram is let go, and handed to `closed`, as are
        /// those let go as they were written to since the last read.
        pub fn read(
            &mut self,
            mut deliver: impl FnMut(SocketAddr, &[u8]),
            mut closed: impl FnMut(SocketAddr),
        ) {
            let now = Instant::now();
            loop {
                match self.listener.accept() {
                    Ok((stream, from)) => {
                        if stream.set_nonblocking(true).is_err()
                            || stream.set_nodelay(true).is_err()
                        {
                            continue;
                        }
                        let said = Arc::new(OnceLock::new());
                        let forwarded = Forwarded(self.behind_proxy.then(|| Arc::clone(&said)));
                        match tungstenite::accept_hdr_with_config(stream, forwarded, Some(config()))
                        {
                            Ok(socket) => {
                                self.open.insert(player(from, &said), socket);
                            }
                            Err(HandshakeError::Interrupted(shaking)) => {
                                if self.shaking.len() >= HANDSHAKES {
                                    self.shaking.remove(0);
                                }
                                self.shaking.push((from, now, said, shaking));
                            }
                            Err(HandshakeError::Failure(_)) => {}
                        }
                    }
                    Err(error) if error.kind() == ErrorKind::WouldBlock => break,
                    Err(error) => {
                        log::warn!("a WebSocket could not be taken: {error}");
                        break;
                    }
                }
            }

            for (from, began, said, shaking) in std::mem::take(&mut self.shaking) {
                if now.duration_since(began) > HANDSHAKE_TIME {
                    continue;
                }
                match shaking.handshake() {
                    Ok(socket) => {
                        self.open.insert(player(from, &said), socket);
                    }
                    Err(HandshakeError::Interrupted(shaking)) => {
                        self.shaking.push((from, began, said, shaking))
                    }
                    Err(HandshakeError::Failure(_)) => {}
                }
            }

            let gone = &mut self.gone;
            self.open.retain(|&from, socket| {
                let open = loop {
                    match socket.read() {
                        Ok(Message::Binary(datagram)) => deliver(from, &datagram),
                        Ok(Message::Ping(_) | Message::Pong(_) | Message::Frame(_)) => {}
                        Ok(Message::Text(_) | Message::Close(_)) => break false,
                        Err(Error::Io(error)) if error.kind() == ErrorKind::WouldBlock => {
                            break true;
                        }
                        Err(_) => break false,
                    }
                };
                if !open {
                    gone.push(from);
                }
                open
            });
            for from in gone.drain(..) {
                closed(from);
            }
        }

        /// Sends `datagram` to the player at the marked address `to`, written as the next
        /// [`flush`](Self::flush) goes; nothing for one no longer connected, and one whose unsent
        /// bytes grew past what it may hold is let go.
        pub fn send(&mut self, to: SocketAddr, datagram: &[u8]) {
            let Some(socket) = self.open.get_mut(&to) else {
                return;
            };
            match socket.write(Message::Binary(Bytes::copy_from_slice(datagram))) {
                Ok(()) => {}
                Err(Error::Io(error)) if error.kind() == ErrorKind::WouldBlock => {}
                Err(_) => {
                    self.open.remove(&to);
                    self.gone.push(to);
                }
            }
        }

        /// Writes what each connection holds unsent, as much as the system takes now.
        pub fn flush(&mut self) {
            let gone = &mut self.gone;
            self.open.retain(|&to, socket| {
                let open = match socket.flush() {
                    Ok(()) => true,
                    Err(Error::Io(error)) => error.kind() == ErrorKind::WouldBlock,
                    Err(_) => false,
                };
                if !open {
                    gone.push(to);
                }
                open
            });
        }
    }

    /// A desktop player's WebSocket: connecting on a thread of its own, then open.
    pub(super) enum Socket {
        Connecting(JoinHandle<io::Result<WebSocket<TcpStream>>>),
        Open(Box<WebSocket<TcpStream>>),
        Gone,
    }

    impl Socket {
        /// A connection to `url`, `ws://` and a machine, its port and path, made on a thread of its
        /// own.
        pub(super) fn open(url: &str) -> io::Result<Self> {
            let request = url.to_owned();
            let (host, port) = authority(url)?;
            let connecting = std::thread::Builder::new()
                .name("abyss-net websocket".to_owned())
                .spawn(move || connect(&request, &host, port))?;
            Ok(Self::Connecting(connecting))
        }

        /// The datagrams that came, each handed to `deliver`; false once the connection closed or
        /// failed, or never opened.
        pub(super) fn read(&mut self, mut deliver: impl FnMut(&[u8])) -> bool {
            match std::mem::replace(self, Self::Gone) {
                Self::Connecting(connecting) if !connecting.is_finished() => {
                    *self = Self::Connecting(connecting);
                    return true;
                }
                Self::Connecting(connecting) => match connecting.join() {
                    Ok(Ok(socket)) => *self = Self::Open(Box::new(socket)),
                    Ok(Err(error)) => log::warn!("the WebSocket could not be opened: {error}"),
                    Err(_) => log::warn!("the WebSocket's connecting failed"),
                },
                other => *self = other,
            }
            let Self::Open(socket) = self else {
                return !matches!(self, Self::Gone);
            };
            loop {
                match socket.read() {
                    Ok(Message::Binary(datagram)) => deliver(&datagram),
                    Ok(Message::Ping(_) | Message::Pong(_) | Message::Frame(_)) => {}
                    Ok(Message::Text(_) | Message::Close(_)) => break,
                    Err(Error::Io(error)) if error.kind() == ErrorKind::WouldBlock => return true,
                    Err(_) => break,
                }
            }
            *self = Self::Gone;
            false
        }

        /// Sends `datagram`, once open: what is sent while connecting is dropped, as the link asks
        /// again.
        pub(super) fn send(&mut self, datagram: &[u8]) {
            if let Self::Open(socket) = self
                && let Err(Error::Io(error)) =
                    socket.write(Message::Binary(Bytes::copy_from_slice(datagram)))
                && error.kind() != ErrorKind::WouldBlock
            {
                *self = Self::Gone;
            }
        }

        pub(super) fn flush(&mut self) {
            if let Self::Open(socket) = self
                && let Err(error) = socket.flush()
                && !matches!(&error, Error::Io(io) if io.kind() == ErrorKind::WouldBlock)
            {
                *self = Self::Gone;
            }
        }
    }

    /// The machine and port of a `ws://` address: the port 80 where it names none.
    fn authority(url: &str) -> io::Result<(String, u16)> {
        let invalid = |why: &str| io::Error::new(ErrorKind::InvalidInput, format!("{url}: {why}"));
        let rest = url.strip_prefix("ws://").ok_or_else(|| {
            invalid("a desktop player's WebSocket is ws://, as it has no TLS of its own")
        })?;
        let authority = rest.split('/').next().unwrap_or_default();
        if authority.is_empty() {
            return Err(invalid("no machine"));
        }
        // A numbered IPv6 address is in brackets, its port after them.
        let (host, port) = match authority.rfind(':') {
            Some(at) if !authority[at..].contains(']') => {
                let port = authority[at + 1..].parse().map_err(|_| invalid("no port"))?;
                (&authority[..at], port)
            }
            _ => (authority, 80),
        };
        Ok((host.trim_start_matches('[').trim_end_matches(']').to_owned(), port))
    }

    /// A connection to `url` at `host` and `port`, its handshake done, then made not to wait.
    fn connect(url: &str, host: &str, port: u16) -> io::Result<WebSocket<TcpStream>> {
        let failed = |error: &dyn std::fmt::Display| io::Error::other(error.to_string());
        let address = (host, port).to_socket_addrs()?.next().ok_or_else(|| {
            io::Error::new(ErrorKind::NotFound, format!("{host} names no machine"))
        })?;
        let stream = TcpStream::connect_timeout(&address, HANDSHAKE_TIME)?;
        stream.set_read_timeout(Some(HANDSHAKE_TIME))?;
        stream.set_write_timeout(Some(HANDSHAKE_TIME))?;
        stream.set_nodelay(true)?;
        let (socket, _) = tungstenite::client::client_with_config(url, stream, Some(config()))
            .map_err(|error| match error {
                HandshakeError::Failure(error) => failed(&error),
                HandshakeError::Interrupted(_) => failed(&"the handshake was cut short"),
            })?;
        socket.get_ref().set_read_timeout(None)?;
        socket.get_ref().set_write_timeout(None)?;
        socket.get_ref().set_nonblocking(true)?;
        Ok(socket)
    }
}

#[cfg(target_arch = "wasm32")]
mod page {
    use std::io;

    // The page's WebSockets, as its script answers C#'s (abyss-web.js, abyssWebWebSocket): a socket
    // by the page's handle.
    #[link(wasm_import_module = "abyss:web/web-socket")]
    unsafe extern "C" {
        #[link_name = "open"]
        fn socket_open(
            url: *const u8,
            url_length: i32,
            protocols: *const u8,
            protocols_length: i32,
            left_out: *const u8,
            left_out_length: i32,
        ) -> i32;
        #[link_name = "send"]
        fn socket_send(socket: i32, message: *const u8, length: i32, binary: i32) -> i32;
        #[link_name = "receive"]
        fn socket_receive(socket: i32, into: *mut u8, length: i32, said: *mut u64) -> i32;
        #[link_name = "drop"]
        fn socket_drop(socket: i32);
    }

    /// What `receive` found.
    const BINARY: i32 = 2;
    const CLOSED: i32 = 3;
    const DROPPED: i32 = 4;
    const TEXT: i32 = 1;

    /// A browser player's WebSocket: the page's, by its handle, and the message being read.
    pub(super) struct Socket {
        handle: i32,
        message: Vec<u8>,
        gone: bool,
    }

    impl Socket {
        pub(super) fn open(url: &str) -> io::Result<Self> {
            // SAFETY: each pointer is to as many bytes as its length says, which the page reads
            // before this returns.
            let handle = unsafe {
                socket_open(
                    url.as_ptr(),
                    url.len() as i32,
                    std::ptr::null(),
                    0,
                    std::ptr::null(),
                    0,
                )
            };
            Ok(Self { handle, message: Vec::new(), gone: false })
        }

        pub(super) fn read(&mut self, mut deliver: impl FnMut(&[u8])) -> bool {
            if self.gone {
                return false;
            }
            let mut chunk = [0u8; 2048];
            loop {
                let mut said = 0u64;
                // SAFETY: `chunk` is valid for its length, and `said` for the two numbers the page
                // writes.
                let got = unsafe {
                    socket_receive(self.handle, chunk.as_mut_ptr(), chunk.len() as i32, &mut said)
                };
                let (length, end) = ((said & 0xFFFF_FFFF) as usize, said >> 32 != 0);
                match got {
                    BINARY | TEXT => {
                        self.message.extend_from_slice(&chunk[..length.min(chunk.len())]);
                        if end {
                            if got == BINARY {
                                deliver(&self.message);
                            }
                            self.message.clear();
                        }
                    }
                    CLOSED | DROPPED => {
                        self.gone = true;
                        return false;
                    }
                    _ => return true,
                }
            }
        }

        pub(super) fn send(&mut self, datagram: &[u8]) {
            // SAFETY: the pointer is to as many bytes as the length says, which the page copies.
            unsafe { socket_send(self.handle, datagram.as_ptr(), datagram.len() as i32, 1) };
        }

        pub(super) fn flush(&mut self) {}
    }

    impl Drop for Socket {
        fn drop(&mut self) {
            // SAFETY: the handle is the page's, given once and dropped once.
            unsafe { socket_drop(self.handle) };
        }
    }
}

#[cfg(not(target_arch = "wasm32"))]
use native::Socket;
#[cfg(not(target_arch = "wasm32"))]
pub use native::WebSockets;
#[cfg(target_arch = "wasm32")]
use page::Socket;

/// A player on a WebSocket, talking to one server, or to a relay it joined a game of by its code.
pub struct WsClient {
    socket: Socket,
    client: Client,
    held: Held,
    relay: Option<Joining>,
}

impl std::fmt::Debug for WsClient {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("WsClient").field("client", &self.client).finish_non_exhaustive()
    }
}

/// Where a datagram to the server goes, as [`Held`] names it: the one server there is.
const SERVER: SocketAddr =
    SocketAddr::V4(std::net::SocketAddrV4::new(std::net::Ipv4Addr::UNSPECIFIED, 0));

impl WsClient {
    /// `client` on a WebSocket to `url`, its dice for a worse network rolled from `seed`.
    ///
    /// # Errors
    ///
    /// The system's, where it gives no thread to connect on; on a desktop, an address that is not
    /// `ws://`, or names no machine or port.
    pub fn connect(url: &str, client: Client, seed: u64) -> io::Result<Self> {
        Ok(Self { socket: Socket::open(url)?, client, held: Held::new(seed), relay: None })
    }

    /// `client` joining the game of `code` through the relay at `url`, on a WebSocket to it.
    ///
    /// # Errors
    ///
    /// As [`connect`](Self::connect).
    pub fn join_code(url: &str, code: Code, client: Client, seed: u64) -> io::Result<Self> {
        let mut joining = Self::connect(url, client, seed)?;
        joining.relay = Some(Joining::new(code));
        Ok(joining)
    }

    /// Makes its sending `conditions`: a worse network, or with the default, the network as it is,
    /// what is held sent at once.
    pub fn simulate(&mut self, conditions: Conditions) {
        let socket = &mut self.socket;
        self.held.make(conditions, |_, datagram| socket.send(datagram));
        socket.flush();
    }

    /// The player, for what is sent and what arrived.
    pub fn client(&mut self) -> &mut Client {
        &mut self.client
    }

    /// Moves the player's clock on to `now`, then reads every datagram that came from the server
    /// and hands it to the player: what a frame does first. A connection that closed or failed is
    /// the player's lost.
    ///
    /// # Errors
    ///
    /// None yet: a WebSocket that fails is the player's lost connection, not the socket's error.
    pub fn read(&mut self, now: Duration) -> io::Result<()> {
        self.client.advance(now);
        let Self { socket, client, relay, .. } = self;
        let open = socket.read(|datagram| match relay {
            Some(joining) => relay::deliver(joining, client, datagram),
            None => client.receive(datagram),
        });
        if !open {
            client.lost();
        }
        Ok(())
    }

    /// Moves the player's clock on to `now` and sends what it packed, and what its relay is to be
    /// asked: what a frame does last.
    pub fn write(&mut self, now: Duration) {
        self.client.update(now);
        let Self { socket, client, held, relay } = self;
        if let Some(ask) = relay.as_mut().and_then(|joining| joining.update(now)) {
            socket.send(ask);
        }
        let datagrams = client.take_datagrams().filter_map(|datagram| match relay {
            Some(joining) => joining.frame(&datagram).map(<[u8]>::to_vec),
            None => Some(datagram),
        });
        held.pass(now, datagrams.map(|datagram| (SERVER, datagram)), |_, datagram| {
            socket.send(datagram);
        });
        socket.flush();
    }

    /// Tells the relay it joined a game through that it leaves; nothing where it joined none.
    pub fn leave_relay(&mut self) {
        if let Some(bye) = self.relay.take().as_ref().and_then(Joining::bye) {
            self.socket.send(bye);
            self.socket.flush();
        }
    }
}

/// A server hosting through a relay on a WebSocket to it: a browser's, as a page has no UDP and
/// cannot listen. Every player of its game is the relay's.
pub struct WsServer {
    socket: Socket,
    server: Server,
    held: Held,
    relay: Option<Hosting>,
}

impl std::fmt::Debug for WsServer {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("WsServer").field("server", &self.server).finish_non_exhaustive()
    }
}

impl WsServer {
    /// `server` hosting a game of `project` through the relay at `url`, on a WebSocket to it,
    /// asking it for a game from `now`; its dice for a worse network rolled from `seed`.
    ///
    /// # Errors
    ///
    /// As [`WsClient::connect`].
    pub fn host_through(
        url: &str,
        server: Server,
        project: Project,
        now: Duration,
        seed: u64,
    ) -> io::Result<Self> {
        Ok(Self {
            socket: Socket::open(url)?,
            server,
            held: Held::new(seed),
            relay: Some(Hosting::new(now, project)),
        })
    }

    /// What its relay is doing for it; none once it left.
    #[must_use]
    pub fn relaying(&self) -> Option<HostingStatus> {
        self.relay.as_ref().map(Hosting::status)
    }

    /// The key its relay gave it with its game ([`Hosting::key`]); none until it has one.
    #[must_use]
    pub fn relay_key(&self) -> Option<HostKey> {
        self.relay.as_ref().and_then(Hosting::key)
    }

    /// Tells its relay it leaves, ending its game there.
    pub fn leave_relay(&mut self) {
        if let Some(bye) = self.relay.take().as_ref().and_then(Hosting::bye) {
            self.socket.send(bye);
            self.socket.flush();
        }
    }

    /// Makes its sending `conditions`: a worse network, or with the default, the network as it is,
    /// what is held sent at once.
    pub fn simulate(&mut self, conditions: Conditions) {
        let Self { socket, held, relay, .. } = self;
        held.make(conditions, |to, datagram| {
            if let Some(framed) = relay.as_mut().and_then(|hosting| hosting.frame(to, datagram)) {
                socket.send(framed);
            }
        });
        socket.flush();
    }

    /// The server, for what is sent and what arrived.
    pub fn server(&mut self) -> &mut Server {
        &mut self.server
    }

    /// Moves the server's clock on to `now`, then reads what came from the relay, handing each
    /// player's datagram to the server: what a frame does first. A connection to the relay that
    /// closed or failed is its game lost ([`Hosting::cut_off`]).
    ///
    /// # Errors
    ///
    /// None yet: a WebSocket that fails is the relay's game lost, not the socket's error.
    pub fn read(&mut self, now: Duration) -> io::Result<()> {
        self.server.advance(now);
        let Self { socket, server, relay, .. } = self;
        let open = socket.read(|datagram| {
            if let Some(hosting) = relay.as_mut() {
                hosting.receive(datagram, |from, datagram| server.receive(from, datagram));
            }
        });
        if !open && let Some(hosting) = relay.as_mut() {
            hosting.cut_off();
        }
        Ok(())
    }

    /// Moves the server's clock on to `now` and sends what it packed, and what its relay is to be
    /// asked: what a frame does last.
    pub fn write(&mut self, now: Duration) {
        self.server.update(now);
        let Self { socket, server, held, relay } = self;
        if let Some(ask) = relay.as_mut().and_then(|hosting| hosting.update(now)) {
            socket.send(ask);
        }
        held.pass(now, server.take_datagrams(), |to, datagram| {
            if let Some(framed) = relay.as_mut().and_then(|hosting| hosting.frame(to, datagram)) {
                socket.send(framed);
            }
        });
        socket.flush();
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

#[cfg(all(test, not(target_arch = "wasm32")))]
mod tests;
