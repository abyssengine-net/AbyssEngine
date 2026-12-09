use std::net::{Ipv4Addr, SocketAddrV4};
use std::time::Instant;

use super::*;
use crate::DisconnectReason;
use crate::link::{ClientStatus, LinkSetup, Server};
use crate::udp::{UdpClient, UdpServer};

const PROTOCOL: u64 = 0x5753;

fn setup() -> LinkSetup {
    LinkSetup { protocol: PROTOCOL, ..LinkSetup::default() }
}

fn reliable() -> u8 {
    crate::DefaultChannel::ReliableOrdered.into()
}

/// A server on this machine listening for WebSockets too: it, and the WebSockets' address.
fn listening() -> (UdpServer, SocketAddr) {
    let any = SocketAddr::from((Ipv4Addr::LOCALHOST, 0));
    let mut server =
        UdpServer::bind(any, Server::new(setup(), 4, None, &[1; 32], Duration::ZERO)).unwrap();
    let websockets = server.listen_websockets().unwrap();
    (server, websockets)
}

/// Frames of a server and its players, on one clock, until `done` says so; five seconds at most.
fn frames(
    server: &mut UdpServer,
    players: &mut [&mut dyn Player],
    mut done: impl FnMut(&mut UdpServer, &mut [&mut dyn Player]) -> bool,
) {
    let started = Instant::now();
    loop {
        let now = started.elapsed();
        for player in players.iter_mut() {
            player.frame(now);
        }
        server.read(now).unwrap();
        server.write(now);
        if done(server, players) {
            return;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came");
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A player of either transport, as a frame drives it.
trait Player {
    fn frame(&mut self, now: Duration);
    fn link(&mut self) -> &mut Client;
}

impl Player for WsClient {
    fn frame(&mut self, now: Duration) {
        self.read(now).unwrap();
        self.write(now);
    }
    fn link(&mut self) -> &mut Client {
        self.client()
    }
}

impl Player for UdpClient {
    fn frame(&mut self, now: Duration) {
        self.read(now).unwrap();
        self.write(now);
    }
    fn link(&mut self) -> &mut Client {
        self.client()
    }
}

fn connected(player: &mut dyn Player) -> bool {
    matches!(player.link().status(), ClientStatus::Connected(_))
}

/// A player joins a server over a WebSocket, sealed as over UDP, and messages cross both ways.
#[test]
fn a_player_joins_over_a_websocket_and_messages_cross() {
    let (mut server, websockets) = listening();
    let url = format!("ws://{websockets}");
    let mut player =
        WsClient::connect(&url, Client::new(setup(), &[7; 32], Duration::ZERO), 1).unwrap();
    frames(&mut server, &mut [&mut player], |_, players| connected(&mut *players[0]));

    player.client().send(reliable(), &b"over a websocket"[..]);
    server.server().send(1, reliable(), &b"back over it"[..]);
    let (mut up, mut down) = (None, None);
    frames(&mut server, &mut [&mut player], |server, players| {
        up = up.take().or_else(|| server.server().receive_message(1, reliable()));
        down = down.take().or_else(|| players[0].link().receive_message(reliable()));
        up.is_some() && down.is_some()
    });
    assert_eq!(up.as_deref(), Some(&b"over a websocket"[..]));
    assert_eq!(down.as_deref(), Some(&b"back over it"[..]));
}

/// A player over UDP and one over a WebSocket share a server, and hear what it says to all.
#[test]
fn udp_and_websocket_players_share_a_server() {
    let (mut server, websockets) = listening();
    let udp = server.local_addr().unwrap();
    let mut by_udp =
        UdpClient::connect(udp, Client::new(setup(), &[8; 32], Duration::ZERO)).unwrap();
    let url = format!("ws://{websockets}");
    let mut by_web =
        WsClient::connect(&url, Client::new(setup(), &[9; 32], Duration::ZERO), 2).unwrap();
    frames(&mut server, &mut [&mut by_udp, &mut by_web], |server, players| {
        server.server().client_count() == 2
            && players.iter_mut().all(|player| connected(&mut **player))
    });

    server.server().broadcast(reliable(), &b"to both"[..], None);
    let mut heard = [false; 2];
    frames(&mut server, &mut [&mut by_udp, &mut by_web], |_, players| {
        for (at, player) in players.iter_mut().enumerate() {
            heard[at] |= player.link().receive_message(reliable()).is_some();
        }
        heard == [true, true]
    });
}

/// A WebSocket that closes - its server gone - is its player's lost connection at once, not after
/// the link's timeout; and one to a port where nothing listens fails as soon as it is refused.
#[test]
fn a_websocket_that_closes_is_the_connection_lost() {
    let (mut server, websockets) = listening();
    let url = format!("ws://{websockets}");
    let mut player =
        WsClient::connect(&url, Client::new(setup(), &[7; 32], Duration::ZERO), 1).unwrap();
    frames(&mut server, &mut [&mut player], |_, players| connected(&mut *players[0]));

    drop(server);
    let started = Instant::now();
    while player.client().status() != ClientStatus::Disconnected(DisconnectReason::Transport) {
        player.frame(started.elapsed());
        assert!(started.elapsed() < Duration::from_secs(2), "{:?}", player.client().status());
        std::thread::sleep(Duration::from_millis(2));
    }

    let nowhere = format!("ws://{websockets}");
    let mut refused =
        WsClient::connect(&nowhere, Client::new(setup(), &[3; 32], Duration::ZERO), 3).unwrap();
    let started = Instant::now();
    while refused.client().status() != ClientStatus::Disconnected(DisconnectReason::Transport) {
        refused.frame(started.elapsed());
        assert!(started.elapsed() < Duration::from_secs(4), "{:?}", refused.client().status());
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A desktop player's WebSocket is plain `ws://`, to a machine it names: anything else is refused
/// as it is asked for.
#[test]
fn a_desktop_websocket_is_plain() {
    let client = || Client::new(setup(), &[1; 32], Duration::ZERO);
    assert!(WsClient::connect("wss://example.com", client(), 1).is_err());
    assert!(WsClient::connect("http://example.com", client(), 1).is_err());
    assert!(WsClient::connect("ws://", client(), 1).is_err());
    assert!(WsClient::connect("ws://example.com:port", client(), 1).is_err());
}

/// A WebSocket's player's address is marked, and so is never a UDP player's at the same address and
/// port; the marked addresses of two connections differ by their ports.
#[test]
fn a_websockets_address_is_never_a_udp_ones() {
    let udp = SocketAddr::V4(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 50_000));
    let web = marked(udp);
    assert_ne!(web, udp);
    assert!(is_marked(&web) && !is_marked(&udp));
    assert_eq!((web.ip().to_canonical(), web.port()), (udp.ip(), 50_000));
    // Nor a UDP player's over IPv6, or over IPv4 as a socket of both writes it.
    let mapped = SocketAddr::V6(std::net::SocketAddrV6::new(
        Ipv4Addr::LOCALHOST.to_ipv6_mapped(),
        50_000,
        0,
        0,
    ));
    assert_ne!(web, mapped);
    assert!(!is_marked(&mapped));
    let other = SocketAddr::V4(SocketAddrV4::new(Ipv4Addr::LOCALHOST, 50_001));
    assert_ne!(marked(other), web);
}
