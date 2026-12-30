//! Writing a pack, which only the editor does, as it builds a game: a game reads its packs and
//! never writes one, so a game's executable carries neither this nor the Zstd encoder.

use std::collections::BTreeMap;
use std::fs::File;
use std::io::{BufWriter, Seek, SeekFrom, Write};
use std::path::Path;
use std::sync::{Arc, Mutex, mpsc};
use std::thread::JoinHandle;

use super::{Codec, Entry, EntryKind, HEADER, MAGIC, ROW, VERSION};
use crate::asset::index::FileId;
use crate::error::{AbyssError, AbyssResult};
use crate::import::ImportSettings;
use crate::shading::variants::Target;

/// How many bytes of a file [`PackWriter::add_file`] copies at a time.
pub(super) const COPY_PIECE: usize = 1 << 20;

/// The level a pack's entries are compressed at with Zstd: the highest of its regular levels, the
/// slowest to write, which a build does once, and read about as fast as any, which a game does each
/// time it loads. The levels above it ask a reader for more memory.
const ZSTD_LEVEL: i32 = 19;

/// The most threads a pack is compressed on with Zstd. At [`ZSTD_LEVEL`] one compresses about five
/// megabytes a second, and holds tables of up to about 85 MB while it compresses an entry of
/// several megabytes, so more would cost the editor more memory than a build gains.
const ZSTD_THREADS: usize = 8;

/// How many bytes of entries added may wait to be compressed and written: enough to keep every
/// thread busy on a pack of large images, few enough that a pack of any size is never held whole.
const WAITING: usize = 256 << 20;

/// What writing a pack made.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct PackWritten {
    /// How many entries it holds.
    pub entries: usize,
    /// How many bytes the entries hold.
    pub length: u64,
    /// How many bytes the pack is.
    pub stored: u64,
}

/// Writes a pack an entry at a time; nothing is a pack until [`PackWriter::finish`].
pub struct PackWriter {
    file: BufWriter<File>,
    at: u64,
    codec: Codec,
    /// The threads compressing a pack written with Zstd; none for another codec.
    zstd: Option<Compressing>,
    /// Each entry's row, in the order added: an entry handed to [`Compressing`] has its offset,
    /// stored length, codec and hash once it is written.
    entries: Vec<Entry>,
    length: u64,
    /// How many bytes of entries may wait to be written: [`WAITING`], or what a test asks.
    most_waiting: usize,
}

/// Entries being compressed with Zstd on threads of their own. What they give back is written in
/// the order it was added, so a pack's bytes are the same however the work was shared out: an
/// add-on's file name is the hash of its bytes.
struct Compressing {
    /// Where entries are sent; dropped, it ends the threads once they finish what they have.
    jobs: Option<mpsc::Sender<Job>>,
    done: mpsc::Receiver<Done>,
    threads: Vec<JoinHandle<()>>,
    /// Entries compressed before one added ahead of them, by turn.
    early: BTreeMap<usize, Done>,
    /// The turn of the next entry to write.
    next: usize,
    /// The turn the next entry added takes.
    added: usize,
    /// How many bytes of entries added are not written yet.
    waiting: usize,
}

/// An entry to compress, unless it is to be kept as it is: its bytes, and which row is its.
struct Job {
    turn: usize,
    row: usize,
    bytes: Vec<u8>,
    compress: bool,
}

/// An entry a thread is done with: its bytes, their hash, and what Zstd made of them, none where
/// it was not asked to, or why it could not.
struct Done {
    turn: usize,
    row: usize,
    bytes: Vec<u8>,
    hash: [u8; 16],
    compressed: Result<Option<Vec<u8>>, String>,
}

impl Compressing {
    fn start() -> AbyssResult<Self> {
        let count = std::thread::available_parallelism()
            .map_or(1, std::num::NonZero::get)
            .min(ZSTD_THREADS);
        let (jobs, taken) = mpsc::channel::<Job>();
        let taken = Arc::new(Mutex::new(taken));
        let (give, done) = mpsc::channel();
        let mut threads = Vec::with_capacity(count);
        for _ in 0..count {
            let taken = Arc::clone(&taken);
            let give = give.clone();
            let thread = std::thread::Builder::new()
                .name("abyss-pack-zstd".into())
                .spawn(move || compress_jobs(&taken, &give))
                .map_err(|error| {
                    AbyssError::InvalidPack(format!("Zstd could not be set up: {error}"))
                })?;
            threads.push(thread);
        }

        Ok(Self {
            jobs: Some(jobs),
            done,
            threads,
            early: BTreeMap::new(),
            next: 0,
            added: 0,
            waiting: 0,
        })
    }
}

impl Drop for Compressing {
    fn drop(&mut self) {
        self.jobs = None;
        for thread in self.threads.drain(..) {
            let _ = thread.join();
        }
    }
}

/// A thread's work: each job taken compressed with a Zstd context of its own, kept from entry to
/// entry, as making one takes as long as compressing a small entry, until the writer sends no more.
fn compress_jobs(taken: &Mutex<mpsc::Receiver<Job>>, give: &mpsc::Sender<Done>) {
    let mut compressor = zstd::bulk::Compressor::new(ZSTD_LEVEL);
    loop {
        // The lock is held to take a job, not to do it.
        let job = match taken.lock() {
            Ok(taken) => taken.recv(),
            Err(_) => return,
        };
        let Ok(job) = job else {
            return;
        };

        let hash = hash_of(&job.bytes);
        let compressed = if job.compress {
            match &mut compressor {
                Ok(compressor) => {
                    // A panic would leave the writer waiting for this entry's turn.
                    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
                        compressor.compress(&job.bytes)
                    }))
                    .map_err(|_| "Zstd panicked".to_owned())
                    .and_then(|compressed| compressed.map_err(|error| error.to_string()))
                    .map(Some)
                }
                Err(error) => Err(format!("Zstd could not be set up: {error}")),
            }
        } else {
            Ok(None)
        };

        let done = Done { turn: job.turn, row: job.row, bytes: job.bytes, hash, compressed };
        if give.send(done).is_err() {
            return;
        }
    }
}

/// The first 16 bytes of the BLAKE3 hash of what an entry holds, as its row keeps it.
fn hash_of(bytes: &[u8]) -> [u8; 16] {
    let mut hash = [0; 16];
    hash.copy_from_slice(&blake3::hash(bytes).as_bytes()[..16]);
    hash
}

impl PackWriter {
    /// Starts a pack at `path`, which it replaces, its entries compressed with `codec` where that
    /// makes them smaller: [`Codec::Lz4`], [`Codec::Zstd`], or [`Codec::Stored`] for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for a codec no pack is written with, or where the file cannot
    /// be made.
    pub fn create(path: &Path, codec: Codec) -> AbyssResult<Self> {
        let zstd = match codec {
            Codec::Stored | Codec::Lz4 => None,
            Codec::Zstd => Some(Compressing::start()?),
            Codec::Unknown(number) => {
                return Err(AbyssError::InvalidPack(format!(
                    "{number} is no codec a pack is written with"
                )));
            }
        };

        let mut file = BufWriter::new(File::create(path).map_err(|error| {
            AbyssError::InvalidPack(format!("{} could not be made: {error}", path.display()))
        })?);
        file.write_all(&[0; HEADER]).map_err(Self::failed)?;

        Ok(Self {
            file,
            at: HEADER as u64,
            codec,
            zstd,
            entries: Vec::new(),
            length: 0,
            most_waiting: WAITING,
        })
    }

    /// Adds an entry: `bytes` under `id` and `part`, compressed where that makes them smaller.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for an identity and part added already, a name longer than a
    /// pack keeps, or where the bytes cannot be compressed or written.
    pub fn add(
        &mut self,
        id: FileId,
        part: u32,
        kind: EntryKind,
        name: &str,
        bytes: &[u8],
        dependencies: &[FileId],
    ) -> AbyssResult<()> {
        self.put(id, part, kind, name, bytes, dependencies, true)
    }

    /// Adds an entry as [`add`](Self::add) does, but kept as it is, never compressed: what is read
    /// from where it is, a clip that is streamed.
    ///
    /// # Errors
    ///
    /// As [`add`](Self::add).
    pub fn add_stored(
        &mut self,
        id: FileId,
        part: u32,
        kind: EntryKind,
        name: &str,
        bytes: &[u8],
        dependencies: &[FileId],
    ) -> AbyssResult<()> {
        self.put(id, part, kind, name, bytes, dependencies, false)
    }

    /// Adds the file at `path` as an entry kept as it is, as [`add_stored`](Self::add_stored)
    /// does, copied a piece at a time, so a file of any size is never held whole: a video, which
    /// its decoder reads from where it is.
    ///
    /// # Errors
    ///
    /// As [`add`](Self::add), and [`AbyssError::InvalidPack`] where the file cannot be read.
    pub fn add_file(
        &mut self,
        id: FileId,
        part: u32,
        kind: EntryKind,
        name: &str,
        path: &Path,
        dependencies: &[FileId],
    ) -> AbyssResult<()> {
        self.check(id, part, name)?;
        let unread = |error: std::io::Error| {
            AbyssError::InvalidPack(format!("{} could not be read: {error}", path.display()))
        };
        let mut source = File::open(path).map_err(unread)?;

        // Streamed straight into the pack, so after everything added before it.
        self.write_waiting()?;
        let offset = self.at;
        let mut hasher = blake3::Hasher::new();
        let mut piece = vec![0; COPY_PIECE];
        let mut length = 0u64;
        loop {
            let read = match std::io::Read::read(&mut source, &mut piece) {
                Ok(0) => break,
                Ok(read) => read,
                Err(error) if error.kind() == std::io::ErrorKind::Interrupted => continue,
                Err(error) => return Err(unread(error)),
            };
            hasher.update(&piece[..read]);
            self.file.write_all(&piece[..read]).map_err(Self::failed)?;
            length += read as u64;
        }
        self.at += length;
        self.length += length;

        let mut hash = [0; 16];
        hash.copy_from_slice(&hasher.finalize().as_bytes()[..16]);
        self.entries.push(Entry {
            id,
            part,
            kind,
            codec: Codec::Stored,
            offset,
            stored: length,
            length,
            hash,
            name: name.to_owned(),
            dependencies: dependencies.to_vec(),
        });
        Ok(())
    }

    /// Refuses an identity and part added already, and a name longer than a row says.
    fn check(&self, id: FileId, part: u32, name: &str) -> AbyssResult<()> {
        if name.len() > usize::from(u16::MAX) {
            return Err(AbyssError::InvalidPack(format!(
                "{name} is longer than a pack names an entry: {} bytes of {}",
                name.len(),
                u16::MAX
            )));
        }
        if self.entries.iter().any(|entry| entry.id == id && entry.part == part) {
            return Err(AbyssError::InvalidPack(format!(
                "{name} is part {part} of an asset that has one already"
            )));
        }
        Ok(())
    }

    #[allow(clippy::too_many_arguments)]
    fn put(
        &mut self,
        id: FileId,
        part: u32,
        kind: EntryKind,
        name: &str,
        bytes: &[u8],
        dependencies: &[FileId],
        compress: bool,
    ) -> AbyssResult<()> {
        self.check(id, part, name)?;

        let row = self.entries.len();
        self.entries.push(Entry {
            id,
            part,
            kind,
            codec: Codec::Stored,
            offset: 0,
            stored: 0,
            length: bytes.len() as u64,
            hash: [0; 16],
            name: name.to_owned(),
            dependencies: dependencies.to_vec(),
        });
        self.length += bytes.len() as u64;

        if self.zstd.is_some() {
            // Even an entry kept as it is waits its turn, so it is written after those before it.
            return self.send(row, bytes.to_vec(), compress);
        }

        let compressed =
            (compress && self.codec == Codec::Lz4).then(|| lz4_flex::block::compress(bytes));
        self.place(row, bytes, compressed, hash_of(bytes))
    }

    /// Lets at most `bytes` of entries wait to be compressed and written, for a test to see the
    /// writer wait for room.
    #[cfg(test)]
    pub(super) fn wait_at_most(&mut self, bytes: usize) {
        self.most_waiting = bytes;
    }

    /// Hands an entry to the threads, once what waits leaves room for it, and writes what they
    /// have finished in its turn.
    fn send(&mut self, row: usize, bytes: Vec<u8>, compress: bool) -> AbyssResult<()> {
        while self
            .zstd
            .as_ref()
            .is_some_and(|zstd| zstd.waiting > 0 && zstd.waiting + bytes.len() > self.most_waiting)
        {
            self.write_next()?;
        }

        let Some(zstd) = &mut self.zstd else {
            return Err(stopped());
        };
        zstd.waiting += bytes.len();
        let turn = zstd.added;
        zstd.added += 1;
        let job = Job { turn, row, bytes, compress };
        zstd.jobs.as_ref().ok_or_else(stopped)?.send(job).map_err(|_| stopped())?;

        while let Ok(done) = zstd.done.try_recv() {
            zstd.early.insert(done.turn, done);
        }
        while self.zstd.as_ref().is_some_and(|zstd| zstd.early.contains_key(&zstd.next)) {
            self.write_next()?;
        }
        Ok(())
    }

    /// Writes the entry whose turn is next, waiting for a thread to finish it; nothing where no
    /// entry waits.
    fn write_next(&mut self) -> AbyssResult<()> {
        let Some(zstd) = &mut self.zstd else {
            return Ok(());
        };
        if zstd.next == zstd.added {
            return Ok(());
        }
        let done = loop {
            if let Some(done) = zstd.early.remove(&zstd.next) {
                break done;
            }
            let done = zstd.done.recv().map_err(|_| stopped())?;
            zstd.early.insert(done.turn, done);
        };
        zstd.next += 1;
        zstd.waiting -= done.bytes.len();

        let compressed = done.compressed.map_err(|error| {
            AbyssError::InvalidPack(format!(
                "{} could not be compressed: {error}",
                self.entries[done.row].name
            ))
        })?;
        self.place(done.row, &done.bytes, compressed, done.hash)
    }

    /// Writes every entry handed to the threads.
    fn write_waiting(&mut self) -> AbyssResult<()> {
        while self.zstd.as_ref().is_some_and(|zstd| zstd.next < zstd.added) {
            self.write_next()?;
        }
        Ok(())
    }

    /// Writes an entry's bytes where the pack is, compressed where that made them smaller, and
    /// says in its row where they are.
    fn place(
        &mut self,
        row: usize,
        bytes: &[u8],
        compressed: Option<Vec<u8>>,
        hash: [u8; 16],
    ) -> AbyssResult<()> {
        let (codec, kept): (Codec, &[u8]) = match &compressed {
            Some(compressed) if compressed.len() < bytes.len() => (self.codec, compressed),
            _ => (Codec::Stored, bytes),
        };

        let offset = self.at;
        self.file.write_all(kept).map_err(Self::failed)?;
        self.at += kept.len() as u64;

        let entry = &mut self.entries[row];
        entry.codec = codec;
        entry.offset = offset;
        entry.stored = kept.len() as u64;
        entry.hash = hash;
        Ok(())
    }

    /// Writes the table, the dependencies, the names and the header: the pack is whole.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for more entries, dependencies or names than a pack counts, or
    /// where it cannot be written.
    pub fn finish(mut self) -> AbyssResult<PackWritten> {
        self.write_waiting()?;
        self.zstd = None;
        self.entries.sort_by_key(|entry| (entry.id.0, entry.part));

        let table = self.at;
        let mut dependencies = 0u32;
        let mut names = 0u32;
        for entry in &self.entries {
            // Under 65536 bytes, as `check` saw.
            let name_length = entry.name.len() as u16;
            let needs = count(entry.dependencies.len())?;

            let mut row = [0u8; ROW];
            row[0..16].copy_from_slice(&entry.id.0);
            put32(&mut row, 16, entry.part);
            row[20] = entry.kind as u8;
            row[21] = entry.codec.number();
            row[22..24].copy_from_slice(&name_length.to_le_bytes());
            put32(&mut row, 24, names);
            put32(&mut row, 28, dependencies);
            put32(&mut row, 32, needs);
            put64(&mut row, 36, entry.offset);
            put64(&mut row, 44, entry.stored);
            put64(&mut row, 52, entry.length);
            row[60..76].copy_from_slice(&entry.hash);
            self.file.write_all(&row).map_err(Self::failed)?;

            dependencies = dependencies.checked_add(needs).ok_or_else(too_many)?;
            names = names.checked_add(u32::from(name_length)).ok_or_else(too_many)?;
        }

        for dependency in self.entries.iter().flat_map(|entry| &entry.dependencies) {
            self.file.write_all(&dependency.0).map_err(Self::failed)?;
        }
        for entry in &self.entries {
            self.file.write_all(entry.name.as_bytes()).map_err(Self::failed)?;
        }
        self.at += (self.entries.len() * ROW) as u64 + u64::from(dependencies) * 16;
        self.at += u64::from(names);

        let mut header = [0u8; HEADER];
        header[0..8].copy_from_slice(&MAGIC);
        put32(&mut header, 8, VERSION);
        put32(&mut header, 12, count(self.entries.len())?);
        put32(&mut header, 16, dependencies);
        put32(&mut header, 20, names);
        put64(&mut header, 24, table);

        self.file.seek(SeekFrom::Start(0)).map_err(Self::failed)?;
        self.file.write_all(&header).map_err(Self::failed)?;
        self.file.flush().map_err(Self::failed)?;

        Ok(PackWritten { entries: self.entries.len(), length: self.length, stored: self.at })
    }

    fn failed(error: std::io::Error) -> AbyssError {
        AbyssError::InvalidPack(format!("the pack could not be written: {error}"))
    }
}

/// An image's entry: the settings it is read with, a byte each, then its KTX2; see
/// [`image_of`](super::image_of).
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for a setting past what a byte holds, which no image has.
pub fn image_entry(settings: ImportSettings, ktx2: &[u8]) -> AbyssResult<Vec<u8>> {
    let mut bytes = Vec::with_capacity(super::IMAGE_SETTINGS + ktx2.len());
    for (setting, value) in [
        ("color", settings.color),
        ("texture type", settings.texture_type),
        ("filter", settings.filter),
        ("wrap", settings.wrap),
        ("anisotropy", settings.aniso),
        ("wrap V", settings.wrap_v),
    ] {
        bytes
            .push(u8::try_from(value).map_err(|_| {
                AbyssError::InvalidPack(format!("{value} is no image's {setting}"))
            })?);
    }
    bytes.extend_from_slice(ktx2);
    Ok(bytes)
}

/// A clip's entry: how it is loaded, then its file's bytes; see [`audio_of`](super::audio_of).
///
/// # Errors
///
/// [`AbyssError::InvalidAudio`] for a load type the engine does not have.
pub fn audio_entry(settings: crate::audio::AudioSettings, sound: &[u8]) -> AbyssResult<Vec<u8>> {
    let load_type = settings.load_type()? as u8;
    let mut bytes = Vec::with_capacity(super::AUDIO_SETTINGS + sound.len());
    bytes.push(load_type);
    bytes.extend_from_slice(sound);
    Ok(bytes)
}

/// A compiled variant's entry: the GPU it was compiled for, how many bytes its switches take, its
/// switches, then its SPIR-V; see [`variant_of`](super::variant_of).
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for switches longer than an entry says, 65535 bytes.
pub fn variant_entry(target: Target, switches: &str, spirv: &[u8]) -> AbyssResult<Vec<u8>> {
    let length = u16::try_from(switches.len()).map_err(|_| {
        AbyssError::InvalidPack(format!(
            "a variant's switches are {} bytes, more than {} a pack keeps",
            switches.len(),
            u16::MAX
        ))
    })?;
    let mut bytes = Vec::with_capacity(3 + switches.len() + spirv.len());
    bytes.push(target as u8);
    bytes.extend_from_slice(&length.to_le_bytes());
    bytes.extend_from_slice(switches.as_bytes());
    bytes.extend_from_slice(spirv);
    Ok(bytes)
}

fn stopped() -> AbyssError {
    AbyssError::InvalidPack("the threads compressing the pack stopped".to_owned())
}

fn too_many() -> AbyssError {
    AbyssError::InvalidPack("the pack names more than it can count".to_owned())
}

fn count(value: usize) -> AbyssResult<u32> {
    u32::try_from(value)
        .map_err(|_| AbyssError::InvalidPack(format!("{value} is more than a pack holds")))
}

fn put32(bytes: &mut [u8], at: usize, value: u32) {
    bytes[at..at + 4].copy_from_slice(&value.to_le_bytes());
}

fn put64(bytes: &mut [u8], at: usize, value: u64) {
    bytes[at..at + 8].copy_from_slice(&value.to_le_bytes());
}
