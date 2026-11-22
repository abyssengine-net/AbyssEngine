use super::*;

/// One session a process, so the tests that begin one take turns.
static TURN: Mutex<()> = Mutex::new(());

fn turn() -> MutexGuard<'static, ()> {
    TURN.lock().unwrap_or_else(PoisonError::into_inner)
}

/// A folder of its own for a test, empty.
fn folder(name: &str) -> PathBuf {
    let folder = std::env::temp_dir().join(format!("abyss-session-{name}-{}", std::process::id()));
    let _ = fs::remove_dir_all(&folder);
    folder
}

fn read(path: &Path) -> String {
    fs::read_to_string(path).unwrap()
}

/// A session writes what the log keeps to a file of its own, its first line saying what wrote it,
/// a warning flushed at once; ended well, its marker goes and its log stays.
#[test]
fn a_session_writes_what_the_log_keeps_to_its_file() {
    let _turn = turn();
    let folder = folder("writes");

    assert!(begin(&folder, "editor", "0.7.0", KEEP).unwrap().is_empty());
    let log = log_path().unwrap();
    assert!(log.file_name().unwrap().to_string_lossy().starts_with("editor-"));
    crate::log::write(Severity::Warning, "game", "the bridge is out");

    let text = read(&log);
    assert!(text.starts_with("0.7.0 on "), "{text}");
    assert!(text.contains(" WARN  game: the bridge is out\n"), "{text}");

    end();
    assert!(log_path().is_none());
    assert!(log.exists());
    assert_eq!(fs::read_dir(&folder).unwrap().count(), 1, "the marker is gone");
    let _ = fs::remove_dir_all(&folder);
}

/// A session before this one that never ended is found by its marker, which goes: its log, version,
/// when it began and whether it froze; one whose marker is still held, a process still running, is
/// left alone, and so is another name's.
#[test]
fn a_session_that_never_ended_is_found_by_the_next() {
    let _turn = turn();
    let folder = folder("ended");
    fs::create_dir_all(&folder).unwrap();
    let past = |stem: &str, froze: u8| {
        fs::write(folder.join(format!("{stem}.log")), "what it said\n").unwrap();
        fs::write(
            folder.join(format!("{stem}.session")),
            format!("version=0.6.0\nstarted=1000\nlog={stem}.log\nfroze={froze}\n"),
        )
        .unwrap();
    };
    past("editor-2026-11-01-10-00-00", 1);
    past("player-2026-11-01-10-00-00", 0);
    past("editor-2026-11-02-10-00-00", 0);
    let running = OpenOptions::new()
        .read(true)
        .write(true)
        .open(folder.join("editor-2026-11-02-10-00-00.session"))
        .unwrap();
    running.try_lock().unwrap();

    let ended = begin(&folder, "editor", "0.7.0", KEEP).unwrap();
    end();

    assert_eq!(
        ended,
        [Ended {
            log: folder.join("editor-2026-11-01-10-00-00.log"),
            version: "0.6.0".into(),
            started_ms: 1000,
            froze: true,
        }]
    );
    assert_eq!(super::ended(), ended);
    assert!(!folder.join("editor-2026-11-01-10-00-00.session").exists());
    assert!(folder.join("editor-2026-11-02-10-00-00.session").exists(), "held, so running");
    assert!(folder.join("player-2026-11-01-10-00-00.session").exists(), "another name's");
    running.unlock().unwrap();
    drop(running);
    let _ = fs::remove_dir_all(&folder);
}

/// All but the newest logs of a name go as a session begins, the one beginning among those kept;
/// a log of a session found ended stays to be read, and another name's is not counted.
#[test]
fn the_newest_logs_are_kept() {
    let _turn = turn();
    let folder = folder("keep");
    fs::create_dir_all(&folder).unwrap();
    for day in 1..=4 {
        fs::write(folder.join(format!("editor-2026-11-0{day}-10-00-00.log")), "").unwrap();
    }
    fs::write(folder.join("player-2026-11-01-10-00-00.log"), "").unwrap();
    fs::write(
        folder.join("editor-2026-11-01-10-00-00.session"),
        "version=0.6.0\nstarted=1\nlog=editor-2026-11-01-10-00-00.log\nfroze=0\n",
    )
    .unwrap();

    begin(&folder, "editor", "0.7.0", 2).unwrap();
    let beginning = log_path().unwrap();
    end();

    let mut left: Vec<String> = fs::read_dir(&folder)
        .unwrap()
        .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
        .collect();
    left.sort();
    let beginning = beginning.file_name().unwrap().to_string_lossy().into_owned();
    assert_eq!(
        left,
        [
            "editor-2026-11-01-10-00-00.log",
            "editor-2026-11-04-10-00-00.log",
            beginning.as_str(),
            "player-2026-11-01-10-00-00.log",
        ]
    );
    let _ = fs::remove_dir_all(&folder);
}

/// A frame running past the limit is said once, as an error, and marked in the marker; ended after
/// all, that is said too, and the marker is as before.
#[test]
fn a_frozen_frame_is_said_and_marked_and_unmarked_when_it_ends() {
    let _turn = turn();
    let folder = folder("froze");
    begin(&folder, "editor", "0.7.0", KEEP).unwrap();
    let log = log_path().unwrap();

    let began = now_ms();
    look(began + 5_000, began);
    assert!(!read(&log).contains("has not finished a frame"), "not yet");

    look(began + 11_000, began);
    look(began + 12_000, began);
    let text = read(&log);
    assert_eq!(text.matches("has not finished a frame for 11 s").count(), 1, "{text}");
    assert!(text.contains(" ERROR engine: the engine thread"), "{text}");

    look(began + 14_000, 0);
    assert!(read(&log).contains(" WARN  engine: the engine thread finished its frame after 14 s"));

    // Frozen again, and the process gone without ending: the next session finds it frozen.
    look(began + 20_000, began);
    let saved = open().take().unwrap();
    ACTIVE.store(false, Ordering::Release);
    let _ = saved.marker.unlock();
    drop(saved);
    FROZE_SINCE.store(0, Ordering::Relaxed);

    let ended = begin(&folder, "editor", "0.7.0", KEEP).unwrap();
    end();
    assert_eq!(ended.len(), 1);
    assert!(ended[0].froze);
    assert_eq!(ended[0].log, log);
    let _ = fs::remove_dir_all(&folder);
}

/// A panic is written with where it was raised and its stack, and flushed.
#[test]
fn a_panic_is_written_with_its_stack() {
    let _turn = turn();
    let folder = folder("panic");
    begin(&folder, "player", "0.7.0", KEEP).unwrap();
    let log = log_path().unwrap();

    panicked(Some("the cart left the rails"), "src/cart.rs:12:5");

    let text = read(&log);
    end();
    assert!(
        text.contains(" ERROR panic: panicked at src/cart.rs:12:5: the cart left the rails\n"),
        "{text}"
    );
    let _ = fs::remove_dir_all(&folder);
}

/// A panic raised while another thread writes a line waits for it, and is written after.
#[test]
fn a_panic_waits_for_a_line_another_thread_writes() {
    let _turn = turn();
    let folder = folder("panic-waits");
    begin(&folder, "player", "0.7.0", KEEP).unwrap();
    let log = log_path().unwrap();

    let writing = open();
    let (raising, raised) = std::sync::mpsc::channel();
    let panicking = std::thread::spawn(move || {
        raising.send(()).unwrap();
        panicked(Some("the brakes failed"), "src/cart.rs:20:9");
    });
    raised.recv().unwrap();
    std::thread::sleep(Duration::from_millis(100));
    drop(writing);
    panicking.join().unwrap();

    let text = read(&log);
    end();
    assert!(
        text.contains(" ERROR panic: panicked at src/cart.rs:20:9: the brakes failed\n"),
        "{text}"
    );
    let _ = fs::remove_dir_all(&folder);
}

/// A session begun after the process has said things writes them first, as far as the log's ring
/// holds them, so a game that begins it once it knows its player's folder has its whole run.
#[test]
fn a_session_begun_late_writes_what_was_said_before_it() {
    let _turn = turn();
    let folder = folder("late");
    crate::log::write(Severity::Info, "player", "the window opened before the session");

    begin(&folder, "player", "0.7.0", KEEP).unwrap();
    let log = log_path().unwrap();
    crate::log::write(Severity::Info, "player", "the scene opened after it");
    flush();
    let text = read(&log);
    end();

    let before = text.find(" INFO  player: the window opened before the session\n");
    let after = text.find(" INFO  player: the scene opened after it\n");
    assert!(text.starts_with("0.7.0 on "), "{text}");
    assert!(before.is_some() && after.is_some() && before < after, "{text}");
    let _ = fs::remove_dir_all(&folder);
}

/// A log stops at its limit, saying so, and writes nothing after.
#[test]
fn a_log_stops_at_its_limit() {
    let _turn = turn();
    let folder = folder("limit");
    begin(&folder, "editor", "0.7.0", KEEP).unwrap();
    let log = log_path().unwrap();

    let big = "x".repeat(usize::try_from(FILE_LIMIT).unwrap() / 2);
    append(Severity::Info, "game", &big, 0);
    append(Severity::Info, "game", &big, 0);
    append(Severity::Error, "game", "after the limit", 0);
    end();

    let text = read(&log);
    assert!(text.len() as u64 <= FILE_LIMIT + 200, "{}", text.len());
    assert!(text.ends_with(
        "(the log stops here: it reached its 10 MB, and the session goes on without it)\n"
    ));
    assert!(!text.contains("after the limit"));
    let _ = fs::remove_dir_all(&folder);
}

/// A time as a line and a file name say it, in UTC, across a leap day and before 1970.
#[test]
fn times_are_said_in_utc() {
    assert_eq!(line_stamp(0), "1970-01-01 00:00:00.000");
    assert_eq!(line_stamp(951_782_400_123), "2000-02-29 00:00:00.123");
    assert_eq!(line_stamp(1_709_251_199_999), "2024-02-29 23:59:59.999");
    assert_eq!(line_stamp(-86_400_000), "1969-12-31 00:00:00.000");
    assert_eq!(file_stamp(1_709_251_199_999), "2024-02-29-23-59-59");
}
