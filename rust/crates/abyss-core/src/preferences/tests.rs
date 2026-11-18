//! A player's folder: files written whole, read and deleted under it, names that would reach out
//! of it refused, and where a game's folder is on this platform.

use std::sync::atomic::{AtomicU64, Ordering};

use super::*;

/// A folder of its own for each test, under the platform's temporary folder.
fn scratch() -> PathBuf {
    static NEXT: AtomicU64 = AtomicU64::new(0);
    let at = std::env::temp_dir().join(format!(
        "abyss-player-{}-{}",
        std::process::id(),
        NEXT.fetch_add(1, Ordering::Relaxed)
    ));
    let _ = std::fs::remove_dir_all(&at);
    at
}

fn folder_in(at: &Path) -> PlayerFolder {
    let mut folder = PlayerFolder::default();
    folder.use_folder(Some(at.to_path_buf()));
    folder
}

/// A file is written, read back, written over and deleted; one in folders of its own makes them;
/// nothing is left beside it.
#[test]
fn a_file_is_written_read_and_deleted() {
    let at = scratch();
    let mut folder = folder_in(&at);
    assert_eq!(folder.folder(), Some(at.as_path()));

    assert_eq!(folder.read("input.json").unwrap(), None);
    folder.write("input.json", b"{\"a\":1}").unwrap();
    assert_eq!(folder.read("input.json").unwrap(), Some(&b"{\"a\":1}"[..]));
    folder.write("input.json", b"{}").unwrap();
    assert_eq!(folder.read("input.json").unwrap(), Some(&b"{}"[..]));

    folder.write("replays/level 1/first.bin", &[1, 2, 3]).unwrap();
    assert_eq!(folder.read("replays/level 1/first.bin").unwrap(), Some(&[1u8, 2, 3][..]));
    assert!(at.join("replays").join("level 1").join("first.bin").is_file());

    let mut left: Vec<String> = std::fs::read_dir(&at)
        .unwrap()
        .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
        .collect();
    left.sort();
    assert_eq!(left, ["input.json", "replays"], "nothing written beside them");

    assert!(folder.delete("input.json").unwrap());
    assert!(!folder.delete("input.json").unwrap());
    assert_eq!(folder.read("input.json").unwrap(), None);
    let _ = std::fs::remove_dir_all(&at);
}

/// A name that is empty, absolute, reaches up, or has a part no file can be called is refused,
/// before anything is touched.
#[test]
fn a_name_that_is_no_player_file_is_refused() {
    let at = scratch();
    let mut folder = folder_in(&at);
    for name in [
        "",
        "/input.json",
        "../input.json",
        "a/../b",
        "a//b",
        "a/./b",
        "C:input.json",
        "a\\b",
        "what?",
        "con.",
        "end ",
        "tab\there",
    ] {
        match folder.write(name, b"x") {
            Err(AbyssError::InvalidPlayerData(why)) => {
                assert!(why.contains("is no player file"), "{why}")
            }
            other => panic!("{name:?} was not refused: {other:?}"),
        }
        assert!(matches!(folder.read(name), Err(AbyssError::InvalidPlayerData(_))), "{name:?}");
        assert!(matches!(folder.delete(name), Err(AbyssError::InvalidPlayerData(_))), "{name:?}");
    }
    // Saying why: a part that reaches up is not one ending in a dot.
    match folder.write("a/../b", b"x") {
        Err(AbyssError::InvalidPlayerData(why)) => assert!(why.contains("empty, . or .."), "{why}"),
        other => panic!("a/../b was not refused: {other:?}"),
    }
    assert!(!at.exists(), "nothing was made");
}

/// With no folder said, nothing is kept and that is said.
#[test]
fn with_no_folder_nothing_is_kept() {
    let mut folder = PlayerFolder::default();
    assert_eq!(folder.folder(), None);
    match folder.write("input.json", b"x") {
        Err(AbyssError::InvalidPlayerData(why)) => assert!(why.contains("no folder"), "{why}"),
        other => panic!("{other:?}"),
    }
    assert!(folder.read("input.json").is_err());
    assert!(folder.delete("input.json").is_err());

    let at = scratch();
    folder.use_folder(Some(at.clone()));
    folder.use_folder(None);
    assert_eq!(folder.folder(), None);
}

/// Each platform's own folder for its applications' data, from its environment: iOS's in the app's
/// container under `Library/Application Support`, where its sandbox lets it write, as a Mac user's;
/// Linux's `XDG_DATA_HOME`, else `.local/share`; Windows' `LOCALAPPDATA`; none where none is said.
#[test]
fn each_platform_keeps_applications_data_in_its_own_folder() {
    fn vars<'a>(said: &'a [(&str, &str)]) -> impl Fn(&str) -> Option<std::ffi::OsString> + 'a {
        move |name| said.iter().find(|(named, _)| *named == name).map(|(_, value)| value.into())
    }
    let container = "/var/mobile/Containers/Data/Application/5DF3C27B";

    assert_eq!(
        base_on("ios", vars(&[("HOME", container)])),
        Some(Path::new(container).join("Library").join("Application Support"))
    );
    assert_eq!(
        base_on("macos", vars(&[("HOME", "/Users/jane")])),
        Some(PathBuf::from("/Users/jane/Library/Application Support"))
    );
    assert_eq!(
        base_on("linux", vars(&[("HOME", "/home/jane")])),
        Some(PathBuf::from("/home/jane/.local/share"))
    );
    assert_eq!(
        base_on("linux", vars(&[("HOME", "/home/jane"), ("XDG_DATA_HOME", "/data")])),
        Some(PathBuf::from("/data"))
    );
    assert_eq!(
        base_on("windows", vars(&[("LOCALAPPDATA", r"C:\Users\jane\AppData\Local")])),
        Some(PathBuf::from(r"C:\Users\jane\AppData\Local"))
    );
    assert_eq!(base_on("ios", vars(&[("HOME", "")])), None);
    assert_eq!(base_on("windows", vars(&[])), None);
}

/// A game's folder is under the platform's own, its company's folder in it where it says one, a
/// character a folder cannot be called written `_`, and Game where it says no name.
#[test]
fn a_game_s_folder_is_where_the_platform_keeps_its_data() {
    let Some(base) = base_folder() else {
        return;
    };
    assert_eq!(folder_for("Acme", "Rocket").unwrap(), base.join("Acme").join("Rocket"));
    assert_eq!(folder_for("", "Rocket").unwrap(), base.join("Rocket"));
    assert_eq!(
        folder_for("  A/B ", "Space: Odyssey?.").unwrap(),
        base.join("A_B").join("Space_ Odyssey_")
    );
    assert_eq!(folder_for("Acme", " ").unwrap(), base.join("Acme").join("Game"));

    let mut folder = PlayerFolder::default();
    folder.use_game("Acme", "Rocket").unwrap();
    assert_eq!(folder.folder(), Some(base.join("Acme").join("Rocket").as_path()));
    if cfg!(windows) {
        assert_eq!(Some(base), std::env::var_os("LOCALAPPDATA").map(PathBuf::from));
    }
}
