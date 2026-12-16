//! Writing a pack, which only the editor does, as it builds a game: a game reads its packs and
//! never writes one, so a game's executable carries neither this nor the Zstd encoder.

use std::fs::File;
use std::io::{BufWriter, Seek, SeekFrom, Write};
use std::path::Path;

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
    /// What compresses with Zstd, kept from entry to entry, as making one takes as long as
    /// compressing a small entry.
    zstd: Option<zstd::bulk::Compressor<'static>>,
    entries: Vec<Entry>,
    length: u64,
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
            Codec::Zstd => Some(zstd::bulk::Compressor::new(ZSTD_LEVEL).map_err(|error| {
                AbyssError::InvalidPack(format!("Zstd could not be set up: {error}"))
            })?),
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

        Ok(Self { file, at: HEADER as u64, codec, zstd, entries: Vec::new(), length: 0 })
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

        let compressed = if compress { self.compressed(name, bytes)? } else { None };
        let (codec, kept): (Codec, &[u8]) = match &compressed {
            Some(compressed) if compressed.len() < bytes.len() => (self.codec, compressed),
            _ => (Codec::Stored, bytes),
        };

        let offset = self.at;
        self.file.write_all(kept).map_err(Self::failed)?;
        self.at += kept.len() as u64;
        self.length += bytes.len() as u64;

        let mut hash = [0; 16];
        hash.copy_from_slice(&blake3::hash(bytes).as_bytes()[..16]);

        self.entries.push(Entry {
            id,
            part,
            kind,
            codec,
            offset,
            stored: kept.len() as u64,
            length: bytes.len() as u64,
            hash,
            name: name.to_owned(),
            dependencies: dependencies.to_vec(),
        });

        Ok(())
    }

    /// `bytes` compressed with the pack's codec; `None` for a pack that compresses nothing.
    fn compressed(&mut self, name: &str, bytes: &[u8]) -> AbyssResult<Option<Vec<u8>>> {
        Ok(match (self.codec, &mut self.zstd) {
            (Codec::Lz4, _) => Some(lz4_flex::block::compress(bytes)),
            (Codec::Zstd, Some(zstd)) => Some(zstd.compress(bytes).map_err(|error| {
                AbyssError::InvalidPack(format!("{name} could not be compressed: {error}"))
            })?),
            _ => None,
        })
    }

    /// Writes the table, the dependencies, the names and the header: the pack is whole.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for more entries, dependencies or names than a pack counts, or
    /// where it cannot be written.
    pub fn finish(mut self) -> AbyssResult<PackWritten> {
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
