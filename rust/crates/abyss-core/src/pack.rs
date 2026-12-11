//! A game's assets as a built game reads them: `game.abypack`, one file holding every asset the
//! game uses in the engine's own formats, in place of the project's folder.
//!
//! # What an entry is
//!
//! An asset's id and a part number, its kind, and its bytes: an image's KTX2 import, a model's
//! meshes and its prefab's image, a packed material, a compiled shader variant, a scene's image.
//! Its path is stored with it, so a game that asks for `textures/stone.png` finds it in a build as
//! in the editor, and so are the ids of what it needs, so a loader can load those first. Each
//! entry's bytes are compressed with LZ4 where that makes them smaller, stored as is where it does
//! not or for a sound clip, and start on a 64-byte boundary.
//!
//! # Layout
//!
//! Every number little-endian.
//!
//! | At | What |
//! | :-- | :-- |
//! | 0 | `ABYPACK\0`, this layout's version, how many entries, where the entry table starts, where the dependencies start and how many there are, how many names, where the names start, and the pack's identity; 64 bytes |
//! | 64 | The entries' bytes, each on a 64-byte boundary |
//! | | The entry table, sorted by identity and part, 96 bytes an entry: its identity, part, kind, codec and how many dependencies; where its bytes are, how many are stored and how many it holds; sixteen bytes of BLAKE3 of what it holds; its first dependency and its name |
//! | | The dependencies, sixteen bytes each: an identity |
//! | | The names: where each starts in their bytes and how long it is, then the bytes |
//!
//! The table sorted by id finds an entry without reading the pack: a binary search of a few dozen
//! bytes a step. One pack can be mounted over another, a later one's entry for an id winning,
//! which is how a patch or a game's additions ship; see [`Packs`].
//!
//! # What each kind holds
//!
//! - An image: the settings it was imported with, 64 bytes laid out as [`ImportSettings`] (its
//!   color space and sampling, which its KTX2 does not say), then its KTX2.
//! - A model's meshes: its `.abymesh`, named by the model's path; an embedded texture is an image
//!   of its own, named `models/x.gltf#Texture0`.
//! - A material: its `.abymat`, named by its `.mat`'s path.
//! - A game's shader: part 0 is its layout ([`layout_entry`]), named `shaders/x.wgsl`; every other
//!   part a compiled variant, the GPU it was compiled for, its switches and then its SPIR-V
//!   ([`variant_entry`]). No WGSL.
//! - A scene or a prefab: its column image, named by its file's path.
//! - A sound clip: the settings it plays with, 16 bytes laid out as
//!   [`crate::audio::AudioSettings`], then the file's own bytes (WAV, OGG Vorbis, MP3 or FLAC as
//!   given), never compressed, so a streamed clip is read in place ([`audio_entry`]).
//! - A video: its MP4 as it is, never compressed, so its decoder reads it in place, never whole
//!   ([`PackWriter::add_file`], [`Pack::video_window`]).
//! - The build's settings: the game's name, its window, and its scenes, the first of which a built
//!   game opens: `settings/build.json`, as the project keeps it.

use std::sync::Arc;

use crate::import::ImportSettings;
use crate::layout::FieldKind;
use crate::shading::variants::Target;
use crate::shading::{ShaderLayout, ShaderParam};

use std::collections::HashMap;
use std::fs::File;
use std::io::{BufWriter, Seek, SeekFrom, Write};
use std::path::{Path, PathBuf};

use crate::asset::index::FileId;
use crate::error::{AbyssError, AbyssResult};

/// A file as the platform reads one: on the disk, or in a browser one the page fetched (see
/// `crate::web`), which is read the same way, anywhere in it.
#[cfg(not(target_arch = "wasm32"))]
type RawFile = File;
#[cfg(target_arch = "wasm32")]
type RawFile = crate::web::File;

/// What separates an archive's path from the path of a file in it: `game.apk!/assets/game.abypack`,
/// as Android names a library its loader reads out of an APK.
pub const IN_ARCHIVE: &str = "!/";

/// The file a pack is read from: a file of its own, or a pack kept as it is in a zip archive, an
/// Android game's APK among them, named `<archive>!/<path in it>`, read where it lies there.
#[derive(Debug)]
struct PackFile {
    file: RawFile,
    /// Where the pack starts in the file.
    start: u64,
    /// How long it is.
    length: u64,
}

impl PackFile {
    fn open(path: &Path) -> std::io::Result<Self> {
        let named = path.to_string_lossy();
        if let Some((archive, inside)) = named.split_once(IN_ARCHIVE) {
            let file = RawFile::open(Path::new(archive))?;
            let (start, length) = stored_in_zip(&file, inside)?;
            return Ok(Self { file, start, length });
        }
        let file = RawFile::open(path)?;
        let length = file.metadata()?.len();
        Ok(Self { file, start: 0, length })
    }

    /// Reads from `at` in the pack into `buffer`, as many bytes as there are up to its end, and
    /// says how many.
    fn read_at(&self, buffer: &mut [u8], at: u64) -> std::io::Result<usize> {
        let left = self.length.saturating_sub(at);
        let wanted = buffer.len().min(usize::try_from(left).unwrap_or(usize::MAX));
        if wanted == 0 {
            return Ok(0);
        }
        let buffer = &mut buffer[..wanted];
        let at = self.start + at;
        #[cfg(windows)]
        return std::os::windows::fs::FileExt::seek_read(&self.file, buffer, at);
        #[cfg(unix)]
        return std::os::unix::fs::FileExt::read_at(&self.file, buffer, at);
        #[cfg(target_arch = "wasm32")]
        return self.file.read_at(buffer, at);
    }
}

/// Where the file at `inside` lies in the zip archive `file` and how long it is: a file kept as it
/// is, not compressed, which is all a pack in an archive can be read from where it is. An Android
/// game's APK keeps its packs so (`noCompress`). The archive's central directory says where each
/// file is (PKWARE's APPNOTE.TXT, 4.3); a ZIP64 archive, of 4 GB and more, is refused.
fn stored_in_zip(file: &RawFile, inside: &str) -> std::io::Result<(u64, u64)> {
    let refused = |why: String| std::io::Error::new(std::io::ErrorKind::InvalidData, why);
    let length = file.metadata()?.len();
    let read = |at: u64, size: usize| -> std::io::Result<Vec<u8>> {
        let mut bytes = vec![0; size];
        let mut done = 0;
        while done < size {
            #[cfg(windows)]
            let count = std::os::windows::fs::FileExt::seek_read(
                file,
                &mut bytes[done..],
                at + done as u64,
            );
            #[cfg(unix)]
            let count =
                std::os::unix::fs::FileExt::read_at(file, &mut bytes[done..], at + done as u64);
            #[cfg(target_arch = "wasm32")]
            let count = file.read_at(&mut bytes[done..], at + done as u64);
            match count {
                Ok(0) => return Err(refused("the archive is cut short".into())),
                Ok(count) => done += count,
                Err(error) if error.kind() == std::io::ErrorKind::Interrupted => {}
                Err(error) => return Err(error),
            }
        }
        Ok(bytes)
    };
    let u16_at = |bytes: &[u8], at: usize| u16::from_le_bytes([bytes[at], bytes[at + 1]]);
    let u32_at = |bytes: &[u8], at: usize| {
        u32::from_le_bytes([bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]])
    };

    // The end of the central directory: its 22 bytes, and a comment of up to 64 KB after them.
    let tail_length = length.min(22 + 65535);
    let tail = read(length - tail_length, tail_length as usize)?;
    let end = (0..tail.len().saturating_sub(21))
        .rev()
        .find(|&at| u32_at(&tail, at) == 0x0605_4b50)
        .ok_or_else(|| refused("it is no zip archive".into()))?;
    let directory_length = u32_at(&tail, end + 12);
    let directory_at = u32_at(&tail, end + 16);
    if directory_at == u32::MAX || directory_length == u32::MAX {
        return Err(refused("it is a ZIP64 archive, which is not read".into()));
    }
    let directory = read(u64::from(directory_at), directory_length as usize)?;

    let mut at = 0;
    while at + 46 <= directory.len() && u32_at(&directory, at) == 0x0201_4b50 {
        let method = u16_at(&directory, at + 10);
        let compressed = u32_at(&directory, at + 20);
        let name_length = usize::from(u16_at(&directory, at + 28));
        let extra_length = usize::from(u16_at(&directory, at + 30));
        let comment_length = usize::from(u16_at(&directory, at + 32));
        let local_at = u32_at(&directory, at + 42);
        let name = directory.get(at + 46..at + 46 + name_length).unwrap_or_default();
        if name == inside.as_bytes() {
            if method != 0 {
                return Err(refused(format!("{inside} is compressed in the archive")));
            }
            let local = read(u64::from(local_at), 30)?;
            if u32_at(&local, 0) != 0x0403_4b50 {
                return Err(refused(format!("{inside} has no header where it is said to be")));
            }
            let start = u64::from(local_at)
                + 30
                + u64::from(u16_at(&local, 26))
                + u64::from(u16_at(&local, 28));
            if start + u64::from(compressed) > length {
                return Err(refused(format!("{inside} runs past the archive's end")));
            }
            return Ok((start, u64::from(compressed)));
        }
        at += 46 + name_length + extra_length + comment_length;
    }
    Err(std::io::Error::new(std::io::ErrorKind::NotFound, format!("the archive holds no {inside}")))
}

/// What a pack starts with.
pub const MAGIC: [u8; 8] = *b"ABYPACK\0";

/// The layout's version: a pack of any other is refused.
pub const VERSION: u32 = 1;

/// The extension a pack has.
pub const EXTENSION: &str = "abypack";

/// The name the main pack of a built game has, beside its executable.
pub const MAIN: &str = "game.abypack";

/// What a model's description is named after its path in a pack: `models/door.gltf#Description`.
pub const MODEL_DESCRIPTION: &str = "#Description";

const HEADER: usize = 64;
const ENTRY: usize = 96;
const ALIGN: u64 = 64;

/// How many bytes of a file [`PackWriter::add_file`] copies at a time.
const COPY_PIECE: usize = 1 << 20;

/// What an entry holds.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum EntryKind {
    /// An image, as its KTX2 import.
    Image = 1,
    /// A model's meshes, as its `.abymesh` import.
    Mesh = 2,
    /// A material, as an `.abymat`; see [`crate::asset::material_binary`].
    Material = 3,
    /// One compiled variant of a game's shader, SPIR-V.
    Shader = 4,
    /// A scene, as its column image.
    Scene = 5,
    /// A prefab, as the column image of its document.
    Prefab = 6,
    /// The build's settings: its name, its window and its scenes, as the project keeps them.
    Settings = 7,
    /// What the pack holds, by path and identity, and the address and labels of each addressable
    /// asset, as the engine.s C# writes and reads it.
    Catalog = 8,
    /// A model's skins and clips, as its `.abyanim` import; see [`crate::model::animation`].
    Animation = 9,
    /// A sound clip: its settings, then its file's bytes, never compressed, so a clip that is
    /// streamed is read from where it is; see [`audio_entry`].
    Audio = 10,
    /// An animator controller, as [`crate::animation::controller::pack`] writes it.
    Controller = 11,
    /// An image's slices, as its sidecar keeps them: part 1 of the image, named after it with
    /// [`crate::sprite::sheet::PACKED`] after its path.
    SpriteSheet = 12,
    /// A clip file, as [`crate::animation::clip_file::pack`] writes it.
    AnimationClip = 13,
    /// A stylesheet, its CSS as it is: read through Bevy's asset server; see [`reader`].
    StyleSheet = 14,
    /// A model's description, as its import wrote it beside its meshes - its nodes, materials and
    /// textures, JSON - named its path and [`MODEL_DESCRIPTION`]: what a load of one of its own
    /// materials reads, as it reads the cache's.
    ModelDescription = 15,
    /// A data asset declared in a game's or a package's code: its struct's bytes and the field
    /// table they were written by, read by C# (`World.Data`), which maps them by name where the
    /// struct has changed since.
    DataAsset = 16,
    /// What a package worked out of a model's meshes as the editor imported it - a Mesh Collider
    /// 3D's shapes, saved as Jolt saves them - named after the model's path, `#Baked/` and the
    /// package's baker, read by C# (`World.Baked`) and handed to the package as it was written.
    Baked = 17,
    /// A font a stylesheet names, its file as it is: read through Bevy's asset server; see
    /// [`reader`].
    Font = 18,
    /// A file of a package's own kind that a scene's reference names - a baked navmesh - as it is,
    /// read by C# (`World.ReadFile`) and handed to the package as it was written.
    File = 19,
    /// One language's strings of every string table, in the form
    /// [`crate::localization::Strings::read`] reads, named `strings/` and the language's code: read
    /// by C#, which hands them to the game's localization.
    Strings = 20,
    /// A localized asset's file as it is, JSON naming its default and a file for each language with
    /// one of its own, by their paths: read through Bevy's asset server for a font, and by the
    /// engine for an image or a sound; see [`crate::asset::localized`].
    Localized = 21,
    /// A render texture's file as it is, JSON of its size and how it is drawn: what the engine makes
    /// its picture by; see [`crate::render_texture`].
    RenderTexture = 22,
    /// A video: its file's own bytes, never compressed, which the platform's decoder reads from
    /// where they are ([`Pack::video_window`]); see [`crate::video`].
    Video = 23,
    /// Another entry's name, its bytes the name as UTF-8: what a file a package's importer reads is
    /// named by, standing for the first thing its import made, `art/hero.ase` for `art/hero.ase#Idle`.
    /// A pack names it as that entry ([`Pack::named`]); it is read as nothing of its own.
    Alias = 24,
}

impl EntryKind {
    /// The kind a number names, or `None`.
    pub fn from_u32(value: u32) -> Option<Self> {
        Some(match value {
            1 => Self::Image,
            2 => Self::Mesh,
            3 => Self::Material,
            4 => Self::Shader,
            5 => Self::Scene,
            6 => Self::Prefab,
            7 => Self::Settings,
            8 => Self::Catalog,
            9 => Self::Animation,
            10 => Self::Audio,
            11 => Self::Controller,
            12 => Self::SpriteSheet,
            13 => Self::AnimationClip,
            14 => Self::StyleSheet,
            15 => Self::ModelDescription,
            16 => Self::DataAsset,
            17 => Self::Baked,
            18 => Self::Font,
            19 => Self::File,
            20 => Self::Strings,
            21 => Self::Localized,
            22 => Self::RenderTexture,
            23 => Self::Video,
            24 => Self::Alias,
            _ => return None,
        })
    }
}

/// How an entry's bytes are kept.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Codec {
    /// As they are.
    Stored = 0,
    /// LZ4's block format; the entry says how many bytes it holds.
    Lz4 = 1,
}

/// One entry of a pack, as its table describes it.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Entry {
    /// The asset's identity.
    pub id: FileId,
    /// Which of the asset's entries: an image's import is its only one, a model has its meshes and
    /// each texture it carries, a shader each variant.
    pub part: u32,
    /// What it holds.
    pub kind: EntryKind,
    /// How its bytes are kept.
    pub codec: Codec,
    /// Where its bytes start in the pack.
    pub offset: u64,
    /// How many bytes are kept.
    pub stored: u64,
    /// How many bytes it holds, once read.
    pub length: u64,
    /// Sixteen bytes of BLAKE3 of what it holds, which a read checks.
    pub hash: [u8; 16],
    /// Its path, as a game asks for it: `textures/stone.png`, `models/pyramid.gltf#Texture0`.
    pub name: String,
    /// The identities of what it needs, which what loads it loads first.
    pub dependencies: Vec<FileId>,
}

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
    id: [u8; 16],
    entries: Vec<Entry>,
    length: u64,
}

impl PackWriter {
    /// Starts a pack at `path`, which it replaces, with `id` as its identity.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] where the file cannot be made.
    pub fn create(path: &Path, id: [u8; 16]) -> AbyssResult<Self> {
        let mut file = BufWriter::new(File::create(path).map_err(|error| {
            AbyssError::InvalidPack(format!("{} could not be made: {error}", path.display()))
        })?);
        file.write_all(&[0; HEADER]).map_err(Self::failed)?;

        Ok(Self { file, at: HEADER as u64, id, entries: Vec::new(), length: 0 })
    }

    /// Adds an entry: `bytes` under `id` and `part`, compressed where that makes them smaller.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for an identity and part added already, or where the bytes
    /// cannot be written.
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
        self.check_free(id, part, name)?;
        let unread = |error: std::io::Error| {
            AbyssError::InvalidPack(format!("{} could not be read: {error}", path.display()))
        };
        let mut source = File::open(path).map_err(unread)?;

        self.pad()?;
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

    /// Refuses an identity and part added already.
    fn check_free(&self, id: FileId, part: u32, name: &str) -> AbyssResult<()> {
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
        self.check_free(id, part, name)?;

        let compressed = if compress { lz4_flex::block::compress(bytes) } else { Vec::new() };
        let (codec, kept): (Codec, &[u8]) = if compress && compressed.len() < bytes.len() {
            (Codec::Lz4, &compressed)
        } else {
            (Codec::Stored, bytes)
        };

        self.pad()?;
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

    /// Writes the table, the dependencies, the names and the header: the pack is whole.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] where it cannot be written.
    pub fn finish(mut self) -> AbyssResult<PackWritten> {
        self.entries.sort_by_key(|entry| (entry.id.0, entry.part));

        self.pad()?;
        let table = self.at;
        let mut dependencies = 0u32;
        for (at, entry) in self.entries.iter().enumerate() {
            let mut row = [0u8; ENTRY];
            row[0..16].copy_from_slice(&entry.id.0);
            put32(&mut row, 16, entry.part);
            put32(&mut row, 20, entry.kind as u32);
            put32(&mut row, 24, entry.codec as u32);
            put32(&mut row, 28, count(entry.dependencies.len())?);
            put64(&mut row, 32, entry.offset);
            put64(&mut row, 40, entry.stored);
            put64(&mut row, 48, entry.length);
            row[56..72].copy_from_slice(&entry.hash);
            put32(&mut row, 72, dependencies);
            put32(&mut row, 76, count(at)?);
            self.file.write_all(&row).map_err(Self::failed)?;
            dependencies += count(entry.dependencies.len())?;
        }
        self.at += (self.entries.len() * ENTRY) as u64;

        let needed = self.at;
        for entry in &self.entries {
            for dependency in &entry.dependencies {
                self.file.write_all(&dependency.0).map_err(Self::failed)?;
            }
        }
        self.at += u64::from(dependencies) * 16;

        let names = self.at;
        let mut start = 0u32;
        for entry in &self.entries {
            let length = count(entry.name.len())?;
            self.file.write_all(&start.to_le_bytes()).map_err(Self::failed)?;
            self.file.write_all(&length.to_le_bytes()).map_err(Self::failed)?;
            start += length;
        }
        for entry in &self.entries {
            self.file.write_all(entry.name.as_bytes()).map_err(Self::failed)?;
        }
        self.at += (self.entries.len() * 8) as u64 + u64::from(start);

        let mut header = [0u8; HEADER];
        header[0..8].copy_from_slice(&MAGIC);
        put32(&mut header, 8, VERSION);
        put32(&mut header, 12, count(self.entries.len())?);
        put64(&mut header, 16, table);
        put64(&mut header, 24, needed);
        put32(&mut header, 32, dependencies);
        put32(&mut header, 36, count(self.entries.len())?);
        put64(&mut header, 40, names);
        header[48..64].copy_from_slice(&self.id);

        self.file.seek(SeekFrom::Start(0)).map_err(Self::failed)?;
        self.file.write_all(&header).map_err(Self::failed)?;
        self.file.flush().map_err(Self::failed)?;

        Ok(PackWritten { entries: self.entries.len(), length: self.length, stored: self.at })
    }

    /// Zeroes up to the next 64-byte boundary.
    fn pad(&mut self) -> AbyssResult<()> {
        let padding = (ALIGN - self.at % ALIGN) % ALIGN;
        self.file.write_all(&[0; ALIGN as usize][..padding as usize]).map_err(Self::failed)?;
        self.at += padding;
        Ok(())
    }

    fn failed(error: std::io::Error) -> AbyssError {
        AbyssError::InvalidPack(format!("the pack could not be written: {error}"))
    }
}

/// A pack, its table read, its entries read as they are asked for.
pub struct Pack {
    file: PackFile,
    path: PathBuf,
    id: [u8; 16],
    entries: Vec<Entry>,
    named: HashMap<String, usize>,
}

impl std::fmt::Debug for Pack {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("Pack")
            .field("path", &self.path)
            .field("entries", &self.entries.len())
            .finish()
    }
}

impl Pack {
    /// Opens a pack and reads its table, its dependencies and its names; no entry is read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for a file that cannot be read, is not a pack, is of another
    /// version, or says what cannot be.
    pub fn open(path: &Path) -> AbyssResult<Self> {
        let file = PackFile::open(path).map_err(|error| {
            AbyssError::InvalidPack(format!("{} could not be opened: {error}", path.display()))
        })?;
        let length = file.length;

        let mut header = [0u8; HEADER];
        if length < HEADER as u64 {
            return Err(refused(path, "it is shorter than a pack's header"));
        }
        read_at(&file, 0, &mut header).map_err(|error| refused(path, &error))?;

        if header[0..8] != MAGIC {
            return Err(refused(path, "it does not start with ABYPACK"));
        }

        let version = get32(&header, 8);
        if version != VERSION {
            return Err(refused(
                path,
                &format!("it is version {version} and this build reads version {VERSION}"),
            ));
        }

        let entries = get32(&header, 12) as usize;
        let table = get64(&header, 16);
        let needed_at = get64(&header, 24);
        let needed = get32(&header, 32) as usize;
        let names = get32(&header, 36) as usize;
        let names_at = get64(&header, 40);
        let mut id = [0; 16];
        id.copy_from_slice(&header[48..64]);

        if names != entries {
            return Err(refused(path, "it names a different number of entries than it holds"));
        }

        let rows = section(&file, path, length, table, entries * ENTRY)?;
        let identities = section(&file, path, length, needed_at, needed * 16)?;
        let spans = section(&file, path, length, names_at, names * 8)?;
        let heap_at = names_at + (names * 8) as u64;
        let heap_length = (0..names).map(|at| get32(&spans, at * 8 + 4) as usize).sum::<usize>();
        let heap = section(&file, path, length, heap_at, heap_length)?;

        let mut read = Vec::with_capacity(entries);
        for at in 0..entries {
            let row = &rows[at * ENTRY..(at + 1) * ENTRY];
            let mut identity = [0; 16];
            identity.copy_from_slice(&row[0..16]);
            let kind = EntryKind::from_u32(get32(row, 20)).ok_or_else(|| {
                refused(
                    path,
                    &format!(
                        "entry {at} is of kind {}, which this build does not know",
                        get32(row, 20)
                    ),
                )
            })?;
            let codec = match get32(row, 24) {
                0 => Codec::Stored,
                1 => Codec::Lz4,
                other => {
                    return Err(refused(
                        path,
                        &format!("entry {at} is kept as {other}, which this build does not know"),
                    ));
                }
            };

            let offset = get64(row, 32);
            let stored = get64(row, 40);
            if offset.checked_add(stored).is_none_or(|end| end > length) {
                return Err(refused(path, &format!("entry {at}'s bytes are not inside it")));
            }

            let first = get32(row, 72) as usize;
            let dependencies = get32(row, 28) as usize;
            if first + dependencies > needed {
                return Err(refused(
                    path,
                    &format!("entry {at} needs dependencies it does not list"),
                ));
            }

            let name_at = get32(row, 76) as usize;
            if name_at >= names {
                return Err(refused(
                    path,
                    &format!("entry {at} is named by name {name_at} of {names}"),
                ));
            }
            let start = get32(&spans, name_at * 8) as usize;
            let span = get32(&spans, name_at * 8 + 4) as usize;
            let name = heap
                .get(start..start + span)
                .and_then(|bytes| std::str::from_utf8(bytes).ok())
                .ok_or_else(|| {
                    refused(path, &format!("entry {at}'s name is not inside it, or not text"))
                })?;

            let mut hash = [0; 16];
            hash.copy_from_slice(&row[56..72]);

            read.push(Entry {
                id: FileId(identity),
                part: get32(row, 16),
                kind,
                codec,
                offset,
                stored,
                length: get64(row, 48),
                hash,
                name: name.to_owned(),
                dependencies: (first..first + dependencies)
                    .map(|needed| {
                        let mut dependency = [0; 16];
                        dependency.copy_from_slice(&identities[needed * 16..needed * 16 + 16]);
                        FileId(dependency)
                    })
                    .collect(),
            });
        }

        if read.windows(2).any(|pair| (pair[0].id.0, pair[0].part) >= (pair[1].id.0, pair[1].part))
        {
            return Err(refused(path, "its entries are not in order, or one is there twice"));
        }

        let named = read.iter().enumerate().map(|(at, entry)| (entry.name.clone(), at)).collect();
        let mut pack = Self { file, path: path.to_owned(), id, entries: read, named };
        pack.follow_aliases();
        Ok(pack)
    }

    /// Names each [`EntryKind::Alias`] as the entry it stands for, so a load of its name reads that;
    /// one standing for no entry, or for another alias, names nothing.
    fn follow_aliases(&mut self) {
        let aliases: Vec<(String, Option<String>)> = self
            .entries
            .iter()
            .filter(|entry| entry.kind == EntryKind::Alias)
            .map(|entry| {
                let to = self.read(entry).ok().and_then(|bytes| String::from_utf8(bytes).ok());
                (entry.name.clone(), to)
            })
            .collect();
        // Each read against the names as written, so an alias of an alias stands for nothing whatever
        // order they come in.
        let resolved: Vec<(String, Option<usize>)> = aliases
            .into_iter()
            .map(|(alias, to)| {
                let at = to.and_then(|to| self.named.get(&to).copied());
                (alias, at.filter(|&at| self.entries[at].kind != EntryKind::Alias))
            })
            .collect();
        for (alias, at) in resolved {
            match at {
                Some(at) => {
                    self.named.insert(alias, at);
                }
                None => {
                    self.named.remove(&alias);
                }
            }
        }
    }

    /// The pack's identity.
    pub fn id(&self) -> [u8; 16] {
        self.id
    }

    /// Where it was opened from.
    pub fn path(&self) -> &Path {
        &self.path
    }

    /// Every entry, sorted by identity and part.
    pub fn entries(&self) -> &[Entry] {
        &self.entries
    }

    /// The entry for an identity and a part, if the pack holds one.
    pub fn find(&self, id: FileId, part: u32) -> Option<&Entry> {
        self.entries
            .binary_search_by(|entry| (entry.id.0, entry.part).cmp(&(id.0, part)))
            .ok()
            .map(|at| &self.entries[at])
    }

    /// The entry with this path, if the pack holds one.
    pub fn named(&self, name: &str) -> Option<&Entry> {
        self.named.get(name).map(|&at| &self.entries[at])
    }

    /// What an entry holds, read from where it is, made whole and checked against its hash.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] where the bytes cannot be read, cannot be made whole, or are not
    /// what the entry says.
    pub fn read(&self, entry: &Entry) -> AbyssResult<Vec<u8>> {
        let mut kept =
            vec![0; usize::try_from(entry.stored).map_err(|_| self.broken(entry, "is too big"))?];
        read_at(&self.file, entry.offset, &mut kept).map_err(|error| self.broken(entry, &error))?;

        let bytes = match entry.codec {
            Codec::Stored => kept,
            Codec::Lz4 => {
                let length =
                    usize::try_from(entry.length).map_err(|_| self.broken(entry, "is too big"))?;
                lz4_flex::block::decompress(&kept, length).map_err(|error| {
                    self.broken(entry, &format!("could not be made whole: {error}"))
                })?
            }
        };

        if bytes.len() as u64 != entry.length || blake3::hash(&bytes).as_bytes()[..16] != entry.hash
        {
            return Err(self.broken(entry, "is not what the pack says it is"));
        }

        Ok(bytes)
    }

    /// Reads the pack's own bytes from `at` into `buffer`, as many as there are up to its length,
    /// and says how many: an entry kept as it is, read from where it is.
    ///
    /// # Errors
    ///
    /// What reading the file gives.
    pub fn read_stored(&self, at: u64, buffer: &mut [u8]) -> std::io::Result<usize> {
        loop {
            match self.file.read_at(buffer, at) {
                Err(error) if error.kind() == std::io::ErrorKind::Interrupted => {}
                read => return read,
            }
        }
    }

    /// Where a video is in the pack and how long, for one kept as it is, as every video is: what
    /// its decoder reads it from. `None` for an entry that was compressed, or is no video.
    pub fn video_window(&self, entry: &Entry) -> Option<(u64, u64)> {
        (entry.kind == EntryKind::Video && entry.codec == Codec::Stored)
            .then_some((entry.offset, entry.stored))
    }

    /// Where a clip's sound is in the pack and how long, for one kept as it is: what a clip that is
    /// streamed is read from. `None` for an entry that was compressed, or is no clip.
    pub fn audio_window(&self, entry: &Entry) -> Option<(u64, u64)> {
        (entry.kind == EntryKind::Audio
            && entry.codec == Codec::Stored
            && entry.stored >= AUDIO_SETTINGS as u64)
            .then(|| (entry.offset + AUDIO_SETTINGS as u64, entry.stored - AUDIO_SETTINGS as u64))
    }

    fn broken(&self, entry: &Entry, why: &str) -> AbyssError {
        refused(&self.path, &format!("{} {why}", entry.name))
    }
}

/// An entry's bytes in a pack kept as they are, read where they are, a piece at a time: what a
/// streamed clip and a video are read from. Each copy reads from where it is on its own.
#[derive(Clone, Debug)]
pub struct PackWindow {
    pack: Arc<Pack>,
    start: u64,
    length: u64,
    at: u64,
}

impl PackWindow {
    /// The `length` bytes from `start` in `pack`, read from their first.
    pub fn new(pack: Arc<Pack>, start: u64, length: u64) -> Self {
        Self { pack, start, length, at: 0 }
    }

    /// How many bytes it holds.
    pub fn len(&self) -> u64 {
        self.length
    }

    /// Whether it holds none.
    pub fn is_empty(&self) -> bool {
        self.length == 0
    }

    /// The same bytes, read from their first.
    pub fn from_start(&self) -> Self {
        Self { at: 0, ..self.clone() }
    }

    /// The pack they are in.
    pub fn pack(&self) -> &Arc<Pack> {
        &self.pack
    }

    /// The file the pack is read from - the archive it is kept in, for one in an archive - and
    /// where these bytes start in it: what a decoder that opens the file itself, and is given an
    /// offset and a length, reads them from.
    #[cfg(not(target_arch = "wasm32"))]
    pub fn in_file(&self) -> (PathBuf, u64) {
        let named = self.pack.path.to_string_lossy();
        let file = named
            .split_once(IN_ARCHIVE)
            .map_or_else(|| self.pack.path.clone(), |(archive, _)| PathBuf::from(archive));
        (file, self.pack.file.start + self.start)
    }
}

impl std::io::Read for PackWindow {
    fn read(&mut self, buf: &mut [u8]) -> std::io::Result<usize> {
        let left = self.length.saturating_sub(self.at);
        let wanted = buf.len().min(usize::try_from(left).unwrap_or(usize::MAX));
        if wanted == 0 {
            return Ok(0);
        }
        let read = self.pack.read_stored(self.start + self.at, &mut buf[..wanted])?;
        self.at += read as u64;
        Ok(read)
    }
}

impl Seek for PackWindow {
    fn seek(&mut self, to: SeekFrom) -> std::io::Result<u64> {
        let at = match to {
            SeekFrom::Start(at) => i128::from(at),
            SeekFrom::End(by) => i128::from(self.length) + i128::from(by),
            SeekFrom::Current(by) => i128::from(self.at) + i128::from(by),
        };
        if at < 0 {
            return Err(std::io::Error::new(std::io::ErrorKind::InvalidInput, "before the start"));
        }
        self.at = u64::try_from(at).unwrap_or(u64::MAX);
        Ok(self.at)
    }
}

/// Packs mounted one over another, the last mounted answering first: a game's main pack, and over
/// it a patch or what a game adds. Each is shared, so a read on Bevy's IO threads holds the pack it
/// reads from.
#[derive(Debug, Default, Clone)]
pub struct Packs {
    mounted: Vec<Arc<Pack>>,
}

impl Packs {
    /// Mounts a pack over those already mounted.
    pub fn mount(&mut self, pack: Pack) {
        self.mounted.push(Arc::new(pack));
    }

    /// Takes away the pack mounted from `path`, the last mounted if it was mounted twice, and gives
    /// it back; `None` where none was. What it held is found in the others, and the folder, after.
    pub fn unmount(&mut self, path: &Path) -> Option<Arc<Pack>> {
        let at = self.mounted.iter().rposition(|pack| pack.path() == path)?;
        Some(self.mounted.remove(at))
    }

    /// Whether any pack is mounted: a world with none reads the project's folder.
    pub fn is_empty(&self) -> bool {
        self.mounted.is_empty()
    }

    /// The packs, the first mounted first.
    pub fn mounted(&self) -> &[Arc<Pack>] {
        &self.mounted
    }

    /// The entry for an identity and a part, from the last pack mounted that holds one.
    pub fn find(&self, id: FileId, part: u32) -> Option<(&Arc<Pack>, &Entry)> {
        self.mounted.iter().rev().find_map(|pack| pack.find(id, part).map(|entry| (pack, entry)))
    }

    /// The entry with this path, from the last pack mounted that holds one.
    pub fn named(&self, name: &str) -> Option<(&Arc<Pack>, &Entry)> {
        self.mounted.iter().rev().find_map(|pack| pack.named(name).map(|entry| (pack, entry)))
    }

    /// The entry of `kind` with this path, read: what a load of the path finds in the packs.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] where it cannot be read.
    pub fn read(&self, name: &str, kind: EntryKind) -> AbyssResult<Option<Vec<u8>>> {
        match self.named(name) {
            Some((pack, entry)) if entry.kind == kind => pack.read(entry).map(Some),
            _ => Ok(None),
        }
    }

    /// Every part of an asset after part 0, in order, from the last pack mounted that holds its
    /// part 0: a shader's compiled variants.
    pub fn parts_after(&self, id: FileId) -> Vec<(Arc<Pack>, Entry)> {
        let Some((pack, _)) = self.find(id, 0) else {
            return Vec::new();
        };

        pack.entries()
            .iter()
            .filter(|entry| entry.id == id && entry.part > 0)
            .map(|entry| (pack.clone(), entry.clone()))
            .collect()
    }
}

/// How many bytes an image entry's settings take.
pub const IMAGE_SETTINGS: usize = 64;

/// An image's entry: the settings it was imported with, then its KTX2.
pub fn image_entry(settings: ImportSettings, ktx2: &[u8]) -> Vec<u8> {
    let words = [
        settings.axes,
        settings.color,
        settings.filter,
        settings.wrap,
        settings.mipmaps,
        settings.mip_filter,
        settings.max_size,
        settings.aniso,
        settings.texture_type,
        settings.compression,
        settings.scale,
        settings.index_format,
        settings.normals,
        settings.smoothing_angle,
        settings.tangents,
        settings.preserve_hierarchy,
    ];

    let mut bytes = Vec::with_capacity(IMAGE_SETTINGS + ktx2.len());
    for word in words {
        bytes.extend_from_slice(&word.to_le_bytes());
    }
    bytes.extend_from_slice(ktx2);
    bytes
}

/// An image's entry taken apart: the settings it was imported with, and its KTX2.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for one shorter than its settings.
pub fn image_of<'a>(name: &str, bytes: &'a [u8]) -> AbyssResult<(ImportSettings, &'a [u8])> {
    if bytes.len() < IMAGE_SETTINGS {
        return Err(AbyssError::InvalidPack(format!("the image {name} in a pack is cut short")));
    }

    let word = |at: usize| get32(bytes, at * 4);
    let settings = ImportSettings {
        axes: word(0),
        color: word(1),
        filter: word(2),
        wrap: word(3),
        mipmaps: word(4),
        mip_filter: word(5),
        max_size: word(6),
        aniso: word(7),
        texture_type: word(8),
        compression: word(9),
        scale: word(10),
        index_format: word(11),
        normals: word(12),
        smoothing_angle: word(13),
        tangents: word(14),
        preserve_hierarchy: word(15),
        // A model's alone: an image's entry keeps the sixteen it had.
        blend_shapes: 0,
        blend_shape_normals: 0,
        cast_shadows: 0,
        receive_shadows: 0,
        import_cameras: 0,
        // A 3D texture is known by its KTX2, which is more than a slice deep (see
        // `texture::is_volume`): its grid was the import's, and its texels are read as a flat
        // texture's are.
        shape: 0,
        columns: 0,
        rows: 0,
    };

    Ok((settings, &bytes[IMAGE_SETTINGS..]))
}

/// How many bytes a clip's entry starts with: its settings.
pub const AUDIO_SETTINGS: usize = 16;

/// A clip's entry: the settings it is played with, then its file's bytes.
pub fn audio_entry(settings: crate::audio::AudioSettings, sound: &[u8]) -> Vec<u8> {
    let mut bytes = Vec::with_capacity(AUDIO_SETTINGS + sound.len());
    bytes.extend_from_slice(&settings.load_type.to_le_bytes());
    for word in settings.reserved {
        bytes.extend_from_slice(&word.to_le_bytes());
    }
    bytes.extend_from_slice(sound);
    bytes
}

/// What [`audio_entry`] wrote: the settings, and the file's bytes after them.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for an entry too short to hold the settings, naming `name`.
pub fn audio_of<'a>(
    name: &str,
    bytes: &'a [u8],
) -> AbyssResult<(crate::audio::AudioSettings, &'a [u8])> {
    if bytes.len() < AUDIO_SETTINGS {
        return Err(AbyssError::InvalidPack(format!("the clip {name} in a pack is cut short")));
    }
    let word = |at: usize| get32(bytes, at * 4);
    let settings =
        crate::audio::AudioSettings { load_type: word(0), reserved: [word(1), word(2), word(3)] };
    Ok((settings, &bytes[AUDIO_SETTINGS..]))
}

/// A compiled variant's entry: the GPU it was compiled for, how long its switches are, its
/// switches, then its SPIR-V.
///
/// The GPU is kept because a web game's pack holds the variants of WebGPU and of WebGL2, and a
/// draw asks both for the same switches where its pipeline adds none of WebGL2's own, as a UI
/// element's and a sprite's do: yet WebGL2's are compiled with the switches Bevy's renderer gives
/// every shader there (`crate::shading::variants`), and each browser build reads its own.
pub fn variant_entry(target: Target, switches: &str, spirv: &[u8]) -> Vec<u8> {
    let mut bytes = Vec::with_capacity(8 + switches.len() + spirv.len());
    bytes.extend_from_slice(&(target as u32).to_le_bytes());
    bytes.extend_from_slice(&(switches.len() as u32).to_le_bytes());
    bytes.extend_from_slice(switches.as_bytes());
    bytes.extend_from_slice(spirv);
    bytes
}

/// A compiled variant's entry taken apart: the GPU it was compiled for, its switches and its
/// SPIR-V.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for one whose GPU is none the engine compiles for, or whose
/// switches are not inside it, or not text.
pub fn variant_of<'a>(name: &str, bytes: &'a [u8]) -> AbyssResult<(Target, &'a str, &'a [u8])> {
    let broken =
        || AbyssError::InvalidPack(format!("the shader variant {name} in a pack is not one"));
    if bytes.len() < 8 {
        return Err(broken());
    }

    let target = Target::from_u32(get32(bytes, 0)).ok_or_else(broken)?;
    let length = get32(bytes, 4) as usize;
    let switches = bytes.get(8..8 + length).ok_or_else(broken)?;
    let switches = std::str::from_utf8(switches).map_err(|_| broken())?;
    Ok((target, switches, &bytes[8 + length..]))
}

/// A shader's layout as its pack entry holds it: what [`ShaderLayout::to_json`] says, and what
/// each value starts as, which a material made of it begins with.
pub fn layout_entry(layout: &ShaderLayout) -> Vec<u8> {
    serde_json::json!({
        "size": layout.size,
        "draws": layout.kind.name(),
        "prepass": layout.prepass,
        "vertex": layout.vertex,
        "params": layout.params.iter().map(|param| serde_json::json!({
            "name": param.name,
            "offset": param.offset,
            "kind": param.kind as u32,
            "count": param.count,
            "color": param.color,
            "start": param.start,
        })).collect::<Vec<_>>(),
        "textures": layout.textures,
    })
    .to_string()
    .into_bytes()
}

/// A shader's layout read from its pack entry.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for one that does not say a layout.
pub fn layout_of(name: &str, bytes: &[u8]) -> AbyssResult<ShaderLayout> {
    let broken = || AbyssError::InvalidPack(format!("the shader {name} in a pack says no layout"));
    let value: serde_json::Value = serde_json::from_slice(bytes).map_err(|_| broken())?;

    let number =
        |value: &serde_json::Value| value.as_u64().and_then(|value| u32::try_from(value).ok());
    let mut layout = ShaderLayout {
        size: value.get("size").and_then(number).ok_or_else(broken)?,
        // A pack made before shaders drew UI says nothing, and drew meshes.
        kind: value
            .get("draws")
            .and_then(serde_json::Value::as_str)
            .and_then(crate::shading::layout::ShaderKind::named)
            .unwrap_or_default(),
        // And one made before a shader drew its own prepass says nothing, and drew none.
        prepass: value.get("prepass").and_then(serde_json::Value::as_bool).unwrap_or(false),
        // A pack made before a shader had a vertex stage says nothing, and had none.
        vertex: value.get("vertex").and_then(serde_json::Value::as_bool).unwrap_or(false),
        ..Default::default()
    };

    for param in value.get("params").and_then(serde_json::Value::as_array).ok_or_else(broken)? {
        let kind = param
            .get("kind")
            .and_then(number)
            .and_then(FieldKind::from_u32)
            .filter(|kind| *kind != FieldKind::Entity)
            .ok_or_else(broken)?;
        layout.params.push(ShaderParam {
            name: param
                .get("name")
                .and_then(serde_json::Value::as_str)
                .ok_or_else(broken)?
                .to_owned(),
            offset: param.get("offset").and_then(number).ok_or_else(broken)?,
            kind,
            count: param.get("count").and_then(number).ok_or_else(broken)?,
            color: param.get("color").and_then(serde_json::Value::as_bool).ok_or_else(broken)?,
            // A packed game never shows a value, so how an editor would is not kept.
            hdr: false,
            range: None,
            start: param
                .get("start")
                .and_then(serde_json::Value::as_array)
                .ok_or_else(broken)?
                .iter()
                .map(|word| number(word).ok_or_else(broken))
                .collect::<AbyssResult<Vec<u32>>>()?,
        });
    }

    let textures =
        value.get("textures").and_then(serde_json::Value::as_array).ok_or_else(broken)?;
    for (slot, texture) in layout.textures.iter_mut().zip(textures) {
        *slot = texture.as_str().map(str::to_owned);
    }

    Ok(layout)
}

fn refused(path: &Path, why: &str) -> AbyssError {
    AbyssError::InvalidPack(format!("{} is not a pack this build reads: {why}", path.display()))
}

/// Reads `length` bytes at `at`, refusing a section that runs out of the file.
fn section(
    file: &PackFile,
    path: &Path,
    length: u64,
    at: u64,
    size: usize,
) -> AbyssResult<Vec<u8>> {
    if at.checked_add(size as u64).is_none_or(|end| end > length) {
        return Err(refused(path, "a section of it runs past its end"));
    }

    let mut bytes = vec![0; size];
    read_at(file, at, &mut bytes).map_err(|error| refused(path, &error))?;
    Ok(bytes)
}

/// Reads exactly `buffer.len()` bytes at `at`, without moving anything another reader shares.
fn read_at(file: &PackFile, at: u64, buffer: &mut [u8]) -> Result<(), String> {
    let mut done = 0;
    while done < buffer.len() {
        match file.read_at(&mut buffer[done..], at + done as u64) {
            Ok(0) => return Err(format!("it ends at byte {}", at + done as u64)),
            Ok(count) => done += count,
            Err(error) if error.kind() == std::io::ErrorKind::Interrupted => {}
            Err(error) => return Err(error.to_string()),
        }
    }

    Ok(())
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

fn get32(bytes: &[u8], at: usize) -> u32 {
    u32::from_le_bytes(bytes[at..at + 4].try_into().expect("four bytes"))
}

fn get64(bytes: &[u8], at: usize) -> u64 {
    u64::from_le_bytes(bytes[at..at + 8].try_into().expect("eight bytes"))
}

pub mod reader;

#[cfg(test)]
mod loading_tests;
#[cfg(test)]
mod tests;
