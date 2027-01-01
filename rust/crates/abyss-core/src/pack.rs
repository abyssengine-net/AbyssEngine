//! A game's assets as a built game reads them: `game.abypack`, one file holding every asset the
//! game uses in the engine's own formats, in place of the project's folder.
//!
//! # What an entry is
//!
//! An asset's id and a part number, its kind, and its bytes: an image's KTX2 import, a model's
//! meshes and its prefab's image, a packed material, a compiled shader variant, a scene's image.
//! Its path is stored with it, so a game that asks for `textures/stone.png` finds it in a build as
//! in the editor, and so are the ids of what it needs, so a loader can load those first. Each
//! entry's bytes are compressed with the pack's codec where that makes them smaller, and stored as
//! they are where it does not, and for a sound clip or a video, which are read in place.
//!
//! A pack has one codec ([`Codec`]): LZ4, which a phone reads at more than a gigabyte a second, or
//! Zstd, which keeps about half what LZ4 keeps and reads about a tenth as fast. Which one a build
//! writes is the build's choice (`PackBuilder` in the editor's C#).
//!
//! # Layout
//!
//! Every number little-endian; nothing is aligned, and nothing between the parts.
//!
//! | At | What |
//! | :-- | :-- |
//! | 0 | The header, 32 bytes |
//! | 32 | The entries' bytes, one after another |
//! | table | The entry table, sorted by identity and part, 76 bytes an entry |
//! | | The dependencies, sixteen bytes each: an identity, each entry's one after another |
//! | | The names, UTF-8, each entry's one after another |
//!
//! The header:
//!
//! | At | Bytes | What |
//! | :-- | :-- | :-- |
//! | 0 | 8 | `ABYPACK\0` |
//! | 8 | 4 | This layout's version, [`VERSION`] |
//! | 12 | 4 | How many entries the table has |
//! | 16 | 4 | How many dependencies there are |
//! | 20 | 4 | How many bytes the names take |
//! | 24 | 8 | Where the table starts |
//!
//! An entry in the table:
//!
//! | At | Bytes | What |
//! | :-- | :-- | :-- |
//! | 0 | 16 | Its asset's identity |
//! | 16 | 4 | Its part |
//! | 20 | 1 | Its kind, an [`EntryKind`] |
//! | 21 | 1 | How its bytes are kept, a [`Codec`] |
//! | 22 | 2 | How many bytes its name takes |
//! | 24 | 4 | Where its name starts in the names |
//! | 28 | 4 | Its first dependency, counted in the dependencies |
//! | 32 | 4 | How many dependencies it has |
//! | 36 | 8 | Where its bytes start in the pack |
//! | 44 | 8 | How many bytes are kept |
//! | 52 | 8 | How many bytes it holds, once read |
//! | 60 | 16 | The first sixteen bytes of BLAKE3 of what it holds |
//!
//! Opening a pack reads its table, its dependencies and its names whole; an entry's bytes are read
//! as it is asked for, found by a binary search of the table by identity and part, or by its name.
//! One pack can be mounted over another, a later one's entry for an id winning, which is how a
//! patch or a game's additions ship; see [`Packs`].
//!
//! An entry of a kind this build does not know is left out, and one kept by a codec it does not
//! know is refused as it is read: a pack holding either still opens, with all else it holds.
//!
//! # What each kind holds
//!
//! - An image: the settings it is read with, [`IMAGE_SETTINGS`] bytes, a byte each - its color
//!   space, its Texture Type, its filter, its wrap, its anisotropy and its wrap down, numbered as
//!   [`ImportSettings`] numbers them, which its KTX2 does not say - then its KTX2.
//! - A model's meshes: its `.abymesh`, named by the model's path; an embedded texture is an image
//!   of its own, named `models/x.gltf#Textures/Bark`.
//! - A material: its `.abymat`, named by its `.mat`'s path.
//! - A game's shader: part 0 is its layout ([`layout_entry`]), named `shaders/x.wgsl`; every other
//!   part a compiled variant: the GPU it was compiled for, a byte; how many bytes its switches
//!   take, two; its switches, then its SPIR-V ([`variant_of`]). No WGSL.
//! - A scene or a prefab: its column image, named by its file's path.
//! - A sound clip: how it is loaded, a byte numbered as [`crate::audio::AudioLoadType`] numbers
//!   it, then the file's own bytes (WAV, OGG Vorbis, MP3 or FLAC as given), never compressed, so a
//!   streamed clip is read in place ([`audio_of`]).
//! - A video: its MP4 as it is, never compressed, so its decoder reads it in place, never whole
//!   ([`Pack::video_window`]).
//! - The build's settings: the game's name, its window, and its scenes, the first of which a built
//!   game opens: `settings/build.json`, as the project keeps it.

use std::sync::Arc;

use crate::import::ImportSettings;
use crate::layout::FieldKind;
use crate::shading::variants::Target;
use crate::shading::{ShaderLayout, ShaderParam};

use std::collections::HashMap;
#[cfg(not(target_arch = "wasm32"))]
use std::fs::File;
use std::io::{Seek, SeekFrom};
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

/// How many bytes the header takes.
const HEADER: usize = 32;

/// How many bytes an entry takes in the table.
const ROW: usize = 76;

/// What an entry holds, kept in its row as a byte.
#[repr(u8)]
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
    /// streamed is read from where it is; see [`audio_of`].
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

/// How an entry's bytes are kept, and how a pack's are compressed as it is written.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Codec {
    /// As they are; 0.
    Stored,
    /// LZ4's block format, the entry saying how many bytes it holds; 1.
    Lz4,
    /// One Zstandard frame (RFC 8878); 2.
    Zstd,
    /// One this build does not read, by its number: its entry is refused as it is read.
    Unknown(u8),
}

impl Codec {
    /// The codec a row's byte names.
    pub fn from_u8(number: u8) -> Self {
        match number {
            0 => Self::Stored,
            1 => Self::Lz4,
            2 => Self::Zstd,
            other => Self::Unknown(other),
        }
    }

    /// The byte a row keeps it as.
    pub fn number(self) -> u8 {
        match self {
            Self::Stored => 0,
            Self::Lz4 => 1,
            Self::Zstd => 2,
            Self::Unknown(number) => number,
        }
    }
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
    /// Its path, as a game asks for it: `textures/stone.png`, `models/pyramid.gltf#Textures/Tiles`.
    pub name: String,
    /// The identities of what it needs, which what loads it loads first.
    pub dependencies: Vec<FileId>,
}

#[cfg(feature = "editor")]
mod write;
#[cfg(feature = "editor")]
pub use write::*;

/// A pack, its table read, its entries read as they are asked for.
pub struct Pack {
    file: PackFile,
    path: PathBuf,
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

        let entries = get32(&header, 12);
        let needed = get32(&header, 16);
        let names_length = get32(&header, 20);
        let table = get64(&header, 24);

        // The table, the dependencies and the names, one after another to the end: read at once.
        let rows_length = u64::from(entries) * ROW as u64;
        let needed_length = u64::from(needed) * 16;
        let tail = section(
            &file,
            path,
            length,
            table,
            rows_length + needed_length + u64::from(names_length),
        )?;
        let (rows, rest) = tail.split_at(rows_length as usize);
        let (identities, names) = rest.split_at(needed_length as usize);

        let mut read = Vec::with_capacity(entries as usize);
        for (at, row) in rows.as_chunks::<ROW>().0.iter().enumerate() {
            let Some(kind) = EntryKind::from_u32(u32::from(row[20])) else {
                continue;
            };
            let codec = Codec::from_u8(row[21]);

            let offset = get64(row, 36);
            let stored = get64(row, 44);
            if offset.checked_add(stored).is_none_or(|end| end > table) {
                return Err(refused(path, &format!("entry {at}'s bytes are not inside it")));
            }

            let first = get32(row, 28);
            let dependencies = get32(row, 32);
            if first.checked_add(dependencies).is_none_or(|end| end > needed) {
                return Err(refused(
                    path,
                    &format!("entry {at} needs dependencies it does not list"),
                ));
            }

            let start = get32(row, 24) as usize;
            let name = names
                .get(start..start + usize::from(get16(row, 22)))
                .and_then(|bytes| std::str::from_utf8(bytes).ok())
                .ok_or_else(|| {
                    refused(path, &format!("entry {at}'s name is not inside it, or not text"))
                })?;

            let mut identity = [0; 16];
            identity.copy_from_slice(&row[0..16]);
            let mut hash = [0; 16];
            hash.copy_from_slice(&row[60..76]);

            read.push(Entry {
                id: FileId(identity),
                part: get32(row, 16),
                kind,
                codec,
                offset,
                stored,
                length: get64(row, 52),
                hash,
                name: name.to_owned(),
                dependencies: identities
                    [first as usize * 16..(first as usize + dependencies as usize) * 16]
                    .as_chunks::<16>()
                    .0
                    .iter()
                    .map(|dependency| FileId(*dependency))
                    .collect(),
            });
        }

        if read.windows(2).any(|pair| (pair[0].id.0, pair[0].part) >= (pair[1].id.0, pair[1].part))
        {
            return Err(refused(path, "its entries are not in order, or one is there twice"));
        }

        let named = read.iter().enumerate().map(|(at, entry)| (entry.name.clone(), at)).collect();
        let mut pack = Self { file, path: path.to_owned(), entries: read, named };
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

        let length = usize::try_from(entry.length).map_err(|_| self.broken(entry, "is too big"))?;
        let whole = |error: &dyn std::fmt::Display| {
            self.broken(entry, &format!("could not be made whole: {error}"))
        };
        let bytes = match entry.codec {
            Codec::Stored => kept,
            Codec::Lz4 => {
                lz4_flex::block::decompress(&kept, length).map_err(|error| whole(&error))?
            }
            Codec::Zstd => {
                let decoder = ruzstd::decoding::StreamingDecoder::new(kept.as_slice())
                    .map_err(|error| whole(&error))?;
                // No more than a byte past what it says it holds: enough to tell it holds more, so
                // a frame made to grow without end stops there.
                let mut bytes = Vec::with_capacity(length);
                std::io::Read::read_to_end(
                    &mut std::io::Read::take(decoder, entry.length + 1),
                    &mut bytes,
                )
                .map_err(|error| whole(&error))?;
                bytes
            }
            Codec::Unknown(number) => {
                return Err(self.broken(
                    entry,
                    &format!("is kept as codec {number}, which this build does not read"),
                ));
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

/// How many bytes an image entry's settings take: a byte each of its color space, its Texture
/// Type, its filter, its wrap, its anisotropy and its wrap down, what reading its KTX2 needs that
/// the KTX2 does not say.
pub const IMAGE_SETTINGS: usize = 6;

/// An image's entry taken apart: the settings it is read with, and its KTX2.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for one shorter than its settings.
pub fn image_of<'a>(name: &str, bytes: &'a [u8]) -> AbyssResult<(ImportSettings, &'a [u8])> {
    if bytes.len() < IMAGE_SETTINGS {
        return Err(AbyssError::InvalidPack(format!("the image {name} in a pack is cut short")));
    }

    let settings = ImportSettings {
        color: u32::from(bytes[0]),
        texture_type: u32::from(bytes[1]),
        filter: u32::from(bytes[2]),
        wrap: u32::from(bytes[3]),
        aniso: u32::from(bytes[4]),
        wrap_v: u32::from(bytes[5]),
        // The rest shaped the KTX2 as it was imported - its size, its mipmaps, its format - and is
        // in it now. A 3D texture is known by its KTX2 too, which is more than a slice deep (see
        // `texture::is_volume`), its texels read as a flat texture's are.
        ..ImportSettings::NOTHING_SAID
    };

    Ok((settings, &bytes[IMAGE_SETTINGS..]))
}

/// How many bytes a clip's entry starts with: how it is loaded, an
/// [`AudioLoadType`](crate::audio::AudioLoadType)'s number.
pub const AUDIO_SETTINGS: usize = 1;

/// A clip's entry taken apart: the settings it is played with, and the file's bytes after them.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for an entry too short to hold the settings, naming `name`.
pub fn audio_of<'a>(
    name: &str,
    bytes: &'a [u8],
) -> AbyssResult<(crate::audio::AudioSettings, &'a [u8])> {
    let Some(&load_type) = bytes.first() else {
        return Err(AbyssError::InvalidPack(format!("the clip {name} in a pack is cut short")));
    };
    let settings = crate::audio::AudioSettings {
        load_type: u32::from(load_type),
        ..crate::audio::AudioSettings::DEFAULT
    };
    Ok((settings, &bytes[AUDIO_SETTINGS..]))
}

/// A compiled variant's entry taken apart: the GPU it was compiled for, its switches and its
/// SPIR-V.
///
/// The GPU is kept because a web game's pack holds the variants of WebGPU and of WebGL2, and a
/// draw asks both for the same switches where its pipeline adds none of WebGL2's own, as a UI
/// element's and a sprite's do: yet WebGL2's are compiled with the switches Bevy's renderer gives
/// every shader there (`crate::shading::variants`), and each browser build reads its own.
///
/// # Errors
///
/// [`AbyssError::InvalidPack`] for one whose GPU is none the engine compiles for, or whose
/// switches are not inside it, or not text.
pub fn variant_of<'a>(name: &str, bytes: &'a [u8]) -> AbyssResult<(Target, &'a str, &'a [u8])> {
    let broken =
        || AbyssError::InvalidPack(format!("the shader variant {name} in a pack is not one"));
    if bytes.len() < 3 {
        return Err(broken());
    }

    let target = Target::from_u32(u32::from(bytes[0])).ok_or_else(broken)?;
    let end = 3 + usize::from(get16(bytes, 1));
    let switches = bytes.get(3..end).ok_or_else(broken)?;
    let switches = std::str::from_utf8(switches).map_err(|_| broken())?;
    Ok((target, switches, &bytes[end..]))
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

/// Reads `size` bytes at `at` of the `length` the pack has, refusing a section that runs out of it.
fn section(file: &PackFile, path: &Path, length: u64, at: u64, size: u64) -> AbyssResult<Vec<u8>> {
    let size = at
        .checked_add(size)
        .filter(|&end| end <= length)
        .and_then(|_| usize::try_from(size).ok())
        .ok_or_else(|| refused(path, "a section of it runs past its end"))?;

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

fn get16(bytes: &[u8], at: usize) -> u16 {
    u16::from_le_bytes([bytes[at], bytes[at + 1]])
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
