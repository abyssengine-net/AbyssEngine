use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

use super::*;

pub(super) const PROTOCOL: u64 = 0x5EED;

/// One entry of a batch that arrived, as the C# reads it.
#[derive(Debug, Clone, PartialEq)]
pub(super) enum Arrived {
    ToServer(ClientId, Vec<u8>),
    ToClient(Vec<u8>),
    Joined(ClientId),
    /// A player who joined with a connect token: the account it named, and the data it carried.
    JoinedAs(ClientId, u64, Vec<u8>),
    Left(ClientId, u8),
    Connected(ClientId),
    Disconnected(u8),
    /// The server's number for an entity, its prefab, and where it is built and how turned.
    Spawn(u64, [u64; 2], [f32; 3], [f32; 4]),
    Despawn(u64),
    /// The scenes the server has loaded, by their paths inside the assets.
    Scenes(Vec<String>),
    /// What the server's relay is doing for it, and the code its players join by.
    Relay(u8, String, Vec<u8>),
}

pub(super) fn read(batch: &[u8]) -> Vec<Arrived> {
    let mut reader = Reader(batch);
    let mut arrived = Vec::new();
    while let Some(kind) = reader.byte() {
        arrived.push(match kind {
            TO_SERVER => {
                let from = reader.number().unwrap();
                Arrived::ToServer(from, reader.message().unwrap().to_vec())
            }
            TO_CLIENT => Arrived::ToClient(reader.message().unwrap().to_vec()),
            JOINED => {
                let player = reader.number().unwrap();
                let account = reader.number().unwrap();
                let data = reader.message().unwrap();
                if account == 0 && data.is_empty() {
                    Arrived::Joined(player)
                } else {
                    Arrived::JoinedAs(player, account, data.to_vec())
                }
            }
            LEFT => Arrived::Left(reader.number().unwrap(), reader.byte().unwrap()),
            CONNECTED => Arrived::Connected(reader.number().unwrap()),
            DISCONNECTED => Arrived::Disconnected(reader.byte().unwrap()),
            SPAWN => {
                let id = reader.number().unwrap();
                let prefab = [reader.number().unwrap(), reader.number().unwrap()];
                let mut numbers = [0f32; 7];
                for number in &mut numbers {
                    *number = f32::from_bits(reader.word().unwrap());
                }
                let [x, y, z, rx, ry, rz, rw] = numbers;
                Arrived::Spawn(id, prefab, [x, y, z], [rx, ry, rz, rw])
            }
            DESPAWN => Arrived::Despawn(reader.number().unwrap()),
            SCENES_TOLD => {
                let mut told = Reader(reader.message().unwrap());
                let count = told.word().unwrap();
                Arrived::Scenes(
                    (0..count)
                        .map(|_| String::from_utf8(told.message().unwrap().to_vec()).unwrap())
                        .collect(),
                )
            }
            RELAY => {
                let status = reader.byte().unwrap();
                let given = reader.message().unwrap();
                let (code, key) = given.split_at(given.len().min(6));
                Arrived::Relay(status, String::from_utf8(code.to_vec()).unwrap(), key.to_vec())
            }
            other => panic!("no entry of kind {other}"),
        });
    }
    arrived
}

/// A batch to send, as the C# writes it.
#[derive(Default)]
struct Sending(Vec<u8>);

impl Sending {
    fn for_server(mut self, channel: u8, message: &[u8]) -> Self {
        self.0.push(TO_SERVER);
        self.message(channel, message)
    }

    fn for_player(mut self, player: ClientId, channel: u8, message: &[u8]) -> Self {
        self.0.push(TO_PLAYER);
        self.0.extend_from_slice(&player.to_le_bytes());
        self.message(channel, message)
    }

    fn for_all(mut self, except: ClientId, channel: u8, message: &[u8]) -> Self {
        self.0.push(TO_ALL);
        self.0.extend_from_slice(&except.to_le_bytes());
        self.message(channel, message)
    }

    fn message(mut self, channel: u8, message: &[u8]) -> Self {
        self.0.push(channel);
        self.0.extend_from_slice(&(message.len() as u32).to_le_bytes());
        self.0.extend_from_slice(message);
        self
    }
}

/// Frames of every side, each receiving then sending nothing, until `done` says so of what they
/// received, which is gathered per side; five seconds at most.
pub(super) fn frames(
    sides: &mut [&mut Network],
    mut done: impl FnMut(&[Vec<Arrived>]) -> bool,
) -> Vec<Vec<Arrived>> {
    let mut gathered = vec![Vec::new(); sides.len()];
    let started = Instant::now();
    loop {
        for (side, network) in sides.iter_mut().enumerate() {
            gathered[side].extend(read(network.receive().unwrap()));
            network.send(&[]).unwrap();
        }
        if done(&gathered) {
            return gathered;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came: {gathered:?}");
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A network that serves this computer alone, which a firewall asks nothing of.
pub(super) fn here() -> Network {
    let mut network = Network::default();
    network.serve_here_only(true);
    network
}

pub(super) fn served(hosts: bool) -> (Network, String) {
    let mut server = here();
    server.serve(0, 4, PROTOCOL, hosts, None, None, Project::NONE, &[1; 32]).unwrap();
    let address = format!("127.0.0.1:{}", server.port());
    (server, address)
}

/// A server and a player on this machine: the player joins, both are told, and messages cross
/// both ways, one to the player and one to everyone.
/// Every reason a connection ends crosses as `NetLeaveReason`'s number for it
/// (`dotnet/src/Abyss.Core/Network.cs`), the system refusing to send among them.
#[test]
fn every_reason_crosses_as_its_csharp_number() {
    for (why, number) in [
        (DisconnectReason::DisconnectedByClient, 1),
        (DisconnectReason::DisconnectedByServer, 2),
        (DisconnectReason::TimedOut, 3),
        (DisconnectReason::ServerFull, 4),
        (DisconnectReason::OtherProtocol, 5),
        (DisconnectReason::Transport, 6),
        (DisconnectReason::TokenRefused, 7),
        (DisconnectReason::Unreachable, 8),
    ] {
        assert_eq!(reason(why), number, "{why:?}");
    }
}

#[test]
fn a_player_joins_a_server_and_messages_cross() {
    let (mut server, address) = served(false);
    assert_eq!(server.mode(), NetMode::Server);
    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[11; 32]).unwrap();
    assert_eq!(player.mode(), NetMode::Client);

    let joined = frames(&mut [&mut server, &mut player], |seen| {
        seen[0].contains(&Arrived::Joined(1)) && seen[1].contains(&Arrived::Connected(1))
    });
    assert_eq!(joined[0], [Arrived::Joined(1)]);
    assert_eq!(player.player(), 1);
    assert_eq!(server.player_count(), 1);

    player.send(&Sending::default().for_server(2, b"ready").0).unwrap();
    server
        .send(
            &Sending::default()
                .for_player(1, 2, b"welcome")
                .for_all(0, 0, b"tick")
                .for_all(0, 3, b"where")
                .0,
        )
        .unwrap();
    let talked =
        frames(&mut [&mut server, &mut player], |seen| seen[0].len() == 1 && seen[1].len() == 3);
    assert_eq!(talked[0], [Arrived::ToServer(1, b"ready".to_vec())]);
    assert!(talked[1].contains(&Arrived::ToClient(b"welcome".to_vec())));
    assert!(talked[1].contains(&Arrived::ToClient(b"tick".to_vec())));
    assert!(talked[1].contains(&Arrived::ToClient(b"where".to_vec())));
}

/// A server listens for WebSockets on the TCP port of its UDP port's number: a player that joins at
/// a `ws://` address is taken over one, beside a player over UDP, and messages cross to both.
#[test]
fn a_player_joins_over_a_websocket_beside_one_over_udp() {
    let (mut server, address) = served(false);
    let mut by_udp = Network::default();
    by_udp.join(&address, PROTOCOL, None, &[15; 32]).unwrap();
    let mut by_web = Network::default();
    by_web.join(&format!("ws://{address}"), PROTOCOL, None, &[16; 32]).unwrap();
    assert_eq!(by_web.mode(), NetMode::Client);

    frames(&mut [&mut server, &mut by_udp, &mut by_web], |seen| {
        seen[1].iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
            && seen[2].iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
    });
    assert_eq!(server.player_count(), 2);
    let web = by_web.player();

    by_web.send(&Sending::default().for_server(2, b"from a page").0).unwrap();
    server.send(&Sending::default().for_all(0, 2, b"to everyone").0).unwrap();
    let talked = frames(&mut [&mut server, &mut by_udp, &mut by_web], |seen| {
        !seen[0].is_empty() && !seen[1].is_empty() && !seen[2].is_empty()
    });
    assert_eq!(talked[0], [Arrived::ToServer(web, b"from a page".to_vec())]);
    assert_eq!(talked[1], [Arrived::ToClient(b"to everyone".to_vec())]);
    assert_eq!(talked[2], [Arrived::ToClient(b"to everyone".to_vec())]);

    // The server gone, its WebSocket player is told at once.
    server.stop();
    drop(server);
    let gone = frames(&mut [&mut by_web], |seen| !seen[0].is_empty());
    assert!(matches!(gone[0][..], [Arrived::Disconnected(_)]));
}

/// A server knows how its connection to each player is doing, and a player its connection to the
/// server: a round trip measured once what one side sent is answered. A host's own player and a
/// player the server does not have have no connection.
#[test]
fn a_connection_says_how_it_is_doing() {
    let (mut host, address) = served(true);
    let mut player = Network::default();
    assert!(player.stats(0).is_none());
    player.join(&address, PROTOCOL, None, &[13; 32]).unwrap();
    frames(&mut [&mut host, &mut player], |seen| seen[1].contains(&Arrived::Connected(2)));

    let started = Instant::now();
    loop {
        for side in [&mut host, &mut player] {
            side.receive().unwrap();
            side.send(&Sending::default().for_server(2, b"hello").0).unwrap();
        }
        let server_side = host.stats(2).unwrap();
        let player_side = player.stats(0).unwrap();
        if server_side.rtt > 0.0 && player_side.rtt > 0.0 {
            assert!(server_side.bytes_received_per_second > 0.0);
            assert!(player_side.bytes_sent_per_second > 0.0);
            break;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "no round trip measured");
        std::thread::sleep(Duration::from_millis(2));
    }

    assert!(host.stats(1).is_none());
    assert!(host.stats(9).is_none());
}

/// A host is a server with a player of its own, number 1, joined and connected at once, whose
/// messages to its server and from it never cross the network; a player from elsewhere is
/// number 2, and a message to everyone reaches both.
#[test]
fn a_host_plays_on_its_own_server() {
    let (mut host, address) = served(true);
    assert_eq!((host.mode(), host.player(), host.player_count()), (NetMode::Host, 1, 1));
    assert_eq!(read(host.receive().unwrap()), [Arrived::Joined(1), Arrived::Connected(1)]);

    host.send(
        &Sending::default().for_server(2, b"from the host").for_player(1, 2, b"to the host").0,
    )
    .unwrap();
    assert_eq!(
        read(host.receive().unwrap()),
        [
            Arrived::ToServer(1, b"from the host".to_vec()),
            Arrived::ToClient(b"to the host".to_vec())
        ]
    );

    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[12; 32]).unwrap();
    frames(&mut [&mut host, &mut player], |seen| seen[1].contains(&Arrived::Connected(2)));
    assert_eq!(host.player_count(), 2);

    host.send(&Sending::default().for_all(0, 2, b"everyone").0).unwrap();
    host.send(&Sending::default().for_all(2, 2, b"all but 2").0).unwrap();
    let heard = frames(&mut [&mut host, &mut player], |seen| {
        seen[0].len() == 2 && seen[1].contains(&Arrived::ToClient(b"everyone".to_vec()))
    });
    assert_eq!(
        heard[0],
        [Arrived::ToClient(b"everyone".to_vec()), Arrived::ToClient(b"all but 2".to_vec())]
    );
    assert!(!heard[1].contains(&Arrived::ToClient(b"all but 2".to_vec())));
}

/// Stopping tells the other side: a player leaving is told the server, and a server stopping, its
/// players.
#[test]
fn stopping_is_told_the_other_side() {
    let (mut server, address) = served(false);
    let mut first = Network::default();
    let mut second = Network::default();
    first.join(&address, PROTOCOL, None, &[21; 32]).unwrap();
    second.join(&address, PROTOCOL, None, &[22; 32]).unwrap();
    frames(&mut [&mut server, &mut first, &mut second], |seen| {
        seen[1]
            .iter()
            .chain(&seen[2])
            .filter(|entry| matches!(entry, Arrived::Connected(_)))
            .count()
            == 2
    });

    let leaving = first.player();
    first.stop();
    assert_eq!(first.mode(), NetMode::Off);
    let left = frames(&mut [&mut server], |seen| {
        seen[0].iter().any(|entry| matches!(entry, Arrived::Left(..)))
    });
    assert_eq!(left[0], [Arrived::Left(leaving, reason(DisconnectReason::DisconnectedByClient))]);

    server.stop();
    let told = frames(&mut [&mut second], |seen| !seen[0].is_empty());
    assert_eq!(told[0], [Arrived::Disconnected(reason(DisconnectReason::DisconnectedByServer))]);
}

/// A player of another version of the game is told so, and the server never hears of it.
#[test]
fn a_player_of_another_version_is_refused() {
    let (mut server, address) = served(false);
    let mut player = Network::default();
    player.join(&address, PROTOCOL + 1, None, &[31; 32]).unwrap();

    let refused = frames(&mut [&mut server, &mut player], |seen| !seen[1].is_empty());
    assert_eq!(refused[1], [Arrived::Disconnected(reason(DisconnectReason::OtherProtocol))]);
    assert!(refused[0].is_empty());
}

/// A server with a key refuses a player with no token, saying why, and takes one with a token made
/// with the key, as the account it names and with the data it carries. Bytes that are no token,
/// and a token with more data than one carries, are refused as the call is made.
#[test]
fn a_server_with_a_key_takes_players_with_its_tokens() {
    let key = [0x42; 32];
    let mut server = here();
    server.serve(0, 4, PROTOCOL, false, Some(key), None, Project::NONE, &[1; 32]).unwrap();
    let address = format!("127.0.0.1:{}", server.port());

    let mut stranger = Network::default();
    stranger.join(&address, PROTOCOL, None, &[51; 32]).unwrap();
    let refused = frames(&mut [&mut server, &mut stranger], |seen| !seen[1].is_empty());
    assert_eq!(refused[1], [Arrived::Disconnected(reason(DisconnectReason::TokenRefused))]);

    let expires = SystemTime::now().duration_since(UNIX_EPOCH).unwrap().as_secs() + 60;
    let token = make_token(&key, 42, b"red team", expires, &[2; 32]).unwrap();
    let mut player = Network::default();
    player.join(&address, PROTOCOL, Some(&token), &[52; 32]).unwrap();
    let joined = frames(&mut [&mut server, &mut player], |seen| {
        !seen[0].is_empty() && seen[1].contains(&Arrived::Connected(1))
    });
    assert_eq!(joined[0], [Arrived::JoinedAs(1, 42, b"red team".to_vec())]);

    assert!(matches!(
        player.join(&address, PROTOCOL, Some(b"no token"), &[53; 32]),
        Err(AbyssError::InvalidChoice(_))
    ));
    assert!(matches!(
        make_token(&key[..31], 1, b"", expires, &[3; 32]),
        Err(AbyssError::InvalidChoice(_))
    ));
    assert!(matches!(
        make_token(&key, 1, &[0; 257], expires, &[3; 32]),
        Err(AbyssError::InvalidChoice(_))
    ));
}

/// A server lets a player go, and the player is told.
#[test]
fn a_server_lets_a_player_go() {
    let (mut server, address) = served(false);
    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[41; 32]).unwrap();
    frames(&mut [&mut server, &mut player], |seen| seen[1].contains(&Arrived::Connected(1)));

    server.kick(1);
    let told = frames(&mut [&mut server, &mut player], |seen| !seen[1].is_empty());
    assert_eq!(told[1], [Arrived::Disconnected(reason(DisconnectReason::DisconnectedByServer))]);
    assert_eq!(told[0], [Arrived::Left(1, reason(DisconnectReason::DisconnectedByServer))]);
    assert_eq!(server.player_count(), 0);
}

/// An address is a machine and a port, the default port where it names none; one that names no
/// machine is refused, saying so, and a port another server has is too.
#[test]
fn addresses_and_ports() {
    assert_eq!(resolved("127.0.0.1:9000").unwrap().port(), 9000);
    assert_eq!(resolved("127.0.0.1").unwrap().port(), DEFAULT_PORT);
    assert_eq!(resolved("[::1]:9000").unwrap().port(), 9000);
    assert_eq!(resolved("::1").unwrap().port(), DEFAULT_PORT);
    assert_eq!(resolved("localhost").unwrap().port(), DEFAULT_PORT);
    assert!(matches!(resolved("no such machine.invalid"), Err(AbyssError::Network(_))));

    let (server, _) = served(false);
    let Role::Server { socket, .. } = &server.role else { panic!("it serves") };
    let ServerSocket::Udp(udp) = socket.as_ref() else { panic!("it serves on UDP") };
    assert!(udp.local_addr().unwrap().ip().is_loopback(), "on this computer alone, as asked");
    let mut another = here();
    let taken =
        another.serve(server.port(), 4, PROTOCOL, false, None, None, Project::NONE, &[1; 32]);
    assert!(matches!(taken, Err(AbyssError::Network(why)) if why.contains("cannot serve")));
    assert_eq!(another.mode(), NetMode::Off);
    assert!(matches!(
        another.serve(0, 0, PROTOCOL, false, None, None, Project::NONE, &[1; 32]),
        Err(AbyssError::InvalidChoice(_))
    ));
}

/// A batch cut short, of a kind no batch has, or naming no channel there is, is refused, and what
/// came before it is sent.
#[test]
fn a_wrong_batch_is_refused() {
    let (mut server, _) = served(true);
    server.receive().unwrap();
    let whole = Sending::default().for_server(2, b"kept").0;

    let mut cut = whole.clone();
    cut.extend_from_slice(&Sending::default().for_server(2, b"cut").0[..4]);
    assert!(matches!(server.send(&cut), Err(AbyssError::InvalidChoice(_))));
    assert!(matches!(server.send(&[99]), Err(AbyssError::InvalidChoice(_))));
    assert!(matches!(
        server.send(&Sending::default().for_server(4, b"no channel").0),
        Err(AbyssError::InvalidChoice(_))
    ));
    assert_eq!(read(server.receive().unwrap()), [Arrived::ToServer(1, b"kept".to_vec())]);
}

/// A worse network made on purpose holds what each side sends: a round trip as long as both sides'
/// delays at least, kept across a stop and a join.
#[test]
fn a_worse_network_holds_what_is_sent() {
    let held = Conditions { delay: Duration::from_millis(50), loss: 0.0 };
    let (mut server, address) = served(false);
    server.simulate(held);
    let mut player = Network::default();
    player.simulate(held);
    player.stop();
    assert_eq!(player.conditions(), held);
    player.join(&address, PROTOCOL, None, &[14; 32]).unwrap();
    frames(&mut [&mut server, &mut player], |seen| seen[1].contains(&Arrived::Connected(1)));

    let started = Instant::now();
    loop {
        for side in [&mut server, &mut player] {
            side.receive().unwrap();
            side.send(&Sending::default().for_server(2, b"hello").0).unwrap();
        }
        let measured = player.stats(0).unwrap().rtt;
        if measured > 0.0 {
            assert!(measured >= 0.09, "a round trip of {measured} s through 100 ms of delay");
            break;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "no round trip measured");
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A relay on this computer's own address: abyss-net's, on a UDP socket and WebSockets, pumped by
/// hand.
struct LocalRelay {
    socket: std::net::UdpSocket,
    websockets: abyss_net::ws::WebSockets,
    relay: abyss_net::relay::Relay,
    started: Instant,
}

/// Sends `datagram` to `to` as the relay program does: over its WebSocket for a side on one.
fn relay_send(
    socket: &std::net::UdpSocket,
    websockets: &mut abyss_net::ws::WebSockets,
    to: SocketAddr,
    datagram: &[u8],
) {
    if abyss_net::ws::is_marked(&to) {
        websockets.send(to, datagram);
    } else {
        let _ = socket.send_to(datagram, to);
    }
}

impl LocalRelay {
    fn new() -> Self {
        let socket = std::net::UdpSocket::bind("127.0.0.1:0").unwrap();
        socket.set_nonblocking(true).unwrap();
        let websockets = abyss_net::ws::WebSockets::bind("127.0.0.1:0".parse().unwrap()).unwrap();
        let limits = abyss_net::relay::Limits::default();
        let relay = abyss_net::relay::Relay::new(limits, &[4; 32], Duration::ZERO);
        Self { socket, websockets, relay, started: Instant::now() }
    }

    /// A relay with a service, which answers for projects as the test says.
    fn with_service() -> Self {
        let relay = Self::new();
        let limits = abyss_net::relay::Limits::default();
        let served = abyss_net::relay::Relay::new(limits, &[4; 32], Duration::ZERO).with_service();
        Self { relay: served, ..relay }
    }

    fn address(&self) -> String {
        self.socket.local_addr().unwrap().to_string()
    }

    fn websocket_url(&self) -> String {
        format!("ws://{}", self.websockets.local_addr().unwrap())
    }

    fn pump(&mut self) {
        let Self { socket, websockets, relay, started } = self;
        relay
            .update(started.elapsed(), |to, datagram| relay_send(socket, websockets, to, datagram));
        let mut buffer = [0u8; 2048];
        while let Ok((length, from)) = socket.recv_from(&mut buffer) {
            relay.receive(from, &buffer[..length], |to, datagram| {
                relay_send(socket, websockets, to, datagram);
            });
        }
        let (mut arrived, mut closed) = (Vec::new(), Vec::new());
        websockets.read(
            |from, datagram| arrived.push((from, datagram.to_vec())),
            |from| {
                closed.push(from);
            },
        );
        for (from, datagram) in arrived {
            relay.receive(from, &datagram, |to, datagram| {
                relay_send(socket, websockets, to, datagram);
            });
        }
        for from in closed {
            relay.gone(from, |to, datagram| relay_send(socket, websockets, to, datagram));
        }
        websockets.flush();
    }
}

/// Frames of every side and of the relay, as [`frames`] runs them.
fn relayed_frames(
    relay: &mut LocalRelay,
    sides: &mut [&mut Network],
    mut done: impl FnMut(&[Vec<Arrived>]) -> bool,
) -> Vec<Vec<Arrived>> {
    let mut gathered = vec![Vec::new(); sides.len()];
    let started = Instant::now();
    loop {
        for (side, network) in sides.iter_mut().enumerate() {
            gathered[side].extend(read(network.receive().unwrap()));
            network.send(&[]).unwrap();
        }
        relay.pump();
        if done(&gathered) {
            return gathered;
        }
        assert!(started.elapsed() < Duration::from_secs(5), "never came: {gathered:?}");
        std::thread::sleep(Duration::from_millis(2));
    }
}

/// A host serving through a relay is told the code its relay gave, once; a player joins its game
/// by the code, written as a person might, through the relay; a message crosses; and the player is
/// told as the host stops.
#[test]
fn a_player_joins_a_host_by_its_relay_code() {
    let mut relay = LocalRelay::new();
    let mut host = here();
    host.serve(0, 4, PROTOCOL, true, None, Some(&relay.address()), Project::NONE, &[1; 32])
        .unwrap();
    let told = relayed_frames(&mut relay, &mut [&mut host], |told| {
        told[0].iter().any(|arrived| matches!(arrived, Arrived::Relay(2, ..)))
    });
    let relayed: Vec<&Arrived> =
        told[0].iter().filter(|arrived| matches!(arrived, Arrived::Relay(..))).collect();
    let [Arrived::Relay(1, opening, _), Arrived::Relay(2, code, key)] = relayed[..] else {
        panic!("{relayed:?}");
    };
    assert!(opening.is_empty());
    assert_eq!((code.len(), key.len()), (6, 16));

    let mut player = Network::default();
    let written = format!("{}-{}", &code[..3], code[3..].to_lowercase());
    player.join_code(&written, Some(&relay.address()), PROTOCOL, None, &[2; 32]).unwrap();
    relayed_frames(&mut relay, &mut [&mut host, &mut player], |told| {
        told[0].contains(&Arrived::Joined(2)) && told[1].contains(&Arrived::Connected(2))
    });

    player.send(&Sending::default().for_server(0, b"through").0).unwrap();
    let told = relayed_frames(&mut relay, &mut [&mut host, &mut player], |told| {
        told[0].iter().any(|arrived| matches!(arrived, Arrived::ToServer(2, _)))
    });
    assert!(told[0].contains(&Arrived::ToServer(2, b"through".to_vec())));
    assert!(!told[0].iter().any(|arrived| matches!(arrived, Arrived::Relay(..))), "told once");

    host.stop();
    relayed_frames(&mut relay, &mut [&mut player], |told| {
        told[0].contains(&Arrived::Disconnected(2))
    });
    assert_eq!(relay.relay.games(), 0);
}

/// A host through a relay on a WebSocket, as a browser's always is, listens on no port and is given
/// a code; a player joins by it, and is told as the host stops.
#[test]
fn a_host_through_a_relay_on_a_websocket_listens_on_no_port() {
    let mut relay = LocalRelay::new();
    let mut host = here();
    host.serve(0, 4, PROTOCOL, true, None, Some(&relay.websocket_url()), Project::NONE, &[1; 32])
        .unwrap();
    assert_eq!((host.mode(), host.port()), (NetMode::Host, 0));
    let told = relayed_frames(&mut relay, &mut [&mut host], |told| {
        told[0].iter().any(|arrived| matches!(arrived, Arrived::Relay(2, ..)))
    });
    let Some(Arrived::Relay(_, code, _)) =
        told[0].iter().find(|arrived| matches!(arrived, Arrived::Relay(2, ..)))
    else {
        panic!("{told:?}");
    };

    let mut player = Network::default();
    player.join_code(code, Some(&relay.address()), PROTOCOL, None, &[2; 32]).unwrap();
    relayed_frames(&mut relay, &mut [&mut host, &mut player], |told| {
        told[0].contains(&Arrived::Joined(2)) && told[1].contains(&Arrived::Connected(2))
    });
    host.send(&Sending::default().for_player(2, 0, b"from a page").0).unwrap();
    relayed_frames(&mut relay, &mut [&mut host, &mut player], |told| {
        told[1].contains(&Arrived::ToClient(b"from a page".to_vec()))
    });

    host.stop();
    relayed_frames(&mut relay, &mut [&mut player], |told| {
        told[0].contains(&Arrived::Disconnected(2))
    });
    assert_eq!(relay.relay.games(), 0);
}

/// What is no code is refused before anything is stopped or opened.
#[test]
fn a_code_is_six_of_its_symbols() {
    let mut player = Network::default();
    for wrong in ["", "ABC", "ABCDEFG", "ABC10O"] {
        let refused = player.join_code(wrong, Some("127.0.0.1:1"), PROTOCOL, None, &[2; 32]);
        assert!(matches!(refused, Err(AbyssError::InvalidChoice(_))), "{wrong}: {refused:?}");
    }
    assert_eq!(player.mode(), NetMode::Off);
}

/// A host names its project to the relay, which tells it why it refused a game: the host names no
/// project, or one the relay's service does not know, or one that used its allowance.
#[test]
fn a_host_is_told_why_the_relay_refused_its_project() {
    use abyss_net::relay::Answer;
    for (project, answer, status) in [
        (Project::NONE, None, 7),
        (Project([1; 16]), Some(Answer::Unknown), 7),
        (Project([2; 16]), Some(Answer::OverAllowance), 8),
        (Project([3; 16]), Some(Answer::Allowed), 2),
    ] {
        let mut relay = LocalRelay::with_service();
        if let Some(answer) = answer {
            relay.relay.answer(project, answer);
        }
        let mut host = here();
        host.serve(0, 4, PROTOCOL, true, None, Some(&relay.address()), project, &[1; 32]).unwrap();
        let told = relayed_frames(&mut relay, &mut [&mut host], |told| {
            told[0].iter().any(|arrived| matches!(arrived, Arrived::Relay(said, ..) if *said != 1))
        });
        let said = told[0].iter().rev().find_map(|arrived| match arrived {
            Arrived::Relay(said, ..) => Some(*said),
            _ => None,
        });
        assert_eq!(said, Some(status), "{project:?}");
    }
}

/// A player's controls for a step, as a game's C# input component would hold them.
#[repr(C)]
#[derive(bevy_ecs::component::Component, Clone, Copy, Debug, Default, PartialEq)]
struct Steer(f32);

/// A world with `Steer` an input of `network`'s.
pub(super) fn steering(network: &mut Network) -> (World, ComponentId) {
    let mut world = World::new();
    let steer = world.register_component::<Steer>();
    network.input_kind(&mut world, steer, 7, Vec::new()).unwrap();
    (world, steer)
}

/// A player's steps are numbered as its server's, ahead of them, as soon as the server's clock
/// comes; each step's inputs cross, and the server writes them into the entity the player owns at
/// its own step of the same number: one step's each step, in order.
#[test]
fn a_player_s_inputs_reach_the_entity_it_owns_on_its_server() {
    let (mut server, address) = served(false);
    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[31; 32]).unwrap();
    frames(&mut [&mut server, &mut player], |seen| {
        seen[1].iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
    });
    let me = player.player();

    let (mut served_world, _) = steering(&mut server);
    let (mut playing, steer) = steering(&mut player);
    let theirs = served_world
        .spawn((Steer(0.0), replication::Networked { id: 1, owner: me, ..Default::default() }))
        .id();
    let mine = playing
        .spawn((Steer(0.0), replication::Networked { id: 1, owner: me, ..Default::default() }))
        .id();

    let mut read = Vec::new();
    for step in 1..=200u64 {
        server.receive().unwrap();
        server.commit_inputs(&mut served_world, step, &[]).unwrap();
        read.push(served_world.get::<Steer>(theirs).unwrap().0);
        server.send(&[]).unwrap();

        player.receive().unwrap();
        let set = step as f32;
        let mut batch = Vec::new();
        batch.extend_from_slice(&(steer.index() as u32).to_le_bytes());
        batch.extend_from_slice(&4u32.to_le_bytes());
        batch.extend_from_slice(&set.to_le_bytes());
        player.commit_inputs(&mut playing, step, &batch).unwrap();
        assert_eq!(playing.get::<Steer>(mine).unwrap().0, set, "its own at once");
        player.send(&[]).unwrap();
        std::thread::sleep(Duration::from_millis(1));
    }

    assert!(player.clock().is_set());
    assert!(read.iter().all(|&x| x.fract() == 0.0 && (0.0..=200.0).contains(&x)), "{read:?}");
    assert!(read.windows(2).all(|two| two[1] >= two[0]), "in order: {read:?}");
    let next = read[100..].windows(2).filter(|two| two[1] == two[0] + 1.0).count();
    assert!(next >= 90, "one step's each step: {read:?}");
}

/// A player's fixed clock gathers time toward its next step faster or slower than the game's, by
/// as much as its clock says; a world with no network is left as it is.
#[test]
fn a_player_s_fixed_clock_runs_as_fast_as_its_clock_says() {
    use bevy_ecs::system::RunSystemOnce;

    for late in [true, false] {
        let mut network = Network::default();
        network.clock.step(1);
        network.clock.told(10, 0, 0, 0, 0.0, 1.0 / 60.0);
        let first = network.clock.step(2).unwrap();
        for _ in 0..100 {
            let numbering = network.clock.numbering();
            network.clock.told(10, first, numbering, if late { -3 } else { 12 }, 0.0, 1.0 / 60.0);
        }
        let rate = network.clock().rate();
        assert_eq!(rate > 0.0, late, "{rate}");

        let mut world = World::new();
        world.insert_resource(network);
        let mut game = Time::<Virtual>::default();
        game.advance_by(Duration::from_millis(100));
        world.insert_resource(game);
        let mut fixed = Time::<Fixed>::default();
        fixed.accumulate_overstep(Duration::from_millis(10));
        world.insert_resource(fixed);
        world.run_system_once(nudge_fixed_clock).unwrap();
        let overstep = world.resource::<Time<Fixed>>().overstep().as_secs_f64();
        assert!((overstep - (0.010 + 0.1 * rate)).abs() < 1e-6, "{overstep} at {rate}");
    }

    let mut world = World::new();
    world.insert_resource(Time::<Fixed>::default());
    world.run_system_once(nudge_fixed_clock).unwrap();
    assert_eq!(world.resource::<Time<Fixed>>().overstep(), Duration::ZERO);
}

/// A player's inputs say which moment of its server its screen showed as they were set, and the
/// server, at its step of the same number, answers where the player saw its entities then: a runner
/// a meter further each step, seen the delay copies are shown at and a little more behind. A shared
/// clock, and so a moment, comes with the game's inputs.
#[test]
fn a_server_knows_where_a_player_saw_its_entities() {
    let (mut server, address) = served(false);
    let mut player = Network::default();
    player.join(&address, PROTOCOL, None, &[31; 32]).unwrap();
    frames(&mut [&mut server, &mut player], |seen| {
        seen[1].iter().any(|arrived| matches!(arrived, Arrived::Connected(_)))
    });
    let me = player.player();

    // A shared clock comes with inputs, which a shot crosses in.
    let (mut served_world, _) = steering(&mut server);
    let (mut playing, _) = steering(&mut player);
    let runner = served_world
        .spawn((
            replication::Networked::default(),
            replication::NetPrefab([5, 6]),
            Transform::default(),
        ))
        .id();

    let mut seen = Vec::new();
    for step in 1..=150u64 {
        server.receive().unwrap();
        server.replicate_in(&mut served_world);
        server.step_begin(&mut served_world, step);
        server.commit_inputs(&mut served_world, step, &[]).unwrap();
        if let Some(lag) = server.inputs.lag(me) {
            let answer = server.seen_by(&served_world, me).to_vec();
            seen.push((step, lag, answer));
        }
        served_world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        server.step_taken(&mut served_world, step);
        server.replicate_out(&mut served_world);
        server.send(&[]).unwrap();

        player.receive().unwrap();
        player.replicate_in(&mut playing);
        player.step_begin(&mut playing, step);
        player.commit_inputs(&mut playing, step, &[]).unwrap();
        player.step_taken(&mut playing, step);
        player.replicate_out(&mut playing);
        player.send(&[]).unwrap();
        std::thread::sleep(Duration::from_millis(16));
    }

    assert!(seen.len() >= 30, "the player said its moment: {}", seen.len());
    for (step, lag, answer) in &seen[seen.len() - 30..] {
        // Six steps of delay, two of the player's margin, and what crossing took.
        assert!((4.0..=30.0).contains(lag), "step {step}: {lag} steps behind");
        assert_eq!(answer.len(), rewind::SEEN_BYTES, "step {step}: the runner alone");
        assert_eq!(answer[..8], runner.to_bits().to_le_bytes());
        let x = f32::from_le_bytes(answer[8..12].try_into().unwrap());
        let moment = *step as f64 - lag;
        assert!((f64::from(x) - moment).abs() < 1e-3, "step {step}: at {x}, seen at {moment}");
    }
    assert!(player.seen_by(&playing, me).is_empty(), "a player answers nothing");
}

/// A server whose game has no inputs keeps nothing of where its entities were: its players never
/// say what their screens showed, so nothing would ask. One with inputs does.
#[test]
fn a_server_without_inputs_keeps_nothing_of_where_entities_were() {
    let (mut server, _) = served(false);
    let mut world = World::new();
    let runner = world
        .spawn((
            replication::Networked::default(),
            replication::NetPrefab([5, 6]),
            Transform::default(),
        ))
        .id();
    for step in 1..=10u64 {
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        server.step_taken(&mut world, step);
    }
    assert!(!server.rewind.keeps_any());

    let (mut world, _) = steering(&mut server);
    let runner = world
        .spawn((
            replication::Networked::default(),
            replication::NetPrefab([5, 6]),
            Transform::default(),
        ))
        .id();
    for step in 1..=10u64 {
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        server.step_taken(&mut world, step);
    }
    assert!(server.rewind.keeps_any());
}

/// A host's own player sees its server's entities where they are, with no network between: a
/// server never answers that it saw them elsewhere.
#[test]
fn a_host_s_own_player_saw_everything_where_it_is() {
    let (mut host, _) = served(true);
    let (mut world, _) = steering(&mut host);
    let runner = world
        .spawn((
            replication::Networked::default(),
            replication::NetPrefab([5, 6]),
            Transform::default(),
        ))
        .id();
    for step in 1..=20u64 {
        host.receive().unwrap();
        host.step_begin(&mut world, step);
        host.commit_inputs(&mut world, step, &[]).unwrap();
        let me = host.player();
        assert!(host.seen_by(&world, me).is_empty(), "step {step}");
        world.get_mut::<Transform>(runner).unwrap().translation.x = step as f32;
        host.step_taken(&mut world, step);
        host.replicate_out(&mut world);
        host.send(&[]).unwrap();
    }
}
