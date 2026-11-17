//! The platform's trash, which a file or folder deleted in the editor goes to.
//!
//! **The trash, not a delete.** What the editor deletes is moved to the system's trash. A texture
//! deleted by a slip of the Delete key is then in the Recycle Bin, where the platform's own file
//! manager puts it back, rather than gone.
//!
//! **Through the `trash` crate**, which does it the way each platform's file manager does:
//!
//! - **Windows:** the shell's `IFileOperation`, allowed to undo and showing nothing of its own but
//!   the warning that something is about to be deleted for good (trash 5.2.9,
//!   `src/windows.rs:95-97`). A drive with no Recycle Bin is what gets that warning; answered no,
//!   nothing is deleted and this says so.
//! - **macOS:** `NSFileManager`'s `trashItemAtURL`, rather than the crate's default of asking
//!   Finder to do it, which first asks the person for permission to control Finder
//!   (`src/macos/mod.rs:22-43`).
//! - **Linux and the BSDs:** the freedesktop.org trash, which the crate writes itself
//!   (`src/freedesktop.rs`).
//!
//! **On a thread of its own, for as long as it takes.** On Windows the crate starts COM on the
//! calling thread as a single-threaded apartment, and panics if the thread already joined the
//! multi-threaded one (`src/windows.rs:317-346`). A .NET thread-pool thread has, and whether the
//! thread a caller is on has is not something this can know; a thread made for the call has done
//! nothing yet, so the crate's start of COM is the first, and it is ended when the thread is. The
//! caller waits for it, so a folder of thousands of files holds the caller as long as the platform
//! takes over them.

use std::path::Path;
use std::thread;

use trash::TrashContext;

use crate::caught::Caught;
use crate::error::{AbyssError, AbyssResult};

/// Moves a file or a folder, and everything in it, to the platform's trash.
///
/// # Errors
///
/// [`AbyssError::NotTrashed`], saying why, when `path` is not a whole path, when nothing is there,
/// or when the platform refused — a file another program has open, a drive with no trash whose
/// warning was answered no. Nothing is deleted then.
pub fn put_in_trash(path: &Path) -> AbyssResult<()> {
    if !path.is_absolute() {
        return Err(AbyssError::NotTrashed(format!(
            "'{}' is not a whole path, so which file it means depends on where the program started",
            path.display()
        )));
    }

    // The link itself, not what it points at: a link is what would be moved, as the crate says of
    // one (trash 5.2.9, `src/lib.rs:72-73`).
    if std::fs::symlink_metadata(path).is_err() {
        return Err(AbyssError::NotTrashed(format!("'{}' is not there", path.display())));
    }

    let owned = path.to_owned();
    let asked = thread::Builder::new()
        .name("abyss-trash".into())
        .spawn(move || context().delete(&owned))
        .map_err(|error| AbyssError::NotTrashed(format!("no thread to do it on: {error}")))?;

    match asked.join() {
        Ok(Ok(())) => Ok(()),
        Ok(Err(error)) => Err(AbyssError::NotTrashed(error.to_string())),
        Err(payload) => Err(AbyssError::NotTrashed(format!(
            "the platform's trash failed: {}",
            Caught::of(&*payload).message
        ))),
    }
}

/// How the platform's trash is asked: as the crate asks it, but on macOS through the file manager
/// rather than through Finder.
fn context() -> TrashContext {
    #[cfg(target_os = "macos")]
    {
        use trash::macos::{DeleteMethod, TrashContextExtMacos};

        let mut context = TrashContext::default();
        context.set_delete_method(DeleteMethod::NsFileManager);
        context
    }

    #[cfg(not(target_os = "macos"))]
    {
        TrashContext::default()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;
    use std::path::PathBuf;

    /// A folder of the test's own under the platform's temporary folder, taken out afterwards.
    struct Scratch(PathBuf);

    impl Scratch {
        fn new() -> Self {
            let unique = format!(
                "abyss-trash-{}-{}",
                std::process::id(),
                std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)
                    .unwrap()
                    .as_nanos()
            );
            let path = std::env::temp_dir().join(unique);
            fs::create_dir_all(&path).unwrap();
            Self(path)
        }
    }

    impl Drop for Scratch {
        fn drop(&mut self) {
            let _ = fs::remove_dir_all(&self.0);
        }
    }

    /// Finds what the test put in the platform's trash by its name, which is the test's alone, and
    /// deletes it from there for good, so a test run leaves the person's trash as it found it.
    #[cfg(any(windows, all(unix, not(target_os = "macos"))))]
    fn take_back_out(name: &str) -> usize {
        let found: Vec<_> = trash::os_limited::list()
            .unwrap()
            .into_iter()
            .filter(|item| item.name == name)
            .collect();
        let count = found.len();

        trash::os_limited::purge_all(found).unwrap();
        count
    }

    #[cfg(any(windows, all(unix, not(target_os = "macos"))))]
    fn unique_name(stem: &str) -> String {
        format!(
            "{stem}-{}-{}",
            std::process::id(),
            std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).unwrap().as_nanos()
        )
    }

    /// A file goes, and is in the platform's trash under its own name, once.
    #[test]
    #[cfg(any(windows, all(unix, not(target_os = "macos"))))]
    fn a_file_goes_to_the_trash_and_is_found_there() {
        let scratch = Scratch::new();
        let name = unique_name("rock") + ".png";
        let file = scratch.0.join(&name);
        fs::write(&file, b"not really a png").unwrap();

        put_in_trash(&file).unwrap();

        assert!(!file.exists());
        assert_eq!(take_back_out(&name), 1);
        assert_eq!(take_back_out(&name), 0);
    }

    /// A folder goes whole, with what is in it.
    #[test]
    #[cfg(any(windows, all(unix, not(target_os = "macos"))))]
    fn a_folder_goes_whole() {
        let scratch = Scratch::new();
        let name = unique_name("textures");
        let folder = scratch.0.join(&name);
        fs::create_dir_all(folder.join("inner")).unwrap();
        fs::write(folder.join("inner").join("wall.png"), b"x").unwrap();

        put_in_trash(&folder).unwrap();

        assert!(!folder.exists());
        assert!(scratch.0.exists(), "only the folder named goes");
        assert_eq!(take_back_out(&name), 1);
    }

    /// Nothing there is refused, saying so, and so is a path that is not whole.
    #[test]
    fn what_is_not_there_is_refused() {
        let scratch = Scratch::new();
        let missing = scratch.0.join("missing.png");

        match put_in_trash(&missing) {
            Err(AbyssError::NotTrashed(why)) => assert!(why.contains("is not there"), "{why}"),
            other => panic!("expected a refusal, got {other:?}"),
        }

        fs::write(scratch.0.join("here.png"), b"x").unwrap();
        match put_in_trash(Path::new("here.png")) {
            Err(AbyssError::NotTrashed(why)) => assert!(why.contains("not a whole path"), "{why}"),
            other => panic!("expected a refusal, got {other:?}"),
        }

        assert!(scratch.0.join("here.png").exists());
    }

    /// A file another program holds open with no sharing is refused by the platform, and stays
    /// where it was: nothing is deleted when the trash will not take it. Windows, where a file can
    /// be held that way.
    #[test]
    #[cfg(windows)]
    fn a_file_held_open_elsewhere_is_refused_and_stays() {
        use std::os::windows::fs::OpenOptionsExt;

        let scratch = Scratch::new();
        let name = unique_name("held") + ".png";
        let file = scratch.0.join(&name);
        fs::write(&file, b"x").unwrap();

        let held = fs::OpenOptions::new().read(true).share_mode(0).open(&file).unwrap();
        let refused = put_in_trash(&file);
        drop(held);

        assert!(matches!(refused, Err(AbyssError::NotTrashed(_))), "{refused:?}");
        assert!(file.exists());
        assert_eq!(take_back_out(&name), 0);
    }

    /// The refusal crosses the boundary as its own code.
    #[test]
    fn a_refusal_has_a_code_of_its_own() {
        assert_eq!(AbyssError::NotTrashed(String::new()).code(), -61);
    }
}
