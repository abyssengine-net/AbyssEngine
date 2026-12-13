use std::net::Ipv4Addr;

use abyss_net::link::{Client, ClientStatus, LinkSetup, Server, ServerEvent};
use abyss_net::relay::{Code, HostingStatus};
use abyss_net::udp::{UdpClient, UdpServer};
use abyss_net::ws::{WsClient, WsServer};
use abyss_net::{DefaultChannel, DisconnectReason};

use super::*;

const SETUP: u64 = 42;

fn setup() -> abyss_net::link::LinkSetup {
    LinkSetup { protocol: SETUP, ..LinkSetup::default() }
}

/// A relay on this computer alone, which no firewall asks about.
fn relay() -> RelayServer {
    RelayServer::bind((Ipv4Addr::LOCALHOST, 0).into(), Limits::default(), &[5; 32]).unwrap()
}

/// A host on this computer, hosting through `relay`, pumped with it until the relay gave it a game;
/// the host and its code.
fn hosting(relay: &mut RelayServer, started: Instant) -> (UdpServer, Code) {
    let server = Server::new(setup(), 4, None, &[1; 32], Duration::ZERO);
    let mut host = UdpServer::bind((Ipv4Addr::LOCALHOST, 0).into(), server).unwrap();
    host.host_through(relay.local_addr().unwrap(), started.elapsed());
    loop {
        host.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        if let Some(HostingStatus::Open(code)) = host.relaying() {
            return (host, code);
        }
        assert!(started.elapsed() < Duration::from_secs(5), "no game: {:?}", host.relaying());
    }
}

/// Players join a host behind no open port by its code, one over UDP and one over a WebSocket, as a
/// browser's does; messages cross both ways through the relay; and as the host stops, both are
/// told.
#[test]
fn players_join_a_host_by_its_code_over_udp_and_websockets() {
    let started = Instant::now();
    let mut relay = relay();
    let (mut host, code) = hosting(&mut relay, started);
    assert_eq!(relay.relay().games(), 1);

    let relay_at = relay.local_addr().unwrap();
    let client = Client::new(setup(), &[9; 32], Duration::ZERO);
    let mut udp = UdpClient::join_code(relay_at, code, client).unwrap();
    let url = format!("ws://{}", relay.websocket_addr().unwrap());
    let client = Client::new(setup(), &[8; 32], Duration::ZERO);
    let mut web = WsClient::join_code(&url, code, client, 7).unwrap();

    let mut pump = |host: &mut UdpServer, udp: &mut UdpClient, web: &mut WsClient| {
        let now = started.elapsed();
        udp.pump(now).unwrap();
        web.read(now).unwrap();
        web.write(now);
        host.pump(now).unwrap();
        relay.pump().unwrap();
        assert!(started.elapsed() < Duration::from_secs(10), "too long");
    };

    while !matches!(udp.client().status(), ClientStatus::Connected(_))
        || !matches!(web.client().status(), ClientStatus::Connected(_))
    {
        assert!(!matches!(udp.client().status(), ClientStatus::Disconnected(_)));
        assert!(!matches!(web.client().status(), ClientStatus::Disconnected(_)));
        pump(&mut host, &mut udp, &mut web);
    }
    let mut joined = Vec::new();
    while let Some(event) = host.server().take_event() {
        joined.push(event);
    }
    assert_eq!(joined, [ServerEvent::Connected(1), ServerEvent::Connected(2)]);

    let channel: u8 = DefaultChannel::ReliableOrdered.into();
    udp.client().send(channel, &b"from udp"[..]);
    web.client().send(channel, &b"from web"[..]);
    let mut heard = Vec::new();
    while heard.len() < 2 {
        pump(&mut host, &mut udp, &mut web);
        for player in [1, 2] {
            if let Some(message) = host.server().receive_message(player, channel) {
                heard.push((player, message.to_vec()));
            }
        }
    }
    heard.sort();
    let ids = |text: &[u8]| {
        heard.iter().find(|(_, message)| message == text).map(|(player, _)| *player).unwrap()
    };
    let (udp_id, web_id) = (ids(b"from udp"), ids(b"from web"));

    host.server().send(udp_id, channel, &b"to udp"[..]);
    host.server().send(web_id, channel, &b"to web"[..]);
    let (mut to_udp, mut to_web) = (None, None);
    while to_udp.is_none() || to_web.is_none() {
        pump(&mut host, &mut udp, &mut web);
        to_udp = to_udp.or_else(|| udp.client().receive_message(channel));
        to_web = to_web.or_else(|| web.client().receive_message(channel));
    }
    assert_eq!((&to_udp.unwrap()[..], &to_web.unwrap()[..]), (&b"to udp"[..], &b"to web"[..]));

    host.server().disconnect_all();
    host.write(started.elapsed());
    host.leave_relay();
    while !matches!(udp.client().status(), ClientStatus::Disconnected(_))
        || !matches!(web.client().status(), ClientStatus::Disconnected(_))
    {
        pump(&mut host, &mut udp, &mut web);
    }
    for status in [udp.client().status(), web.client().status()] {
        assert_eq!(status, ClientStatus::Disconnected(DisconnectReason::DisconnectedByServer));
    }
    assert_eq!((relay.relay().games(), relay.relay().players()), (0, 0));
}

/// A code that names no game ends the player's joining at once, saying so, rather than after the
/// timeout.
#[test]
fn a_code_of_no_game_is_told_at_once() {
    let started = Instant::now();
    let mut relay = relay();
    let client = Client::new(setup(), &[9; 32], Duration::ZERO);
    let code = Code::parse("ZZZZZZ").unwrap();
    let mut udp = UdpClient::join_code(relay.local_addr().unwrap(), code, client).unwrap();
    while !matches!(udp.client().status(), ClientStatus::Disconnected(_)) {
        udp.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        assert!(started.elapsed() < Duration::from_secs(2), "not told at once");
    }
    assert_eq!(udp.client().status(), ClientStatus::Disconnected(DisconnectReason::NoSuchGame));
}

/// A host on a WebSocket to the relay, as a browser's is, hosts players over UDP and over
/// WebSockets by its code; messages cross both ways; and a relay gone is its game lost.
#[test]
fn a_host_on_a_websocket_hosts_through_the_relay() {
    let started = Instant::now();
    let mut relay = relay();
    let url = format!("ws://{}", relay.websocket_addr().unwrap());
    let server = Server::new(setup(), 4, None, &[1; 32], Duration::ZERO);
    let mut host = WsServer::host_through(&url, server, started.elapsed(), 3).unwrap();
    let code = loop {
        host.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        if let Some(HostingStatus::Open(code)) = host.relaying() {
            break code;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "no game: {:?}", host.relaying());
    };

    let client = Client::new(setup(), &[9; 32], Duration::ZERO);
    let mut udp = UdpClient::join_code(relay.local_addr().unwrap(), code, client).unwrap();
    let client = Client::new(setup(), &[8; 32], Duration::ZERO);
    let mut web = WsClient::join_code(&url, code, client, 7).unwrap();
    let mut pump = |host: &mut WsServer, udp: &mut UdpClient, web: &mut WsClient| {
        let now = started.elapsed();
        udp.pump(now).unwrap();
        web.read(now).unwrap();
        web.write(now);
        host.pump(now).unwrap();
        relay.pump().unwrap();
        assert!(started.elapsed() < Duration::from_secs(10), "too long");
    };
    while !matches!(udp.client().status(), ClientStatus::Connected(_))
        || !matches!(web.client().status(), ClientStatus::Connected(_))
    {
        assert!(!matches!(udp.client().status(), ClientStatus::Disconnected(_)));
        assert!(!matches!(web.client().status(), ClientStatus::Disconnected(_)));
        pump(&mut host, &mut udp, &mut web);
    }

    let channel: u8 = DefaultChannel::ReliableOrdered.into();
    udp.client().send(channel, &b"from udp"[..]);
    web.client().send(channel, &b"from web"[..]);
    let mut heard = Vec::new();
    while heard.len() < 2 {
        pump(&mut host, &mut udp, &mut web);
        for player in [1, 2] {
            if let Some(message) = host.server().receive_message(player, channel) {
                heard.push(message.to_vec());
            }
        }
    }
    heard.sort();
    assert_eq!(heard, [b"from udp".to_vec(), b"from web".to_vec()]);
    host.server().broadcast(channel, &b"to all"[..], None);
    let (mut to_udp, mut to_web) = (None, None);
    while to_udp.is_none() || to_web.is_none() {
        pump(&mut host, &mut udp, &mut web);
        to_udp = to_udp.or_else(|| udp.client().receive_message(channel));
        to_web = to_web.or_else(|| web.client().receive_message(channel));
    }
    assert_eq!((&to_udp.unwrap()[..], &to_web.unwrap()[..]), (&b"to all"[..], &b"to all"[..]));

    drop(relay);
    while host.relaying() != Some(HostingStatus::Lost) {
        host.pump(started.elapsed()).unwrap();
        assert!(started.elapsed() < Duration::from_secs(15), "not lost: {:?}", host.relaying());
    }
}

/// A host's WebSocket that closes with no goodbye - a page closed - ends its game at once, and its
/// player is told, long before the relay would take the host as quiet.
#[test]
fn a_page_closed_ends_its_game_at_once() {
    let started = Instant::now();
    let mut relay = relay();
    let url = format!("ws://{}", relay.websocket_addr().unwrap());
    let server = Server::new(setup(), 4, None, &[1; 32], Duration::ZERO);
    let mut host = WsServer::host_through(&url, server, started.elapsed(), 3).unwrap();
    let code = loop {
        host.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        if let Some(HostingStatus::Open(code)) = host.relaying() {
            break code;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "no game: {:?}", host.relaying());
    };
    let client = Client::new(setup(), &[9; 32], Duration::ZERO);
    let mut udp = UdpClient::join_code(relay.local_addr().unwrap(), code, client).unwrap();
    while !matches!(udp.client().status(), ClientStatus::Connected(_)) {
        udp.pump(started.elapsed()).unwrap();
        host.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        assert!(started.elapsed() < Duration::from_secs(5), "never joined");
    }

    drop(host);
    let closing = Instant::now();
    while !matches!(udp.client().status(), ClientStatus::Disconnected(_)) {
        udp.pump(started.elapsed()).unwrap();
        relay.pump().unwrap();
        assert!(closing.elapsed() < Duration::from_secs(2), "not told at once");
    }
    assert_eq!(relay.relay().games(), 0);
}
