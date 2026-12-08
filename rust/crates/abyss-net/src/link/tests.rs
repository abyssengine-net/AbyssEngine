use std::net::{Ipv4Addr, SocketAddr};

use super::*;
use crate::DefaultChannel;

/// A frame of a game at 60 frames a second.
const FRAME: Duration = Duration::from_micros(16_667);

const PROTOCOL: u64 = 0xAB15_5000;

fn setup(protocol: u64) -> LinkSetup {
    LinkSetup { protocol, ..LinkSetup::default() }
}

fn address(player: usize) -> SocketAddr {
    SocketAddr::from((Ipv4Addr::LOCALHOST, 40_000 + player as u16))
}

/// A server and its players on a network of their own, frames passing on one clock, which loses
/// what `lose` says to.
struct Net {
    now: Duration,
    server: Server,
    clients: Vec<Client>,
    /// Whether to lose the datagram with this number, counting every one sent either way.
    lose: Box<dyn FnMut(usize) -> bool>,
    sent: usize,
    /// Which players are still running: a stopped one neither sends nor reads.
    running: Vec<bool>,
}

impl Net {
    fn new(max_clients: usize) -> Self {
        Self {
            now: Duration::ZERO,
            server: Server::new(setup(PROTOCOL), max_clients, Duration::ZERO),
            clients: Vec::new(),
            lose: Box::new(|_| false),
            sent: 0,
            running: Vec::new(),
        }
    }

    fn join(&mut self, protocol: u64, nonce: u64) -> usize {
        self.clients.push(Client::new(setup(protocol), nonce, self.now));
        self.running.push(true);
        self.clients.len() - 1
    }

    /// One frame: every side moves its clock on and sends, and what was sent arrives.
    fn frame(&mut self) {
        self.now += FRAME;
        for (player, client) in self.clients.iter_mut().enumerate() {
            if !self.running[player] {
                continue;
            }
            client.update(self.now);
            let datagrams: Vec<Vec<u8>> = client.take_datagrams().collect();
            for datagram in datagrams {
                self.sent += 1;
                if !(self.lose)(self.sent) {
                    self.server.receive(address(player), &datagram);
                }
            }
        }

        self.server.update(self.now);
        let datagrams: Vec<(SocketAddr, Vec<u8>)> = self.server.take_datagrams().collect();
        for (to, datagram) in datagrams {
            self.sent += 1;
            if (self.lose)(self.sent) {
                continue;
            }
            if let Some(player) = (0..self.clients.len()).find(|&player| address(player) == to)
                && self.running[player]
            {
                self.clients[player].receive(&datagram);
            }
        }
    }

    fn frames(&mut self, count: usize) {
        for _ in 0..count {
            self.frame();
        }
    }

    fn events(&mut self) -> Vec<ServerEvent> {
        std::iter::from_fn(|| self.server.take_event()).collect()
    }
}

fn reliable() -> u8 {
    DefaultChannel::ReliableOrdered.into()
}

/// A player asks, the server takes it, and messages cross both ways.
#[test]
fn a_player_joins_and_messages_cross_both_ways() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    assert_eq!(net.clients[player].status(), ClientStatus::Connecting);

    net.frames(3);
    assert_eq!(net.events(), [ServerEvent::Connected(1)]);
    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));

    net.clients[player].send(reliable(), &b"hello server"[..]);
    net.server.send(1, reliable(), &b"hello player"[..]);
    net.frames(3);
    assert_eq!(net.server.receive_message(1, reliable()).as_deref(), Some(&b"hello server"[..]));
    assert_eq!(
        net.clients[player].receive_message(reliable()).as_deref(),
        Some(&b"hello player"[..])
    );
    assert_eq!(net.server.clients().collect::<Vec<_>>(), [1]);
}

/// Reliable messages arrive, all of them and in order, through a network losing every third
/// datagram either way; and a message too large for one packet is put back together.
#[test]
fn reliable_messages_arrive_in_order_through_loss() {
    let mut net = Net::new(4);
    net.lose = Box::new(|sent| sent % 3 == 0);
    let player = net.join(PROTOCOL, 7);
    net.frames(10);
    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));

    for number in 0..50u32 {
        net.clients[player].send(reliable(), number.to_be_bytes().to_vec());
    }
    let large: Vec<u8> = (0..5000).map(|at| (at % 251) as u8).collect();
    net.server.send(1, reliable(), large.clone());
    net.frames(120);

    let arrived: Vec<u32> = std::iter::from_fn(|| net.server.receive_message(1, reliable()))
        .map(|message| u32::from_be_bytes(message[..].try_into().unwrap()))
        .collect();
    assert_eq!(arrived, (0..50).collect::<Vec<_>>());
    assert_eq!(net.clients[player].receive_message(reliable()).as_deref(), Some(&large[..]));
}

/// A player of another version of the game is refused, and the server keeps no player for it.
#[test]
fn another_protocol_is_refused() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL + 1, 7);
    net.frames(3);

    assert_eq!(
        net.clients[player].status(),
        ClientStatus::Disconnected(DisconnectReason::OtherProtocol)
    );
    assert_eq!(net.server.client_count(), 0);
    assert!(net.events().is_empty());
}

/// A server with no room refuses the next player, and keeps the ones it has.
#[test]
fn a_full_server_refuses_the_next_player() {
    let mut net = Net::new(1);
    let first = net.join(PROTOCOL, 1);
    let second = net.join(PROTOCOL, 2);
    net.frames(3);

    assert_eq!(net.clients[first].status(), ClientStatus::Connected(1));
    assert_eq!(
        net.clients[second].status(),
        ClientStatus::Disconnected(DisconnectReason::ServerFull)
    );
    assert_eq!(net.events(), [ServerEvent::Connected(1)]);
}

/// A player gone without a word is let go once its timeout has passed, and not before.
#[test]
fn a_silent_player_is_let_go_after_its_timeout() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(3);
    net.events();

    net.running[player] = false;
    net.frames(590);
    assert!(net.events().is_empty(), "still within ten seconds");
    net.frames(20);
    assert_eq!(net.events(), [ServerEvent::Disconnected(1, DisconnectReason::TimedOut)]);
}

/// A connection with nothing to say stays open on its keep-alives.
#[test]
fn a_quiet_connection_stays_open() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(60 * 30);

    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));
    assert_eq!(net.events(), [ServerEvent::Connected(1)]);
}

/// Leaving is told the other side: a player that leaves, and one the server lets go.
#[test]
fn leaving_is_told_the_other_side() {
    let mut net = Net::new(4);
    let first = net.join(PROTOCOL, 1);
    let second = net.join(PROTOCOL, 2);
    net.frames(3);
    net.events();

    net.clients[first].disconnect();
    net.server.disconnect(2);
    net.frames(2);

    assert_eq!(
        net.events(),
        [
            ServerEvent::Disconnected(2, DisconnectReason::DisconnectedByServer),
            ServerEvent::Disconnected(1, DisconnectReason::DisconnectedByClient),
        ]
    );
    assert_eq!(
        net.clients[second].status(),
        ClientStatus::Disconnected(DisconnectReason::DisconnectedByServer)
    );
    assert_eq!(net.server.client_count(), 0);
}

/// A player no server answers asks ten times a second, and gives up after its timeout.
#[test]
fn an_unanswered_player_asks_again_and_gives_up() {
    let mut client = Client::new(setup(PROTOCOL), 7, Duration::ZERO);
    let mut asked = 0;
    let mut now = Duration::ZERO;
    while now < Duration::from_secs(11) {
        now += FRAME;
        client.update(now);
        asked += client.take_datagrams().count();
    }

    assert!((95..=105).contains(&asked), "asked {asked} times in ten seconds");
    assert_eq!(client.status(), ClientStatus::Disconnected(DisconnectReason::TimedOut));
}

/// An answer that was lost is given again, to the same player: one player, one event.
#[test]
fn a_lost_answer_is_given_again() {
    let mut net = Net::new(4);
    // The first request arrives as datagram 1; the server's answer is datagram 2.
    net.lose = Box::new(|sent| sent == 2);
    let player = net.join(PROTOCOL, 7);
    net.frames(20);

    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));
    assert_eq!(net.events(), [ServerEvent::Connected(1)]);
    assert_eq!(net.server.client_count(), 1);
}

/// The same machine starting again, from the same address with another nonce, is a new player, and
/// the old one is let go.
#[test]
fn a_machine_starting_again_is_a_new_player() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(3);
    net.events();

    net.clients[player] = Client::new(setup(PROTOCOL), 8, net.now);
    net.frames(3);

    assert_eq!(
        net.events(),
        [
            ServerEvent::Disconnected(1, DisconnectReason::DisconnectedByClient),
            ServerEvent::Connected(2)
        ]
    );
    assert_eq!(net.clients[player].status(), ClientStatus::Connected(2));
}

/// What is not the engine's, or comes from no player and asks nothing, changes nothing.
#[test]
fn a_stray_datagram_is_dropped() {
    let mut server = Server::new(setup(PROTOCOL), 4, Duration::ZERO);
    server.receive(address(0), b"");
    server.receive(address(0), b"hello");
    server.receive(address(0), &framed(PAYLOAD, &[1, 2, 3]));
    server.receive(address(0), &framed(REQUEST, &[1, 2]));
    server.update(FRAME);

    assert_eq!(server.client_count(), 0);
    assert!(server.take_event().is_none());
    assert_eq!(server.take_datagrams().count(), 0);
}

/// A round trip is timed to when its answer is read: a player that sends at the end of a frame and
/// reads at the start of the next, as a game does, measures that frame for an answer that came at
/// once, not nothing.
#[test]
fn a_round_trip_is_timed_to_when_its_answer_is_read() {
    let mut net = Net::new(1);
    let player = net.join(PROTOCOL, 1);
    for _ in 0..3 {
        net.frame();
    }
    assert!(matches!(net.clients[player].status(), ClientStatus::Connected(_)));

    for _ in 0..5 {
        net.now += FRAME;
        net.clients[player].send(DefaultChannel::ReliableOrdered.into(), vec![1]);
        net.clients[player].update(net.now);
        let sent: Vec<Vec<u8>> = net.clients[player].take_datagrams().collect();
        for datagram in sent {
            net.server.receive(address(player), &datagram);
        }
        net.server.update(net.now);
        let answers: Vec<(SocketAddr, Vec<u8>)> = net.server.take_datagrams().collect();
        net.clients[player].advance(net.now + FRAME);
        for (_, datagram) in answers {
            net.clients[player].receive(&datagram);
        }
    }

    let measured = net.clients[player].network_info().rtt;
    assert!(measured >= FRAME.as_secs_f64() * 0.5, "measured {measured} s");
}
