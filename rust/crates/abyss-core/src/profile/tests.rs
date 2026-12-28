//! The profile's records, read back as the host reads them.

use std::sync::{Mutex, MutexGuard, PoisonError};
use std::time::Duration;

use bevy_app::{First, Last, Update};

use super::*;

/// The tests that record, one at a time, the GPU's among them: Bevy's systems are timed for the
/// whole process, and a profile that records takes every thread's.
static SERIAL: Mutex<()> = Mutex::new(());

pub(super) fn serial() -> MutexGuard<'static, ()> {
    SERIAL.lock().unwrap_or_else(PoisonError::into_inner)
}

/// An app of Bevy's main schedules with the profile's marks, and a frame count Last moves on.
fn profiled() -> App {
    let mut app = App::new();
    app.add_plugins(bevy_diagnostic::FrameCountPlugin);
    install(&mut app);
    app
}

/// What the records read so far told, names kept from one read to the next as the host keeps
/// them.
#[derive(Default, Debug)]
struct Told {
    sessions: Vec<u32>,
    names: Vec<String>,
    name_records: usize,
    frames: Vec<Frame>,
    renders: Vec<Render>,
    host: Vec<(u8, Vec<u8>)>,
}

#[derive(Debug)]
struct Frame {
    frame: u64,
    started_ns: u64,
    total_ns: u64,
    host_ns: u64,
    fixed_host_ns: u64,
    fixed_steps: u32,
    stages: Vec<(String, u64)>,
    systems: Vec<System>,
}

#[derive(Debug)]
struct Render {
    frame: u64,
    total_ns: u64,
    parts: Vec<(String, u64)>,
    systems: Vec<System>,
}

/// A system's line in a record: `under` is the schedule it ran under, or the part of the drawing.
#[derive(Debug)]
struct System {
    name: String,
    under: String,
    ns: u64,
    own_ns: u64,
    calls: u32,
}

impl Frame {
    fn system(&self, name: &str) -> &System {
        self.systems
            .iter()
            .find(|system| system.name.ends_with(name))
            .unwrap_or_else(|| panic!("{name} is timed: {:?}", self.systems))
    }
}

/// Reads a record's numbers in order.
struct Reader<'a>(&'a [u8]);

impl<'a> Reader<'a> {
    fn bytes(&mut self, count: usize) -> &'a [u8] {
        let (read, rest) = self.0.split_at(count);
        self.0 = rest;
        read
    }

    fn u8(&mut self) -> u8 {
        self.bytes(1)[0]
    }

    fn u16(&mut self) -> u16 {
        u16::from_le_bytes(self.bytes(2).try_into().unwrap())
    }

    fn u32(&mut self) -> u32 {
        u32::from_le_bytes(self.bytes(4).try_into().unwrap())
    }

    fn u64(&mut self) -> u64 {
        u64::from_le_bytes(self.bytes(8).try_into().unwrap())
    }
}

impl Told {
    /// Reads every record waiting in `world`'s profile; how many there were.
    fn take(&mut self, world: &World) -> usize {
        self.take_with(|into| super::take(world, into))
    }

    /// Reads every record `take` gives, a little at a time: whole records, and one too long for
    /// the space given taken once there is room for it.
    fn take_with(&mut self, mut take: impl FnMut(&mut [u8]) -> Taken) -> usize {
        let mut buffer = vec![0; 64];
        let mut read = 0;
        loop {
            let taken = take(&mut buffer);
            let mut records = Reader(&buffer[..taken.written]);
            while !records.0.is_empty() {
                let kind = records.u8();
                let length = records.u32() as usize;
                self.read(kind, records.bytes(length));
                read += 1;
            }
            if taken.next == 0 {
                return read;
            }
            if taken.next > buffer.len() {
                buffer.resize(taken.next, 0);
            }
        }
    }

    fn name(&self, number: u32) -> String {
        self.names
            .get(number as usize)
            .cloned()
            .unwrap_or_else(|| panic!("name {number} used before it was told"))
    }

    fn read(&mut self, kind: u8, body: &[u8]) {
        let mut body = Reader(body);
        match kind {
            kind::STARTED => {
                self.sessions.push(body.u32());
                self.names.clear();
            }
            kind::NAMES => {
                assert_eq!(body.u32() as usize, self.names.len(), "names told in order");
                for _ in 0..body.u32() {
                    let length = body.u16() as usize;
                    self.names.push(String::from_utf8(body.bytes(length).to_vec()).unwrap());
                }
                self.name_records += 1;
            }
            kind::FRAME => {
                let frame = body.u64();
                let started_ns = body.u64();
                let total_ns = body.u64();
                let host_ns = body.u64();
                let fixed_host_ns = body.u64();
                let fixed_steps = body.u32();
                let stages: Vec<(String, u64)> =
                    (0..body.u16()).map(|_| (self.name(body.u32()), body.u64())).collect();
                let systems = (0..body.u32())
                    .map(|_| System {
                        name: self.name(body.u32()),
                        under: self.name(body.u32()),
                        ns: body.u64(),
                        own_ns: body.u64(),
                        calls: body.u32(),
                    })
                    .collect();
                self.frames.push(Frame {
                    frame,
                    started_ns,
                    total_ns,
                    host_ns,
                    fixed_host_ns,
                    fixed_steps,
                    stages,
                    systems,
                });
            }
            kind::RENDER => {
                let frame = body.u64();
                let _started_ns = body.u64();
                let total_ns = body.u64();
                let parts: Vec<(String, u64)> =
                    (0..body.u8()).map(|_| (self.name(body.u32()), body.u64())).collect();
                let systems = (0..body.u32())
                    .map(|_| System {
                        name: self.name(body.u32()),
                        under: parts[body.u8() as usize].0.clone(),
                        ns: body.u64(),
                        own_ns: body.u64(),
                        calls: body.u32(),
                    })
                    .collect();
                self.renders.push(Render { frame, total_ns, parts, systems });
            }
            kind::HOST_NAMES | kind::HOST => {
                let all = body.0.len();
                self.host.push((kind, body.bytes(all).to_vec()));
            }
            other => panic!("a record of kind {other}"),
        }
        assert!(body.0.is_empty(), "a record of kind {kind} read to its end");
    }
}

/// Nothing is told while nothing records; once it does, a session starts and each frame finished
/// is told, numbered, its schedules timed under their names, and how long it took counted to the
/// next one's start.
#[test]
fn a_frame_is_timed_schedule_by_schedule_once_recording_starts() {
    let _serial = serial();
    let mut app = profiled();
    app.add_systems(Update, || std::thread::sleep(Duration::from_millis(3)));
    let mut told = Told::default();

    app.update();
    assert_eq!(told.take(app.world()), 0, "nothing while not recording");
    assert_eq!(current_frame(app.world()), None);

    set_recording(app.world(), true);
    for _ in 0..3 {
        app.update();
    }

    told.take(app.world());
    assert_eq!(told.sessions.len(), 1);
    let frames = &told.frames;
    assert_eq!(frames.len(), 2, "the third is still being timed");
    assert_eq!(frames[1].frame, frames[0].frame + 1);

    let names: Vec<&str> = frames[0].stages.iter().map(|(name, _)| name.as_str()).collect();
    assert!(names.contains(&"First"), "{names:?}");
    let update = names.iter().position(|name| *name == "Update").expect("Update is timed");
    let last = names.iter().position(|name| *name == "Last").expect("Last is timed");
    assert!(update < last, "in the order they run: {names:?}");
    assert!(frames[0].stages[update].1 >= 3_000_000, "Update slept 3 ms: {:?}", frames[0]);
    let schedules: u64 = frames[0].stages.iter().map(|(_, ns)| ns).sum();
    assert!(frames[0].total_ns >= schedules, "the frame is at least its schedules");
    assert_eq!(frames[1].started_ns, frames[0].started_ns + frames[0].total_ns);

    assert_eq!(told.take(app.world()), 0, "taken once");
    let session = told.sessions[0];
    assert!(matches!(current_frame(app.world()), Some((_, now)) if now == session));

    set_recording(app.world(), false);
    app.update();
    assert_eq!(told.take(app.world()), 0, "nothing once it stops");
}

/// What the host's calls take is counted into the frame they are in, its fixed steps apart,
/// and only while recording.
#[test]
fn the_hosts_calls_are_counted_into_their_frame() {
    let _serial = serial();
    let mut app = profiled();
    app.add_systems(First, |world: &mut World| host(world, Duration::from_micros(400), true));
    app.add_systems(Update, |world: &mut World| host(world, Duration::from_micros(900), false));
    app.add_systems(Last, |world: &mut World| host(world, Duration::from_micros(200), true));

    app.update();
    set_recording(app.world(), true);
    app.update();
    app.update();

    let mut told = Told::default();
    told.take(app.world());
    assert_eq!(told.frames.len(), 1);
    assert_eq!(told.frames[0].host_ns, 900_000);
    assert_eq!(told.frames[0].fixed_host_ns, 600_000);
    assert_eq!(told.frames[0].fixed_steps, 2);
    set_recording(app.world(), false);
}

/// Only the most recent records wait, with the session's start and the names, which every later
/// record needs; starting to record again lets go of them and starts a new session.
#[test]
fn what_waits_is_bounded_and_let_go_as_recording_starts_again() {
    let _serial = serial();
    let mut app = profiled();
    set_recording(app.world(), true);
    for _ in 0..(stream::KEPT + 5) {
        app.update();
    }

    let mut told = Told::default();
    assert_eq!(told.take(app.world()), stream::KEPT);
    assert_eq!(told.sessions.len(), 1, "the start kept");
    assert!(told.name_records > 0, "the names kept");
    assert_eq!(told.frames.len() + told.name_records + 1, stream::KEPT);
    for pair in told.frames.windows(2) {
        assert_eq!(pair[1].frame, pair[0].frame + 1, "the most recent, in order");
    }

    app.update();
    set_recording(app.world(), false);
    set_recording(app.world(), true);
    let mut again = Told::default();
    again.take(app.world());
    assert_eq!(again.sessions, [told.sessions[0] + 1], "a new session");
    assert!(again.frames.is_empty(), "let go");
    set_recording(app.world(), false);
}

/// The render thread's marks time its parts and tell its record at the last; a mark out of order,
/// before its start, counts nothing.
#[test]
fn a_drawing_is_timed_part_by_part() {
    let _serial = serial();
    let profile = Profile::default();
    profile.0.recording.store(true, Ordering::Relaxed);

    profile.render_mark(3, 7);
    assert!(profile.state().render.is_none(), "no drawing started");
    for index in 0..=RENDER_PART_COUNT {
        profile.render_mark(index, 41);
        std::thread::sleep(Duration::from_millis(1));
    }

    let mut told = Told::default();
    told.take_with(|into| profile.state().stream.take(into));
    let renders = &told.renders;
    assert_eq!(renders.len(), 1);
    assert_eq!(renders[0].frame, 41);
    let names: Vec<&str> = renders[0].parts.iter().map(|(name, _)| name.as_str()).collect();
    assert_eq!(names, RENDER_PARTS);
    assert!(renders[0].parts.iter().all(|(_, ns)| *ns >= 1_000_000), "{:?}", renders[0]);
    // Each part measured on its own: the whole within a microsecond of them.
    let parts: u64 = renders[0].parts.iter().map(|(_, ns)| ns).sum();
    assert!(renders[0].total_ns.abs_diff(parts) < 1_000, "{:?}", renders[0]);
    assert!(renders[0].systems.is_empty(), "no system of the render world's known");
}

/// The host's records are passed on as they are, all or none, and only in the session they were
/// written for.
#[test]
fn the_hosts_records_are_passed_on_whole_in_their_session() {
    let _serial = serial();
    let mut app = profiled();
    set_recording(app.world(), true);
    app.update();
    let (_, session) = current_frame(app.world()).expect("a frame is being timed");

    let record = |kind: u8, body: &[u8]| {
        let mut bytes = vec![kind];
        bytes.extend_from_slice(&(body.len() as u32).to_le_bytes());
        bytes.extend_from_slice(body);
        bytes
    };
    let mut records = record(kind::HOST_NAMES, b"names");
    records.extend(record(kind::HOST, b"frame"));

    push_host(app.world(), session, &records).expect("whole records");
    push_host(app.world(), session.wrapping_add(1), &record(kind::HOST, b"another")).unwrap();
    assert!(push_host(app.world(), session, &records[..records.len() - 1]).is_err(), "cut short");
    assert!(push_host(app.world(), session, &record(kind::FRAME, b"")).is_err(), "the engine's");

    let mut told = Told::default();
    told.take(app.world());
    assert_eq!(
        told.host,
        [(kind::HOST_NAMES, b"names".to_vec()), (kind::HOST, b"frame".to_vec())],
        "only the whole ones of the session"
    );
    set_recording(app.world(), false);
}

#[cfg(feature = "profiler")]
mod bevy_systems {
    use std::sync::Arc;

    use bevy_ecs::schedule::ScheduleLabel;
    use bevy_log::tracing_subscriber::Registry;
    use bevy_log::tracing_subscriber::layer::SubscriberExt;

    use super::super::systems::{self, Pending, Ran};
    use super::*;

    fn slow() {
        std::thread::sleep(Duration::from_millis(2));
    }

    fn slow_inside() {
        std::thread::sleep(Duration::from_millis(2));
    }

    #[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
    struct Inside;

    fn runs_a_schedule(world: &mut World) {
        world.run_schedule(Inside);
    }

    /// As the host's frame does, on the thread of the schedule it is in.
    fn as_the_host(_: &mut World) {
        std::thread::sleep(Duration::from_millis(5));
    }

    /// Bevy's systems are timed by name under the main schedule they ran in, a schedule one of them
    /// ran falling under it too and left out of that one's own time; the profile's marks are not
    /// timed, nor a system that calls the host, whose time is left out of the system it ran in.
    #[test]
    fn bevys_systems_are_timed_by_name_under_their_schedule() {
        let _serial = serial();
        let subscriber = Registry::default().with(systems::layer());
        bevy_log::tracing::subscriber::with_default(subscriber, || {
            let mut app = profiled();
            app.add_systems(Update, slow);
            let host = IntoSystem::into_system(as_the_host).with_name("abyss_core::app::run::host");
            app.add_systems(Inside, (slow_inside, host.after(slow_inside)));
            app.add_systems(Last, runs_a_schedule);

            app.update();
            set_recording(app.world(), true);
            app.update();
            app.update();
            set_recording(app.world(), false);

            let mut told = Told::default();
            told.take(app.world());
            assert_eq!(told.frames.len(), 1);
            let frame = &told.frames[0];

            let slow = frame.system("::slow");
            assert_eq!((slow.under.as_str(), slow.calls), ("Update", 1));
            assert!(slow.ns >= 2_000_000, "{slow:?}");
            assert_eq!(slow.own_ns, slow.ns, "nothing ran inside it");

            let inside = frame.system("::slow_inside");
            assert_eq!(inside.under, "Last", "under the main schedule it ran in");
            let runner = frame.system("::runs_a_schedule");
            assert_eq!(runner.under, "Last");
            assert!(runner.ns >= inside.ns, "{runner:?}");
            assert!(runner.ns < inside.ns + 4_000_000, "the host's 5 ms left out: {runner:?}");
            assert!(runner.own_ns < 1_000_000, "the schedule it ran left out: {runner:?}");

            assert!(
                frame
                    .systems
                    .iter()
                    .all(|system| !system.name.starts_with("abyss_core::profile::install")
                        && !system.name.starts_with("abyss_core::app::")),
                "the marks and the host are not timed: {:?}",
                frame.systems
            );
        });
    }

    /// A frame takes the runs that started in it, under the main schedule they started in or, between
    /// them, under extraction; a run of the render world's system in a drawing under way waits for
    /// the drawing, which takes it under its part; a run after the frame waits for the next; and one
    /// nothing took is let go once it is old.
    #[test]
    fn each_run_is_told_where_it_ran() {
        let _serial = serial();
        let ms = |count| Duration::from_millis(count);
        let start = Instant::now();
        let at = |count| start + ms(count);
        let ran =
            |name: &str, started, ns| Ran { name: Arc::from(name), started, ns, own_ns: ns / 2 };

        let mut pending = Pending::default();
        pending.render_names.extend([Arc::from("drawing"), Arc::from("both")]);
        pending.ran.extend([
            ran("first", at(1), 1_000),
            ran("first", at(2), 3_000),
            ran("second", at(11), 500),
            ran("between", at(25), 700),
            ran("both", at(5), 50),
            ran("drawing", at(16), 900),
            ran("next", at(30), 100),
        ]);
        let older = start.checked_sub(ms(1)).expect("an instant before");
        pending.ran.push(ran("older", older, 10));

        // Two schedules, from 0 to 10 ms and from 10 to 20; the frame ends at 30, and a drawing
        // started at 15.
        let spans = [(0, at(0), at(10)), (1, at(10), at(20))];
        let drawing = TimedRender {
            frame: 1,
            started: at(15),
            last: at(15),
            parts_ns: [0; RENDER_PART_COUNT],
            spans: Vec::new(),
        };
        let frame = pending.frame(&spans, at(0), at(30), Some(&drawing));
        let find = |told: &[systems::Timed], name: &str| {
            told.iter()
                .find(|timed| &*timed.name == name)
                .map(|timed| (timed.at, timed.ns, timed.own_ns, timed.calls))
        };
        assert_eq!(find(&frame, "first"), Some((Some(0), 4_000, 2_000, 2)));
        assert_eq!(find(&frame, "second"), Some((Some(1), 500, 250, 1)));
        assert_eq!(find(&frame, "between"), Some((None, 700, 350, 1)));
        assert_eq!(find(&frame, "both"), Some((Some(0), 50, 25, 1)), "before the drawing");
        for waiting in ["drawing", "next", "older"] {
            assert_eq!(find(&frame, waiting), None, "{waiting} waits");
        }

        let render = pending.render(&[(0, at(15), at(20)), (1, at(20), at(40))], at(15), at(40));
        assert_eq!(find(&render, "drawing"), Some((Some(0), 900, 450, 1)));
        assert_eq!(find(&render, "next"), None, "not the render world's");

        let next = pending.frame(&[], at(30), at(40), None);
        assert_eq!(find(&next, "next"), Some((None, 100, 50, 1)));
        assert!(pending.ran.iter().any(|ran| &*ran.name == "older"), "not old enough to let go");

        let later = start + systems::STALE + ms(100);
        pending.frame(&[], later, later + ms(1), None);
        assert!(pending.ran.iter().all(|ran| &*ran.name != "older"), "let go");
    }
}
