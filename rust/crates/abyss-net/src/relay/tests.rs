use std::net::Ipv4Addr;

use super::*;

const HOST: SocketAddr =
    SocketAddr::V4(std::net::SocketAddrV4::new(Ipv4Addr::new(10, 0, 0, 1), 5000));

fn at(machine: u8, port: u16) -> SocketAddr {
    (Ipv4Addr::new(10, 0, 1, machine), port).into()
}

fn seconds(seconds: f64) -> Duration {
    Duration::from_secs_f64(seconds)
}

/// A relay, and what it sent, to whom.
struct Wire {
    relay: Relay,
    sent: Vec<(SocketAddr, Vec<u8>)>,
}

impl Wire {
    fn new(limits: Limits) -> Self {
        Self { relay: Relay::new(limits, &[3; 32], Duration::ZERO), sent: Vec::new() }
    }

    fn with_service(limits: Limits) -> Self {
        Self {
            relay: Relay::new(limits, &[3; 32], Duration::ZERO).with_service(),
            sent: Vec::new(),
        }
    }

    /// What the relay reports, taken.
    fn reports(&mut self) -> Vec<Report> {
        self.relay.take_reports().collect()
    }

    /// A host at `address` asking for a game at `now`, with what the relay answered kept.
    fn ask(&mut self, address: SocketAddr, hosting: &mut Hosting, now: Duration) {
        let ask = hosting.update(now).unwrap().to_vec();
        for (_, answer) in self.put(address, &ask) {
            hosting.receive(&answer, |_, _| panic!("no player yet"));
        }
    }

    /// Hands the relay `datagram` from `from`, and gives back what it sent.
    fn put(&mut self, from: SocketAddr, datagram: &[u8]) -> Vec<(SocketAddr, Vec<u8>)> {
        let sent = &mut self.sent;
        self.relay.receive(from, datagram, |to, datagram| sent.push((to, datagram.to_vec())));
        std::mem::take(&mut self.sent)
    }

    fn update(&mut self, now: Duration) -> Vec<(SocketAddr, Vec<u8>)> {
        let sent = &mut self.sent;
        self.relay.update(now, |to, datagram| sent.push((to, datagram.to_vec())));
        std::mem::take(&mut self.sent)
    }

    /// A host at `address` given a game; its code.
    fn open(&mut self, address: SocketAddr, hosting: &mut Hosting) -> Code {
        let ask = hosting.update(Duration::ZERO).unwrap().to_vec();
        for (to, answer) in self.put(address, &ask) {
            assert_eq!(to, address);
            hosting.receive(&answer, |_, _| panic!("no player yet"));
        }
        let HostingStatus::Open(code) = hosting.status() else {
            panic!("no game: {:?}", hosting.status());
        };
        code
    }

    /// A player at `address` asking to join, with what the relay answered kept.
    fn join(&mut self, address: SocketAddr, joining: &mut Joining, now: Duration) {
        let ask = joining.update(now).unwrap().to_vec();
        for (to, answer) in self.put(address, &ask) {
            assert_eq!(to, address);
            assert!(joining.receive(&answer).is_none());
        }
    }
}

/// A host opens a game, a player joins it by its code, and datagrams pass both ways: the player's
/// reach the host at the player's stand-in address, and the host's to that address reach the player.
#[test]
fn a_player_joins_a_game_by_its_code_and_datagrams_pass_both_ways() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let code = wire.open(HOST, &mut hosting);

    let player = at(2, 6000);
    let mut joining = Joining::new(code);
    wire.join(player, &mut joining, Duration::ZERO);
    assert_eq!(joining.status(), JoiningStatus::Joined);
    assert_eq!((wire.relay.games(), wire.relay.players()), (1, 1));

    let to_host = joining.frame(b"hello").unwrap().to_vec();
    let passed = wire.put(player, &to_host);
    assert_eq!(passed.len(), 1);
    assert_eq!(passed[0].0, HOST);
    let mut delivered = Vec::new();
    hosting.receive(&passed[0].1, |from, datagram| delivered.push((from, datagram.to_vec())));
    assert_eq!(delivered, [(stand_in(1), b"hello".to_vec())]);
    assert_eq!(place_of(&stand_in(1)), Some(1));
    assert!(!crate::ws::is_marked(&stand_in(1)), "never taken for a WebSocket's player");

    let to_player = hosting.frame(stand_in(1), b"back").unwrap().to_vec();
    assert!(
        hosting.frame(HOST, b"direct").is_none(),
        "a player at its own address is no relayed one"
    );
    let passed = wire.put(HOST, &to_player);
    assert_eq!(passed.len(), 1);
    assert_eq!(passed[0].0, player);
    assert_eq!(joining.receive(&passed[0].1), Some(&b"back"[..]));
}

/// What asks the relay for something is padded, and answered with less: one forged to make the relay
/// answer someone else gets them less than was sent. An ask not padded is dropped unanswered.
#[test]
fn asks_are_answered_shorter_than_they_are() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let open = hosting.update(Duration::ZERO).unwrap().to_vec();
    assert_eq!(open.len(), ASK_BYTES);
    assert!(wire.put(HOST, &open[..40]).is_empty());
    let answers = wire.put(HOST, &open);
    assert!(answers.iter().all(|(_, answer)| answer.len() < open.len() / 4), "{answers:?}");
    for (_, answer) in &answers {
        hosting.receive(answer, |_, _| {});
    }
    let HostingStatus::Open(code) = hosting.status() else { panic!() };

    let mut joining = Joining::new(code);
    let join = joining.update(Duration::ZERO).unwrap().to_vec();
    assert_eq!(join.len(), ASK_BYTES);
    let mut wrong = Joining::new(Code::parse("ZZZZZZ").unwrap());
    let miss = wrong.update(Duration::ZERO).unwrap().to_vec();
    for ask in [join, miss] {
        let answers = wire.put(at(2, 1), &ask);
        assert!(answers.iter().all(|(_, answer)| answer.len() <= 2), "{answers:?}");
    }

    // An address it does not know is answered with one byte.
    assert_eq!(wire.put(at(9, 1), &[ALIVE]), [(at(9, 1), vec![CLOSED])]);
    assert_eq!(wire.put(at(9, 1), &[DATA, 1, 2, 3]), [(at(9, 1), vec![CLOSED])]);
}

/// A code that names no game is refused, and a machine whose asks keep missing is refused for the
/// rest of the minute, even for a code that names one, while other machines still join; a minute
/// on, it may ask again.
#[test]
fn guessing_codes_is_stopped() {
    // The host is never quiet long enough to lose its game here.
    let limits = Limits { misses_per_minute: 3, quiet: seconds(1000.0), ..Limits::default() };
    let mut wire = Wire::new(limits);
    let code = wire.open(HOST, &mut Hosting::new(Duration::ZERO, Project::NONE));

    let guesser = 5;
    for port in 1..=3 {
        let mut wrong = Joining::new(Code::parse("ZZZZZZ").unwrap());
        wire.join(at(guesser, port), &mut wrong, Duration::ZERO);
        assert_eq!(wrong.status(), JoiningStatus::Refused(Refusal::NoSuchGame));
        assert_eq!(wrong.ended(), Some(DisconnectReason::NoSuchGame));
    }
    let mut right = Joining::new(code);
    wire.join(at(guesser, 10), &mut right, Duration::ZERO);
    assert_eq!(right.status(), JoiningStatus::Refused(Refusal::Busy));
    assert_eq!(right.ended(), Some(DisconnectReason::RelayBusy));

    let mut other = Joining::new(code);
    wire.join(at(6, 10), &mut other, Duration::ZERO);
    assert_eq!(other.status(), JoiningStatus::Joined);

    wire.update(seconds(61.0));
    let mut later = Joining::new(code);
    wire.join(at(guesser, 11), &mut later, seconds(61.0));
    assert_eq!(later.status(), JoiningStatus::Joined);
}

/// A game with every place taken refuses another player, as the server's own full refusal.
#[test]
fn a_full_game_refuses_another_player() {
    let mut wire = Wire::new(Limits { players_per_game: 2, ..Limits::default() });
    let code = wire.open(HOST, &mut Hosting::new(Duration::ZERO, Project::NONE));
    for port in 1..=2 {
        let mut joining = Joining::new(code);
        wire.join(at(2, port), &mut joining, Duration::ZERO);
        assert_eq!(joining.status(), JoiningStatus::Joined);
    }
    let mut third = Joining::new(code);
    wire.join(at(2, 3), &mut third, Duration::ZERO);
    assert_eq!(third.status(), JoiningStatus::Refused(Refusal::Full));
    assert_eq!(third.ended(), Some(DisconnectReason::ServerFull));
}

/// A host that says it is still there keeps its game; one that goes quiet loses it, and its players
/// are told the game closed; its code then names no game.
#[test]
fn a_quiet_host_closes_its_game_and_its_players_are_told() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let code = wire.open(HOST, &mut hosting);
    let player = at(2, 1);
    let mut joining = Joining::new(code);
    wire.join(player, &mut joining, Duration::ZERO);

    // The player keeps talking throughout, so only the host's quiet ends the game.
    let mut now = Duration::ZERO;
    for _ in 0..20 {
        now += seconds(1.0);
        if let Some(alive) = hosting.update(now) {
            assert_eq!(alive, [ALIVE]);
            assert!(wire.put(HOST, &[ALIVE]).is_empty());
        }
        let data = joining.frame(b"x").unwrap().to_vec();
        wire.put(player, &data);
        assert!(wire.update(now).is_empty());
    }
    assert_eq!(wire.relay.games(), 1);

    now += seconds(11.0);
    let told = wire.update(now);
    assert_eq!(told, [(player, vec![CLOSED])]);
    joining.receive(&told[0].1);
    assert_eq!(joining.status(), JoiningStatus::Closed);
    assert_eq!(joining.ended(), Some(DisconnectReason::DisconnectedByServer));
    assert_eq!((wire.relay.games(), wire.relay.players()), (0, 0));

    let mut late = Joining::new(code);
    wire.join(at(3, 1), &mut late, now);
    assert_eq!(late.status(), JoiningStatus::Refused(Refusal::NoSuchGame));
}

/// A host's goodbye ends its game at once, its players told; a player's frees its place, which the
/// next player is not given: it takes a new one.
#[test]
fn goodbyes_end_a_game_or_free_a_place_never_given_again() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let code = wire.open(HOST, &mut hosting);

    let mut first = Joining::new(code);
    wire.join(at(2, 1), &mut first, Duration::ZERO);
    assert!(wire.put(at(2, 1), first.bye().unwrap()).is_empty());
    assert_eq!(wire.relay.players(), 0);

    let second_at = at(2, 2);
    let mut second = Joining::new(code);
    wire.join(second_at, &mut second, Duration::ZERO);
    let data = second.frame(b"hi").unwrap().to_vec();
    let passed = wire.put(second_at, &data);
    let mut from = None;
    hosting.receive(&passed[0].1, |address, _| from = Some(address));
    assert_eq!(from, Some(stand_in(2)));

    assert_eq!(wire.put(HOST, hosting.bye().unwrap()), [(second_at, vec![CLOSED])]);
    assert_eq!((wire.relay.games(), wire.relay.players()), (0, 0));
}

/// A relay that no longer has a game - started again - tells its host as it next says it is there.
#[test]
fn a_host_is_told_its_relay_lost_the_game() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    wire.open(HOST, &mut hosting);
    let mut restarted = Wire::new(Limits::default());
    let alive = hosting.update(seconds(2.0)).unwrap().to_vec();
    for (_, answer) in restarted.put(HOST, &alive) {
        hosting.receive(&answer, |_, _| {});
    }
    assert_eq!(hosting.status(), HostingStatus::Lost);
    assert!(hosting.update(seconds(4.0)).is_none());
    assert!(hosting.bye().is_none());
}

/// A host asks a relay that does not answer again and again, then gives up.
#[test]
fn a_host_gives_up_on_a_relay_that_does_not_answer() {
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let mut asks = 0;
    for step in 0..=220 {
        if hosting.update(seconds(f64::from(step) / 20.0)).is_some() {
            asks += 1;
        }
    }
    assert_eq!(hosting.status(), HostingStatus::NoAnswer);
    assert!((38..=42).contains(&asks), "{asks} asks in ten seconds");
}

/// A way to the relay cut off - a WebSocket that closed - is a game asked for not answered, and a
/// game had lost; neither asks or says goodbye again.
#[test]
fn a_host_cut_off_from_its_relay_is_told() {
    let mut asking = Hosting::new(Duration::ZERO, Project::NONE);
    asking.cut_off();
    assert_eq!(asking.status(), HostingStatus::NoAnswer);

    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    wire.open(HOST, &mut hosting);
    hosting.cut_off();
    assert_eq!(hosting.status(), HostingStatus::Lost);
    for cut in [&mut asking, &mut hosting] {
        cut.cut_off();
        assert!(cut.update(seconds(5.0)).is_none());
        assert!(cut.bye().is_none());
    }
    assert_eq!((asking.status(), hosting.status()), (HostingStatus::NoAnswer, HostingStatus::Lost));
}

/// A side speaking another version of the protocol is refused as such.
#[test]
fn another_version_is_refused() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    let mut open = hosting.update(Duration::ZERO).unwrap().to_vec();
    open[5] = VERSION + 1;
    for (_, answer) in wire.put(HOST, &open) {
        hosting.receive(&answer, |_, _| {});
    }
    assert_eq!(hosting.status(), HostingStatus::Refused(Refusal::OtherVersion));
    assert_eq!(wire.relay.games(), 0);
}

/// What a player sends is held to its rate: a burst passes, then only what the rate fills.
#[test]
fn a_player_is_held_to_its_rate() {
    let limits = Limits { bytes_per_second: 1000, burst: 1000, ..Limits::default() };
    let mut wire = Wire::new(limits);
    let code = wire.open(HOST, &mut Hosting::new(Duration::ZERO, Project::NONE));
    let player = at(2, 1);
    let mut joining = Joining::new(code);
    wire.join(player, &mut joining, Duration::ZERO);

    let datagram = joining.frame(&[0; 100]).unwrap().to_vec();
    let mut passed = 0;
    for _ in 0..20 {
        passed += wire.put(player, &datagram).len();
    }
    assert_eq!(passed, 10);
    wire.update(seconds(0.5));
    let mut more = 0;
    for _ in 0..20 {
        more += wire.put(player, &datagram).len();
    }
    assert_eq!(more, 5);
}

/// A code is read as people write it - any case, with spaces or dashes - and only six of its
/// symbols, which leave out those read for each other, make one.
#[test]
fn codes_are_read_as_people_write_them() {
    let code = Code::parse("k7q-2mx").unwrap();
    assert_eq!(code.to_string(), "K7Q2MX");
    assert_eq!(Code::parse(" K7Q 2MX "), Some(code));
    for wrong in ["K7Q2M", "K7Q2MXA", "K7Q2M0", "K7Q2MI", "K7Q2MO", "K7Q2M1", "", "K7Q2M\u{e9}"] {
        assert_eq!(Code::parse(wrong), None, "{wrong}");
    }
    // Every code drawn is one that reads back.
    for bits in [0, u64::MAX, 0x1234_5678_9ABC_DEF0] {
        let drawn = Code::of_bits(bits);
        assert_eq!(Code::parse(drawn.as_str()), Some(drawn));
    }
}

/// A host is given a key with its code, its own: another game's differs, and an ask whose answer was
/// lost is answered with the same code and key.
#[test]
fn a_host_is_given_a_key_with_its_code() {
    let mut wire = Wire::new(Limits::default());
    let mut hosting = Hosting::new(Duration::ZERO, Project::NONE);
    assert_eq!(hosting.key(), None);
    let code = wire.open(HOST, &mut hosting);
    let key = hosting.key().expect("a key with the code");

    let mut other = Hosting::new(Duration::ZERO, Project::NONE);
    wire.open(at(2, 1), &mut other);
    assert_ne!(other.key(), Some(key));

    let mut again = Hosting::new(Duration::ZERO, Project::NONE);
    assert_eq!(wire.open(HOST, &mut again), code);
    assert_eq!(again.key(), Some(key));
    assert_eq!(format!("{key:?}"), "HostKey(..)");
    assert_eq!(key.to_string().len(), 32);
}

/// A relay with a service leaves a project's first game unanswered while it asks the service, once
/// however often the host asks, and carries it once the service allows the project; it reports the
/// game opening, with its host's key, and closing.
#[test]
fn a_relay_with_a_service_carries_a_project_once_it_is_allowed() {
    let mut wire = Wire::with_service(Limits::default());
    let project = Project([7; ID_BYTES]);
    let mut hosting = Hosting::new(Duration::ZERO, project);
    wire.ask(HOST, &mut hosting, Duration::ZERO);
    wire.ask(HOST, &mut hosting, seconds(0.5));
    assert_eq!(hosting.status(), HostingStatus::Opening);
    assert_eq!(wire.reports(), [Report::Ask(project)]);
    assert_eq!(wire.relay.unanswered().collect::<Vec<_>>(), [project]);

    wire.relay.answer(project, Answer::Allowed);
    assert_eq!(wire.relay.unanswered().count(), 0);
    wire.ask(HOST, &mut hosting, seconds(1.0));
    let HostingStatus::Open(code) = hosting.status() else {
        panic!("no game: {:?}", hosting.status());
    };
    let opened = Report::Opened { code, project, key: hosting.key().unwrap() };
    assert_eq!(wire.reports(), [opened]);
    assert_eq!(wire.relay.open_games().collect::<Vec<_>>(), [opened]);

    // Its next game is carried at once.
    let mut next = Hosting::new(seconds(1.0), project);
    wire.ask(at(2, 1), &mut next, seconds(1.0));
    assert!(matches!(next.status(), HostingStatus::Open(_)));

    wire.put(HOST, hosting.bye().unwrap());
    assert_eq!(wire.reports()[1], Report::Closed(code));
}

/// A relay with a service refuses a game of no project at once, and one of a project the service
/// does not know, or that used its allowance, as the service said.
#[test]
fn a_relay_with_a_service_refuses_what_it_does_not_allow() {
    let mut wire = Wire::with_service(Limits::default());
    let mut nameless = Hosting::new(Duration::ZERO, Project::NONE);
    wire.ask(HOST, &mut nameless, Duration::ZERO);
    assert_eq!(nameless.status(), HostingStatus::Refused(Refusal::UnknownProject));
    assert!(wire.reports().is_empty());

    for (number, answer, refusal) in [
        (1, Answer::Unknown, Refusal::UnknownProject),
        (2, Answer::OverAllowance, Refusal::OverAllowance),
    ] {
        let project = Project([number; ID_BYTES]);
        let mut hosting = Hosting::new(Duration::ZERO, project);
        wire.ask(at(number, 1), &mut hosting, Duration::ZERO);
        wire.relay.answer(project, answer);
        wire.ask(at(number, 1), &mut hosting, seconds(1.0));
        assert_eq!(hosting.status(), HostingStatus::Refused(refusal));
    }
    assert_eq!(wire.relay.games(), 0);
}

/// An answer a minute old is asked for again by the project's next game, which goes by the old one
/// meanwhile; the new answer stands from then on.
#[test]
fn an_old_answer_is_asked_again_and_gone_by_meanwhile() {
    let limits = Limits { quiet: seconds(1000.0), ..Limits::default() };
    let mut wire = Wire::with_service(limits);
    let project = Project([5; ID_BYTES]);
    wire.relay.answer(project, Answer::Allowed);

    let mut first = Hosting::new(Duration::ZERO, project);
    wire.ask(at(1, 1), &mut first, Duration::ZERO);
    assert!(matches!(first.status(), HostingStatus::Open(_)));
    assert!(!wire.reports().contains(&Report::Ask(project)));

    wire.update(seconds(61.0));
    let mut later = Hosting::new(seconds(61.0), project);
    wire.ask(at(2, 1), &mut later, seconds(61.0));
    assert!(matches!(later.status(), HostingStatus::Open(_)));
    assert!(wire.reports().contains(&Report::Ask(project)));

    wire.relay.answer(project, Answer::OverAllowance);
    let mut over = Hosting::new(seconds(62.0), project);
    wire.ask(at(3, 1), &mut over, seconds(62.0));
    assert_eq!(over.status(), HostingStatus::Refused(Refusal::OverAllowance));
}

/// Projects made up, each an ask of the service, are stopped as guessed codes are: a machine asking
/// about too many in a minute is refused.
#[test]
fn projects_made_up_are_stopped_as_guessed_codes_are() {
    let limits = Limits { misses_per_minute: 3, ..Limits::default() };
    let mut wire = Wire::with_service(limits);
    for number in 1..=4 {
        let mut hosting = Hosting::new(Duration::ZERO, Project([number; ID_BYTES]));
        wire.ask(HOST, &mut hosting, Duration::ZERO);
        let refused = number == 4;
        assert_eq!(hosting.status() == HostingStatus::Refused(Refusal::Busy), refused, "{number}");
    }
    assert_eq!(wire.reports().len(), 3);
}

/// The bytes passed either way are counted for each project, a game still open and one that ended,
/// each byte once.
#[test]
fn usage_is_counted_for_each_project() {
    let mut wire = Wire::with_service(Limits::default());
    let (red, blue) = (Project([1; ID_BYTES]), Project([2; ID_BYTES]));
    wire.relay.answer(red, Answer::Allowed);
    wire.relay.answer(blue, Answer::Allowed);
    let mut games = Vec::new();
    for (machine, project) in [(1, red), (2, blue)] {
        let mut hosting = Hosting::new(Duration::ZERO, project);
        let code = wire.open(at(machine, 1), &mut hosting);
        let mut joining = Joining::new(code);
        wire.join(at(machine, 2), &mut joining, Duration::ZERO);
        games.push((machine, hosting, joining));
    }
    for (machine, hosting, joining) in &mut games {
        let up = joining.frame(&[0; 100]).unwrap().to_vec();
        wire.put(at(*machine, 2), &up);
        let down = hosting.frame(stand_in(1), &[0; 30]).unwrap().to_vec();
        wire.put(at(*machine, 1), &down);
    }
    let mut usage = wire.relay.take_usage();
    usage.sort_by_key(|(project, _)| project.0);
    assert_eq!(usage, [(red, 130), (blue, 130)]);
    assert!(wire.relay.take_usage().is_empty());

    let (machine, hosting, joining) = &mut games[0];
    let up = joining.frame(&[0; 50]).unwrap().to_vec();
    wire.put(at(*machine, 2), &up);
    wire.put(at(*machine, 1), hosting.bye().unwrap());
    assert_eq!(wire.relay.take_usage(), [(red, 50)]);
}

/// A relay with no service carries every game, of a project or none, and keeps nothing to tell.
#[test]
fn a_relay_without_a_service_carries_any_game_and_keeps_nothing_to_tell() {
    let mut wire = Wire::new(Limits::default());
    for (machine, project) in [(1, Project::NONE), (2, Project([9; ID_BYTES]))] {
        let mut hosting = Hosting::new(Duration::ZERO, project);
        let code = wire.open(at(machine, 1), &mut hosting);
        let mut joining = Joining::new(code);
        wire.join(at(machine, 2), &mut joining, Duration::ZERO);
        let up = joining.frame(b"hello").unwrap().to_vec();
        wire.put(at(machine, 2), &up);
        wire.put(at(machine, 1), hosting.bye().unwrap());
    }
    assert!(wire.reports().is_empty());
    assert!(wire.relay.take_usage().is_empty());
}

/// A project is written as its UUID is, and read with or without its dashes, in either case.
#[test]
fn projects_are_written_as_their_uuids_are() {
    let text = "0193a5c2-7d1e-7f00-8a3b-1c2d3e4f5a6b";
    let project = Project::parse(text).unwrap();
    assert_eq!(project.0[0], 0x01);
    assert_eq!(project.0[15], 0x6b);
    assert_eq!(project.to_string(), text);
    assert_eq!(Project::parse(&text.to_uppercase()), Some(project));
    assert_eq!(Project::parse(&text.replace('-', "")), Some(project));
    let signed = text.replacen("01", "+1", 1);
    for wrong in ["", "0193a5c2", &text[1..], &format!("{text}0"), &text.replace('a', "g"), &signed]
    {
        assert_eq!(Project::parse(wrong), None, "{wrong}");
    }
    assert!(Project::NONE.is_none() && !project.is_none());
}
