use std::net::{Ipv4Addr, SocketAddr};

use super::*;
use crate::DefaultChannel;
use crate::token::make_token;

/// A frame of a game at 60 frames a second.
const FRAME: Duration = Duration::from_micros(16_667);

const PROTOCOL: u64 = 0xAB15_5000;

fn setup(protocol: u64) -> LinkSetup {
    LinkSetup { protocol, ..LinkSetup::default() }
}

fn address(player: usize) -> SocketAddr {
    SocketAddr::from((Ipv4Addr::LOCALHOST, 40_000 + player as u16))
}

/// Whether a network loses a datagram: by its number, counting every one sent either way, and what
/// it is.
type Lose = dyn FnMut(usize, &[u8]) -> bool;

/// A server and its players on a network of their own, frames passing on one clock, which loses
/// what `lose` says to.
struct Net {
    now: Duration,
    server: Server,
    clients: Vec<Client>,
    /// Whether to lose a datagram.
    lose: Box<Lose>,
    /// Every datagram sent, lost or not: whether to the server, and what it was.
    crossed: Vec<(bool, Vec<u8>)>,
    sent: usize,
    /// Which players are still running: a stopped one neither sends nor reads.
    running: Vec<bool>,
}

impl Net {
    fn new(max_clients: usize) -> Self {
        Self::serving(max_clients, None)
    }

    /// A server that takes only players with a token made with `key`, where it names one.
    fn serving(max_clients: usize, key: Option<Key>) -> Self {
        Self {
            now: Duration::ZERO,
            server: Server::new(setup(PROTOCOL), max_clients, key, &[1; 32], Duration::ZERO),
            clients: Vec::new(),
            lose: Box::new(|_, _| false),
            crossed: Vec::new(),
            sent: 0,
            running: Vec::new(),
        }
    }

    /// A player of `protocol`, its random bytes all `random`, joining a server open to anyone.
    fn join(&mut self, protocol: u64, random: u8) -> usize {
        self.clients.push(Client::new(setup(protocol), &[random; 32], self.now));
        self.running.push(true);
        self.clients.len() - 1
    }

    /// A player joining with `token`.
    fn join_with(&mut self, token: &[u8], random: u8) -> usize {
        let token = ConnectToken::read(token).unwrap();
        self.clients.push(Client::with_token(setup(PROTOCOL), token, &[random; 32], self.now));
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
                self.crossed.push((true, datagram.clone()));
                if !(self.lose)(self.sent, &datagram) {
                    self.server.receive(address(player), &datagram);
                }
            }
        }

        self.server.update(self.now);
        let datagrams: Vec<(SocketAddr, Vec<u8>)> = self.server.take_datagrams().collect();
        for (to, datagram) in datagrams {
            self.sent += 1;
            self.crossed.push((false, datagram.clone()));
            if (self.lose)(self.sent, &datagram) {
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
    net.lose = Box::new(|sent, _| sent % 3 == 0);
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
    let mut client = Client::new(setup(PROTOCOL), &[7; 32], Duration::ZERO);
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

/// A player whose datagrams the system refuses - iOS asking whether the game may reach the local
/// network - asks on past its timeout, and once they go, the server has its whole timeout to
/// answer; refused for good, it gives up as unreachable.
#[test]
fn a_player_the_system_will_not_send_for_waits_for_it() {
    let mut client = Client::new(setup(PROTOCOL), &[7; 32], Duration::ZERO);
    let mut now = Duration::ZERO;
    let mut asked = 0;
    while now < Duration::from_secs(20) {
        now += FRAME;
        client.update(now);
        let sent = client.take_datagrams().count();
        asked += sent;
        if sent > 0 {
            client.sent(false);
        }
    }
    assert_eq!(client.status(), ClientStatus::Connecting, "it waits for the system");
    assert!(asked > 190, "it went on asking: {asked} times");

    let allowed = now;
    while now < allowed + Duration::from_millis(9_900) {
        now += FRAME;
        client.update(now);
        if client.take_datagrams().count() > 0 {
            client.sent(true);
        }
    }
    assert_eq!(client.status(), ClientStatus::Connecting, "the server's ten seconds start now");
    while now < allowed + Duration::from_secs(11) {
        now += FRAME;
        client.update(now);
        client.take_datagrams().count();
    }
    assert_eq!(client.status(), ClientStatus::Disconnected(DisconnectReason::TimedOut));

    // A game iOS stopped while its question was up, for longer than the wait: the first datagram it
    // sends as it runs again is tried, not given up on, and going, the server has its timeout.
    let mut stopped = Client::new(setup(PROTOCOL), &[9; 32], Duration::ZERO);
    stopped.update(FRAME);
    stopped.take_datagrams().count();
    stopped.sent(false);
    let back = Duration::from_secs(120);
    stopped.update(back);
    assert_eq!(stopped.status(), ClientStatus::Connecting, "the time it was stopped is not waited");
    assert_eq!(stopped.take_datagrams().count(), 1, "it asks again as it runs");
    stopped.sent(false);
    stopped.update(back + Duration::from_millis(200));
    assert_eq!(stopped.status(), ClientStatus::Connecting, "refused again, it waits on");
    assert_eq!(stopped.take_datagrams().count(), 1);
    stopped.sent(true);
    stopped.update(back + Duration::from_millis(10_100));
    assert_eq!(stopped.status(), ClientStatus::Connecting);

    let mut refused = Client::new(setup(PROTOCOL), &[8; 32], Duration::ZERO);
    let mut now = Duration::ZERO;
    while now < Client::WAIT_FOR_SYSTEM + Duration::from_secs(1) {
        now += FRAME;
        refused.update(now);
        if refused.take_datagrams().count() > 0 {
            refused.sent(false);
        }
    }
    assert_eq!(refused.status(), ClientStatus::Disconnected(DisconnectReason::Unreachable));
}

/// A player the system stops sending for - the local network taken from the game mid-play - is
/// cut off as unreachable once the server has been silent for its timeout, not timed out.
#[test]
fn a_player_cut_off_by_the_system_is_unreachable() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(3);
    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));

    net.running[player] = false;
    let mut now = net.now;
    let client = &mut net.clients[player];
    while now < net.now + Duration::from_secs(11) {
        now += FRAME;
        client.update(now);
        if client.take_datagrams().count() > 0 {
            client.sent(false);
        }
    }
    assert_eq!(client.status(), ClientStatus::Disconnected(DisconnectReason::Unreachable));
}

/// An answer that was lost is given again, to the same player: one player, one event.
#[test]
fn a_lost_answer_is_given_again() {
    for key in [None, Some(KEY)] {
        let mut net = Net::serving(4, key);
        // The server's first taking of the player is lost.
        let mut lost = false;
        net.lose = Box::new(move |_, datagram| {
            let first = datagram[2] & 0x0F == ACCEPTED && !lost;
            lost |= first;
            first
        });
        let player = match key {
            None => net.join(PROTOCOL, 7),
            Some(key) => net.join_with(&token(&key, 3, b"", 60, 1), 7),
        };
        net.frames(20);

        assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));
        assert_eq!(net.events(), [ServerEvent::Connected(1)]);
        assert_eq!(net.server.client_count(), 1);
    }
}

/// The same machine starting again, from the same address by another attempt, is a new player, and
/// the old one is let go.
#[test]
fn a_machine_starting_again_is_a_new_player() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(3);
    net.events();

    net.clients[player] = Client::new(setup(PROTOCOL), &[8; 32], net.now);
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
    let mut server = Server::new(setup(PROTOCOL), 4, None, &[1; 32], Duration::ZERO);
    server.receive(address(0), b"");
    server.receive(address(0), b"hello");
    let mut payload = head(PAYLOAD, 3);
    payload.extend_from_slice(&[1, 2, 3]);
    server.receive(address(0), &payload);
    let mut short = request(PROTOCOL, 7, None);
    short.truncate(REQUEST_BYTES - 1);
    server.receive(address(0), &short);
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

const KEY: Key = [0x5A; 32];

/// A token for `account`, made with `key`, expiring `expires_in` seconds from now, its secrets drawn
/// from `random`.
fn token(key: &Key, account: u64, data: &[u8], expires_in: i64, random: u8) -> Vec<u8> {
    let expires = unix_seconds().saturating_add_signed(expires_in);
    make_token(key, account, data, expires, &[random; 32]).unwrap()
}

/// The number a sealed datagram was sealed with: its nonce.
fn sequence_of(datagram: &[u8]) -> Option<u64> {
    let length = usize::from(datagram[2] >> 4);
    let at = match datagram[2] & 0x0F {
        RESPONSE => datagram.len() - TAG - length,
        ACCEPTED | PAYLOAD | KEEP_ALIVE | DISCONNECT => HEADER,
        _ => return None,
    };
    let mut number = [0u8; 8];
    number[..length].copy_from_slice(&datagram[at..at + length]);
    Some(u64::from_le_bytes(number))
}

/// What crosses is sealed: a message's words are in no datagram either way, with a server open to
/// anyone and with one that takes tokens.
#[test]
fn what_crosses_is_sealed() {
    for key in [None, Some(KEY)] {
        let mut net = Net::serving(4, key);
        let player = match key {
            None => net.join(PROTOCOL, 7),
            Some(key) => net.join_with(&token(&key, 3, b"", 60, 1), 7),
        };
        net.frames(3);
        assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));

        net.clients[player].send(reliable(), &b"the secret plan"[..]);
        net.server.send(1, reliable(), &b"the secret reply"[..]);
        net.frames(3);
        assert_eq!(
            net.server.receive_message(1, reliable()).as_deref(),
            Some(&b"the secret plan"[..])
        );
        assert_eq!(
            net.clients[player].receive_message(reliable()).as_deref(),
            Some(&b"the secret reply"[..])
        );
        let seen = net
            .crossed
            .iter()
            .any(|(_, datagram)| datagram.windows(10).any(|bytes| bytes == b"the secret"));
        assert!(!seen, "a message crossed as it was written");
    }
}

/// A datagram changed on the way, sent again by someone who caught it, or made by anyone who knows
/// the address, is dropped: a message read once, and the connection carries on.
#[test]
fn a_changed_repeated_or_made_up_datagram_is_dropped() {
    let mut net = Net::new(4);
    let player = net.join(PROTOCOL, 7);
    net.frames(3);
    let unreliable = DefaultChannel::Unreliable.into();

    net.clients[player].send(unreliable, &b"once"[..]);
    net.now += FRAME;
    net.clients[player].update(net.now);
    let sent: Vec<Vec<u8>> = net.clients[player].take_datagrams().collect();
    let payload = sent.iter().find(|datagram| datagram[2] & 0x0F == PAYLOAD).unwrap();
    let mut changed = payload.clone();
    let last = changed.len() - 1;
    changed[last] ^= 1;

    net.server.receive(address(player), &changed);
    assert_eq!(net.server.receive_message(1, unreliable), None);
    net.server.receive(address(player), payload);
    net.server.receive(address(player), payload);
    assert_eq!(net.server.receive_message(1, unreliable).as_deref(), Some(&b"once"[..]));
    assert_eq!(net.server.receive_message(1, unreliable), None, "read twice");

    net.server.receive(address(player), &head(DISCONNECT, 0));
    net.clients[player].receive(&head(DISCONNECT, 0));
    net.frames(3);
    assert_eq!(net.server.client_count(), 1);
    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));
}

/// A player's request and the cookie given back for it, on a server and a player of their own: the
/// server's answers to the request, and the player's giving the cookie back.
fn asked_and_answered(server: &mut Server, client: &mut Client) -> (Vec<u8>, Vec<u8>) {
    client.update(FRAME);
    let asked: Vec<Vec<u8>> = client.take_datagrams().collect();
    server.receive(address(0), &asked[0]);
    let answers: Vec<(SocketAddr, Vec<u8>)> = server.take_datagrams().collect();
    assert_eq!(answers.len(), 1);
    client.receive(&answers[0].1);
    client.update(FRAME * 2);
    let given_back: Vec<Vec<u8>> = client.take_datagrams().collect();
    assert_eq!(given_back[0][2] & 0x0F, RESPONSE);
    (answers[0].1.clone(), given_back[0].clone())
}

/// A cookie is the address's that asked, and good for a few seconds: given back from another
/// address - a request made in another's name - or too late, it takes no seat. No answer is larger
/// than the request it answers.
#[test]
fn a_cookie_takes_a_seat_from_its_address_while_it_is_new() {
    for key in [None, Some(KEY)] {
        let mut server = Server::new(setup(PROTOCOL), 4, key, &[1; 32], Duration::ZERO);
        let bytes = token(&KEY, 1, &[9; 256], 60, 1);
        let player = || match key {
            None => Client::new(setup(PROTOCOL), &[7; 32], Duration::ZERO),
            Some(_) => {
                let token = ConnectToken::read(&bytes).unwrap();
                Client::with_token(setup(PROTOCOL), token, &[7; 32], Duration::ZERO)
            }
        };
        let (answer, given_back) = asked_and_answered(&mut server, &mut player());
        assert!(answer.len() < REQUEST_BYTES, "an answer of {} bytes", answer.len());

        server.receive(address(1), &given_back);
        assert_eq!(server.client_count(), 0, "from another address");
        server.advance(COOKIE_LIFETIME + Duration::from_millis(1));
        server.receive(address(0), &given_back);
        assert_eq!(server.client_count(), 0, "too late");

        let mut server = Server::new(setup(PROTOCOL), 4, key, &[1; 32], Duration::ZERO);
        let (_, given_back) = asked_and_answered(&mut server, &mut player());
        server.receive(address(0), &given_back);
        assert_eq!(server.client_count(), 1);
    }
}

/// A player with a token made with the server's key joins as the account it names, carrying the
/// backend's data to the server.
#[test]
fn a_player_with_a_token_joins_as_its_account() {
    let mut net = Net::serving(4, Some(KEY));
    let player = net.join_with(&token(&KEY, 42, b"blue team", 60, 1), 7);
    net.frames(3);

    assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));
    assert!(net.server.takes_tokens());
    assert_eq!(net.server.account(1), Some(42));
    assert_eq!(net.server.token_data(1), Some(&b"blue team"[..]));
    assert_eq!(net.server.account(2), None);
}

/// A server that takes tokens refuses a player with none, with one made with another key, or one
/// that expired; and a server open to anyone refuses a player that gives one.
#[test]
fn a_token_that_is_no_good_is_refused() {
    let refused = |key: Option<Key>, token: Option<Vec<u8>>| {
        let mut net = Net::serving(4, key);
        let player = match token {
            Some(token) => net.join_with(&token, 7),
            None => net.join(PROTOCOL, 7),
        };
        net.frames(3);
        assert_eq!(net.server.client_count(), 0);
        net.clients[player].status()
    };
    let refusal = ClientStatus::Disconnected(DisconnectReason::TokenRefused);

    assert_eq!(refused(Some(KEY), None), refusal, "no token");
    assert_eq!(refused(Some(KEY), Some(token(&[1; 32], 1, b"", 60, 1))), refusal, "another key");
    assert_eq!(refused(Some(KEY), Some(token(&KEY, 1, b"", -1, 1))), refusal, "expired");
    assert_eq!(refused(None, Some(token(&KEY, 1, b"", 60, 1))), refusal, "an open server");
}

/// A token takes one seat: a second player with it is refused; and once its player left it is
/// spent until it expires - joined with again, from that machine or another, or by the handshake
/// caught on the way and sent again, it takes no seat.
#[test]
fn a_token_takes_one_seat_and_stays_spent() {
    let mut net = Net::serving(4, Some(KEY));
    let token = token(&KEY, 42, b"", 60, 1);
    let first = net.join_with(&token, 7);
    let second = net.join_with(&token, 8);
    net.frames(3);
    let refusal = ClientStatus::Disconnected(DisconnectReason::TokenRefused);
    assert_eq!(net.clients[first].status(), ClientStatus::Connected(1));
    assert_eq!(net.clients[second].status(), refusal);

    net.clients[first].disconnect();
    net.frames(2);
    assert_eq!(net.server.client_count(), 0);

    let caught: Vec<Vec<u8>> = net
        .crossed
        .iter()
        .filter(|(to_server, datagram)| {
            *to_server && matches!(datagram[2] & 0x0F, REQUEST | RESPONSE)
        })
        .map(|(_, datagram)| datagram.clone())
        .collect();
    for datagram in &caught {
        net.server.receive(address(first), datagram);
    }
    assert_eq!(net.server.client_count(), 0, "the handshake sent again");

    let again = ConnectToken::read(&token).unwrap();
    net.clients[first] = Client::with_token(setup(PROTOCOL), again, &[9; 32], net.now);
    let third = net.join_with(&token, 10);
    net.frames(3);
    assert_eq!(net.clients[first].status(), refusal);
    assert_eq!(net.clients[third].status(), refusal);
    assert_eq!(net.server.client_count(), 0);
}

/// No two datagrams one side seals share a number - its key's nonce - through a handshake whose
/// answers were lost and asked for again, messages, keep-alives and goodbyes: with a server open to
/// anyone, and with a token, whose keys the handshake uses from its start.
#[test]
fn no_two_datagrams_a_side_seals_share_a_nonce() {
    for key in [None, Some(KEY)] {
        let mut net = Net::serving(4, key);
        let losing = std::rc::Rc::new(std::cell::Cell::new(true));
        let lose = losing.clone();
        net.lose = Box::new(move |_, datagram| lose.get() && datagram[2] & 0x0F == ACCEPTED);
        let player = match key {
            None => net.join(PROTOCOL, 7),
            Some(key) => net.join_with(&token(&key, 3, b"", 60, 1), 7),
        };
        // Longer than a player gives a cookie back for: it asks again too.
        net.frames(150);
        losing.set(false);
        net.frames(10);
        assert_eq!(net.clients[player].status(), ClientStatus::Connected(1));

        for _ in 0..10 {
            net.clients[player].send(reliable(), &b"up"[..]);
            net.server.send(1, reliable(), &b"down"[..]);
            net.frame();
        }
        net.frames(120);
        net.server.disconnect(1);
        net.frames(2);

        let accepted =
            net.crossed.iter().filter(|(_, datagram)| datagram[2] & 0x0F == ACCEPTED).count();
        assert!(accepted > 10, "taken {accepted} times");
        for to_server in [true, false] {
            let numbers: Vec<u64> = net
                .crossed
                .iter()
                .filter(|(way, _)| *way == to_server)
                .filter_map(|(_, datagram)| sequence_of(datagram))
                .collect();
            let unique: std::collections::HashSet<&u64> = numbers.iter().collect();
            assert_eq!(unique.len(), numbers.len(), "a number sealed twice");
            assert!(numbers.len() > 20);
        }
    }
}
