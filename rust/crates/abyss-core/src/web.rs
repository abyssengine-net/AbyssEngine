//! A game in a browser: its files, its random bytes, and its log.
//!
//! # The page's disk
//!
//! A browser gives a page no files. A web build is a page that fetches its files (its packs, its
//! settings) before it starts, and answers the game's reads of them from memory: the calls of
//! WASI's first version (`wasi_snapshot_preview1`), which the C library the game's C# is compiled
//! against makes for every file it opens. The game's own C# reads its settings that way; this is
//! the engine's half, for what it reads by path itself, a pack.
//!
//! The directory the page answers for is the first WASI gives a program, number 3, which is the
//! whole of the page's disk: `/`. A path is opened relative to it, without its leading slash, as
//! WASI opens every path relative to a directory it was given.
//!
//! # What it keeps
//!
//! A player's data (their settings, their saves) is kept in `/data` on the page's disk ([`DATA`]):
//! the page loads what is there from the browser's own storage before the game starts, and saves
//! each file written there as it is written. The engine writes it as it writes a file on a disk
//! ([`File::create`], [`rename`] and the rest, the standard library's `std::fs` by name), as the
//! game's C# does through its C library.
//!
//! # The log
//!
//! What the engine logs goes to the page's console ([`Console`]), as a game's output goes to a
//! terminal: errors and warnings as the console's own, so they stand out as in a terminal; without
//! the time, which the console adds to every line itself.

use std::io;
use std::path::Path;

use bevy_log::tracing::{Level, Metadata as Event};
use bevy_log::tracing_subscriber::fmt::MakeWriter;
use wasm_bindgen::prelude::wasm_bindgen;

/// The directory the page gives the game, the root of everything it fetched.
const ROOT: u32 = 3;

/// The folder on the page's disk the page keeps, in the browser's own storage: a player's data.
pub const DATA: &str = "/data";

/// `rights::FD_WRITE | rights::FD_SYNC | rights::FD_SEEK` with what reading asks: what a file
/// written is opened to be asked.
const WRITE_RIGHTS: u64 = READ_RIGHTS | (1 << 6) | (1 << 4);

/// `oflags::CREAT | oflags::TRUNC`: a file made, or emptied where it is there.
const CREATE: u32 = 1 | 8;

/// `errno::EXIST`, `errno::NOENT`.
const EXIST: u32 = 20;
const NOENT: u32 = 44;

/// `rights::FD_READ | rights::FD_SEEK | rights::FD_FILESTAT_GET`: what a file of a pack is opened
/// to be asked.
const READ_RIGHTS: u64 = (1 << 1) | (1 << 2) | (1 << 21);

/// `filetype::REGULAR_FILE`.
const REGULAR_FILE: u8 = 4;

// The calls as WASI's first version declares them (`wasi_snapshot_preview1.witx`), each lowered
// to the core types it has in a module: a handle, flags and lengths as 32 bits, rights and
// offsets as 64, an error number returned, zero for none. The same as the C library declares
// them, so the one import serves both.
#[link(wasm_import_module = "wasi_snapshot_preview1")]
unsafe extern "C" {
    fn path_open(
        directory: u32,
        lookup: u32,
        path: *const u8,
        path_length: usize,
        open: u32,
        rights: u64,
        inherited: u64,
        flags: u32,
        opened: *mut u32,
    ) -> u32;
    fn fd_pread(file: u32, buffers: *const Buffer, count: usize, at: u64, read: *mut usize) -> u32;
    fn fd_write(file: u32, buffers: *const Buffer, count: usize, written: *mut usize) -> u32;
    fn fd_sync(file: u32) -> u32;
    fn fd_filestat_get(file: u32, stat: *mut FileStat) -> u32;
    fn fd_close(file: u32) -> u32;
    fn path_create_directory(directory: u32, path: *const u8, path_length: usize) -> u32;
    fn path_rename(
        from_directory: u32,
        from: *const u8,
        from_length: usize,
        to_directory: u32,
        to: *const u8,
        to_length: usize,
    ) -> u32;
    fn path_unlink_file(directory: u32, path: *const u8, path_length: usize) -> u32;
    fn random_get(buffer: *mut u8, length: usize) -> u32;
}

/// `iovec`: where a read puts what it reads, or a write takes what it writes from.
#[repr(C)]
struct Buffer {
    start: *mut u8,
    length: usize,
}

/// `filestat`: what a file is.
#[repr(C)]
#[derive(Default)]
struct FileStat {
    device: u64,
    inode: u64,
    kind: u8,
    links: u64,
    size: u64,
    accessed: u64,
    modified: u64,
    changed: u64,
}

/// A file on the page's disk, opened to be read anywhere in it, or made to be written.
#[derive(Debug)]
pub struct File {
    handle: u32,
}

/// What [`File::metadata`] says, as [`std::fs::Metadata`] says it for a file on a disk.
#[derive(Debug, Clone, Copy)]
pub struct Metadata {
    length: u64,
}

impl Metadata {
    /// Its length in bytes.
    pub fn len(&self) -> u64 {
        self.length
    }

    /// Whether it is empty.
    pub fn is_empty(&self) -> bool {
        self.length == 0
    }
}

impl File {
    /// Opens a file the page fetched, by its path on the page's disk.
    ///
    /// # Errors
    ///
    /// What the page answers: [`io::ErrorKind::NotFound`] for a file it does not have.
    pub fn open(path: &Path) -> io::Result<Self> {
        Self::opened(path, 0, READ_RIGHTS)
    }

    /// Makes a file on the page's disk to be written, or empties the one there.
    ///
    /// # Errors
    ///
    /// What the page answers: [`io::ErrorKind::NotFound`] where its folder is not there.
    pub fn create(path: &Path) -> io::Result<Self> {
        Self::opened(path, CREATE, WRITE_RIGHTS)
    }

    fn opened(path: &Path, open: u32, rights: u64) -> io::Result<Self> {
        let relative = relative(path);
        let mut handle = 0;
        // SAFETY: the path is `relative.len()` bytes that outlive the call, and `handle` is where
        // the call writes the file it opened.
        let error = unsafe {
            path_open(
                ROOT,
                0,
                relative.as_ptr(),
                relative.len(),
                open,
                rights,
                0,
                0,
                &raw mut handle,
            )
        };
        check(error)?;
        Ok(Self { handle })
    }

    /// Says the file is to be kept as it is now, as [`std::fs::File::sync_all`] does.
    ///
    /// # Errors
    ///
    /// What the page answers.
    pub fn sync_all(&self) -> io::Result<()> {
        // SAFETY: the handle is this file's.
        check(unsafe { fd_sync(self.handle) })
    }

    /// Its length, as [`std::fs::File::metadata`] gives it.
    ///
    /// # Errors
    ///
    /// What the page answers.
    pub fn metadata(&self) -> io::Result<Metadata> {
        let mut stat = FileStat::default();
        // SAFETY: `stat` is a `filestat` the call writes.
        check(unsafe { fd_filestat_get(self.handle, &raw mut stat) })?;
        if stat.kind != REGULAR_FILE {
            return Err(io::Error::new(io::ErrorKind::InvalidInput, "it is not a file"));
        }
        Ok(Metadata { length: stat.size })
    }

    /// Reads into `buffer` from `at`, as many bytes as there are up to its length, and says how
    /// many: [`std::os::unix::fs::FileExt::read_at`], on the page's disk.
    ///
    /// # Errors
    ///
    /// What the page answers.
    pub fn read_at(&self, buffer: &mut [u8], at: u64) -> io::Result<usize> {
        let buffers = [Buffer { start: buffer.as_mut_ptr(), length: buffer.len() }];
        let mut read = 0;
        // SAFETY: the one buffer is `buffer`, which outlives the call; `read` is where it says how
        // much it wrote into it.
        check(unsafe { fd_pread(self.handle, buffers.as_ptr(), 1, at, &raw mut read) })?;
        Ok(read)
    }
}

impl io::Write for File {
    fn write(&mut self, bytes: &[u8]) -> io::Result<usize> {
        let buffers = [Buffer { start: bytes.as_ptr().cast_mut(), length: bytes.len() }];
        let mut written = 0;
        // SAFETY: the one buffer is `bytes`, which outlives the call and is only read; `written`
        // is where it says how much it took.
        check(unsafe { fd_write(self.handle, buffers.as_ptr(), 1, &raw mut written) })?;
        Ok(written)
    }

    fn flush(&mut self) -> io::Result<()> {
        Ok(())
    }
}

/// Makes a folder on the page's disk and every one it is in, as [`std::fs::create_dir_all`] does.
///
/// # Errors
///
/// What the page answers.
pub fn create_dir_all(path: &Path) -> io::Result<()> {
    let relative = relative(path);
    let mut made = 0;
    for part in relative.split('/') {
        made += part.len();
        if !part.is_empty() {
            let folder = &relative[..made];
            // SAFETY: the path is `folder.len()` bytes that outlive the call.
            let error = unsafe { path_create_directory(ROOT, folder.as_ptr(), folder.len()) };
            if error != EXIST {
                check(error)?;
            }
        }
        made += 1;
    }
    Ok(())
}

/// Moves a file over another on the page's disk, as [`std::fs::rename`] does.
///
/// # Errors
///
/// What the page answers.
pub fn rename(from: &Path, to: &Path) -> io::Result<()> {
    let (from, to) = (relative(from), relative(to));
    // SAFETY: both paths are their lengths in bytes, and outlive the call.
    check(unsafe { path_rename(ROOT, from.as_ptr(), from.len(), ROOT, to.as_ptr(), to.len()) })
}

/// A file on the page's disk, whole, as [`std::fs::read`] reads one.
///
/// # Errors
///
/// What the page answers: [`io::ErrorKind::NotFound`] for a file it does not have.
pub fn read(path: &Path) -> io::Result<Vec<u8>> {
    let file = File::open(path)?;
    let length = usize::try_from(file.metadata()?.len())
        .map_err(|_| io::Error::new(io::ErrorKind::InvalidData, "it is too long to read"))?;
    let mut bytes = vec![0; length];
    let mut done = 0;
    while done < length {
        match file.read_at(&mut bytes[done..], done as u64)? {
            0 => break,
            read => done += read,
        }
    }
    bytes.truncate(done);
    Ok(bytes)
}

/// Fills `bytes` with random ones from the page's `crypto.getRandomValues`, which answers WASI's
/// `random_get` (`dotnet/build/player-web/page/abyss-web.js`).
///
/// # Errors
///
/// What the page answers.
pub fn fill_random(bytes: &mut [u8]) -> io::Result<()> {
    // SAFETY: the buffer is `bytes.len()` bytes, written and not kept past the call.
    check(unsafe { random_get(bytes.as_mut_ptr(), bytes.len()) })
}

/// Deletes a file on the page's disk, as [`std::fs::remove_file`] does.
///
/// # Errors
///
/// What the page answers: [`io::ErrorKind::NotFound`] for a file it does not have.
pub fn remove_file(path: &Path) -> io::Result<()> {
    let relative = relative(path);
    // SAFETY: the path is `relative.len()` bytes that outlive the call.
    check(unsafe { path_unlink_file(ROOT, relative.as_ptr(), relative.len()) })
}

/// A path on the page's disk as WASI opens it, from the root it was given: without its leading
/// slash, its parts joined by `/`.
fn relative(path: &Path) -> String {
    path.to_string_lossy().replace('\\', "/").trim_start_matches('/').to_owned()
}

impl Drop for File {
    fn drop(&mut self) {
        // SAFETY: the handle is this file's, closed once.
        unsafe { fd_close(self.handle) };
    }
}

/// Writes the engine's log to the page's console; see the module's notes.
pub struct Console;

/// A message for the console, sent as it is dropped, which is once its line is written.
pub struct ConsoleLine {
    text: Vec<u8>,
    level: Level,
}

impl<'a> MakeWriter<'a> for Console {
    type Writer = ConsoleLine;

    fn make_writer(&'a self) -> Self::Writer {
        ConsoleLine { text: Vec::new(), level: Level::INFO }
    }

    fn make_writer_for(&'a self, event: &Event<'_>) -> Self::Writer {
        ConsoleLine { text: Vec::new(), level: *event.level() }
    }
}

impl io::Write for ConsoleLine {
    fn write(&mut self, bytes: &[u8]) -> io::Result<usize> {
        self.text.extend_from_slice(bytes);
        Ok(bytes.len())
    }

    fn flush(&mut self) -> io::Result<()> {
        Ok(())
    }
}

impl Drop for ConsoleLine {
    fn drop(&mut self) {
        let text = String::from_utf8_lossy(&self.text);
        let text = text.trim_end();
        if text.is_empty() {
            return;
        }
        match self.level {
            Level::ERROR => console_error(text),
            Level::WARN => console_warn(text),
            _ => console_log(text),
        }
    }
}

/// Whether the page was served over TLS, `https:`, so that it may open only `wss://` WebSockets.
#[must_use]
pub fn page_is_secure() -> bool {
    PAGE_PROTOCOL.with(|protocol| protocol == "https:")
}

#[wasm_bindgen]
extern "C" {
    /// The page's scheme, as its location says: `https:` or `http:`.
    #[wasm_bindgen(thread_local_v2, js_namespace = location, js_name = protocol)]
    static PAGE_PROTOCOL: String;

    #[wasm_bindgen(js_namespace = console, js_name = log)]
    fn console_log(text: &str);
    #[wasm_bindgen(js_namespace = console, js_name = warn)]
    fn console_warn(text: &str);
    #[wasm_bindgen(js_namespace = console, js_name = error)]
    fn console_error(text: &str);
}

/// A WASI error number as an [`io::Error`]: none for zero.
fn check(error: u32) -> io::Result<()> {
    match error {
        0 => Ok(()),
        NOENT => Err(io::Error::new(io::ErrorKind::NotFound, "the page has no such file")),
        EXIST => {
            Err(io::Error::new(io::ErrorKind::AlreadyExists, "the page has one there already"))
        }
        // `errno::BADF`, `errno::INVAL`.
        8 | 28 => Err(io::Error::new(io::ErrorKind::InvalidInput, format!("WASI error {error}"))),
        error => Err(io::Error::other(format!("WASI error {error}"))),
    }
}
