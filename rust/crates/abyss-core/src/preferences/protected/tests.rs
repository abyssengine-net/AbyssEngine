//! A player's protected files: read back as they were written, never in the clear, none where
//! they were changed or their key is gone, and their key kept as safely as the platform keeps it.

use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, Ordering};

use super::*;

/// A folder of its own for each test, under the platform's temporary folder.
fn scratch() -> PathBuf {
    static NEXT: AtomicU64 = AtomicU64::new(0);
    let at = std::env::temp_dir().join(format!(
        "abyss-protected-{}-{}",
        std::process::id(),
        NEXT.fetch_add(1, Ordering::Relaxed)
    ));
    let _ = std::fs::remove_dir_all(&at);
    at
}

/// A folder an editor keeps a game's data in: the key kept in it.
fn editors(at: &Path) -> PlayerFolder {
    let mut folder = PlayerFolder::default();
    folder.use_folder(Some(at.to_path_buf()));
    folder
}

/// A game's own folder, at `at` rather than where the platform puts it: the key kept by the
/// platform where it keeps one.
fn games(at: &Path) -> PlayerFolder {
    let mut folder = editors(at);
    folder.keeper = Keeper::Platform(vault::service("Abyss Tests", "Protected"));
    folder
}

const TOKEN: &[u8] = b"{\"token\":\"secret-session-token\"}";

/// What is written comes back, under a name in folders of its own too, and none of it is in the
/// clear on the disk; a folder opened afresh reads it with the key kept beside it; an editor's
/// folder says it is not protected.
#[test]
fn a_protected_file_comes_back_and_is_never_in_the_clear() {
    let at = scratch();
    let mut folder = editors(&at);
    assert_eq!(folder.read_protected("auth.protected").unwrap(), None);
    folder.write_protected("auth.protected", TOKEN).unwrap();
    folder.write_protected("accounts/main.protected", b"second").unwrap();
    assert_eq!(folder.read_protected("auth.protected").unwrap(), Some(TOKEN));

    let on_disk = std::fs::read(at.join("auth.protected")).unwrap();
    assert!(!on_disk.windows(6).any(|window| window == b"secret"), "nothing in the clear");
    let key = std::fs::read(at.join(KEY_FILE)).unwrap();
    assert_eq!((key.len(), key[0]), (1 + KEY, AS_IT_IS));
    assert!(!folder.is_protected().unwrap(), "an editor's folder keeps its key itself");

    let mut again = editors(&at);
    assert_eq!(again.read_protected("auth.protected").unwrap(), Some(TOKEN));
    assert_eq!(again.read_protected("accounts/main.protected").unwrap(), Some(&b"second"[..]));
    let _ = std::fs::remove_dir_all(at);
}

/// A file changed by a byte, or kept with a key that is gone or another, is none - no error - and
/// writing it again keeps it with the key there is.
#[test]
fn a_protected_file_changed_or_without_its_key_is_none() {
    let at = scratch();
    let mut folder = editors(&at);
    folder.write_protected("auth.protected", TOKEN).unwrap();

    let path = at.join("auth.protected");
    let mut changed = std::fs::read(&path).unwrap();
    let last = changed.len() - 1;
    changed[last] ^= 1;
    std::fs::write(&path, &changed).unwrap();
    assert_eq!(editors(&at).read_protected("auth.protected").unwrap(), None);

    folder.write_protected("auth.protected", TOKEN).unwrap();
    std::fs::remove_file(at.join(KEY_FILE)).unwrap();
    let mut keyless = editors(&at);
    assert_eq!(keyless.read_protected("auth.protected").unwrap(), None, "its key is gone");
    keyless.write_protected("auth.protected", b"anew").unwrap();
    assert_eq!(editors(&at).read_protected("auth.protected").unwrap(), Some(&b"anew"[..]));

    std::fs::write(at.join(KEY_FILE), b"not a key").unwrap();
    assert_eq!(editors(&at).read_protected("auth.protected").unwrap(), None, "a key that is none");
    let _ = std::fs::remove_dir_all(at);
}

/// A game's key is kept by the platform where it has a safe place: on Windows wrapped by DPAPI in
/// the folder, the key nowhere in the clear, and read back by a folder opened afresh; where there is
/// none, a Linux's, kept as it is and said to be; and so on a Mac for a game signed by no team, as a
/// test's executable is, which the Keychain would ask the player's password of at each new build -
/// so this never keeps a key in the machine's own Keychain. iOS's Keychain is left out here.
#[cfg(not(target_os = "ios"))]
#[test]
fn a_games_key_is_kept_as_safely_as_the_platform_keeps_it() {
    #[cfg(target_os = "macos")]
    assert!(!vault::signed_by_a_team(), "a test's executable is signed ad hoc");

    let at = scratch();
    let mut folder = games(&at);
    folder.write_protected("auth.protected", TOKEN).unwrap();
    let kept = std::fs::read(at.join(KEY_FILE)).unwrap();
    let key = folder.key.bytes.unwrap();
    if cfg!(target_os = "windows") {
        assert!(folder.is_protected().unwrap());
        assert_eq!(kept[0], WRAPPED);
        assert!(!kept.windows(KEY).any(|window| window == key), "the key is never in the clear");
    } else {
        assert!(!folder.is_protected().unwrap());
        assert_eq!(kept, [&[AS_IT_IS][..], &key].concat());
    }
    assert_eq!(games(&at).read_protected("auth.protected").unwrap(), Some(TOKEN));
    let _ = std::fs::remove_dir_all(at);
}

/// A key an editor's folder kept as it is, read by a game of that folder, is given to the platform
/// where it keeps keys - on Windows wrapped by DPAPI in its file - and the files it opened are read
/// as before; where it keeps none, a Linux's or a Mac game's signed by no team, it stays as it is.
/// iOS's Keychain is left out here.
#[cfg(not(target_os = "ios"))]
#[test]
fn a_key_kept_in_the_folder_is_given_to_the_platform_once_it_keeps_keys() {
    let at = scratch();
    editors(&at).write_protected("auth.protected", TOKEN).unwrap();
    let before = std::fs::read(at.join(KEY_FILE)).unwrap();

    let mut folder = games(&at);
    assert_eq!(folder.read_protected("auth.protected").unwrap(), Some(TOKEN));
    let after = std::fs::read(at.join(KEY_FILE)).unwrap();
    if cfg!(target_os = "windows") {
        assert!(folder.is_protected().unwrap());
        assert_eq!(after[0], WRAPPED);
        assert!(
            !after.windows(KEY).any(|window| window == &before[1..]),
            "the key is no longer in the clear"
        );
    } else {
        assert!(!folder.is_protected().unwrap());
        assert_eq!(after, before);
    }
    assert_eq!(games(&at).read_protected("auth.protected").unwrap(), Some(TOKEN));
    let _ = std::fs::remove_dir_all(at);
}

/// Where the platform says who owns a file, a protected file and its key are their owner's alone.
#[cfg(unix)]
#[test]
fn a_protected_file_and_its_key_are_their_owners_alone() {
    use std::os::unix::fs::PermissionsExt;

    let at = scratch();
    editors(&at).write_protected("auth.protected", TOKEN).unwrap();
    for name in ["auth.protected", KEY_FILE] {
        let mode = std::fs::metadata(at.join(name)).unwrap().permissions().mode();
        assert_eq!(mode & 0o777, 0o600, "{name}");
    }
    let _ = std::fs::remove_dir_all(at);
}
