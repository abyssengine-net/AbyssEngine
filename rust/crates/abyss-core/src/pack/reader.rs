//! What Bevy's asset server reads through: the packs mounted, then the project's folder.
//!
//! The engine reads most of what a pack holds itself, by its path ([`super::Packs::read`]): an
//! image, a model's meshes, a material. What one of Bevy's own loaders reads - a stylesheet, which
//! bevy_flair reads through the asset server (bevy_flair_css_parser 0.8.1, `src/loader.rs`), and the
//! font its `@font-face` names, which flair asks the server for by its path (bevy_flair_style 0.8.1,
//! `src/builder.rs:652-661`) and bevy_text reads - is read
//! through the server's default source, which Bevy makes a reader of a folder (bevy_asset 0.20.1,
//! `src/io/source.rs:303-323`). So the engine gives that source a reader of its own: an entry a pack
//! mounted holds as the file's own bytes ([`RAW`]) is read from the pack, and anything else from the
//! folder, as it was.

use std::path::Path;
use std::sync::{Arc, RwLock};

use bevy_asset::io::{
    AssetReader, AssetReaderError, AssetSource, AssetSourceBuilder, ErasedAssetReader, PathStream,
    Reader, VecReader,
};
use bevy_ecs::resource::Resource;

use super::{EntryKind, Packs};

/// The kinds of entry a pack holds as the file's own bytes, which a loader of Bevy's reads as it
/// would read the file.
pub const RAW: &[EntryKind] = &[EntryKind::StyleSheet, EntryKind::Font, EntryKind::Localized];

/// The packs mounted, shared with the reader the asset server reads through on its IO threads; the
/// world's [`crate::asset::AssetRegistry`] keeps it as it mounts and takes away.
#[derive(Resource, Clone, Default, Debug)]
pub struct SharedPacks(Arc<RwLock<Packs>>);

impl SharedPacks {
    /// Makes the packs the reader reads from these.
    pub fn set(&self, packs: &Packs) {
        if let Ok(mut held) = self.0.write() {
            *held = packs.clone();
        }
    }

    /// The bytes of the entry a pack holds at `path` as the file's own, read; `None` where none
    /// does.
    fn raw_at(&self, path: &Path) -> Option<crate::AbyssResult<Vec<u8>>> {
        self.raw(&path.to_string_lossy().replace(std::path::MAIN_SEPARATOR, "/"))
    }

    /// The bytes of the entry a pack holds by the name `name` as the file's own, read; `None` where
    /// none does.
    pub(crate) fn raw(&self, name: &str) -> Option<crate::AbyssResult<Vec<u8>>> {
        let packs = self.0.read().ok()?;
        let (pack, entry) = packs.named(name)?;
        RAW.contains(&entry.kind).then(|| pack.read(entry))
    }

    /// The bytes of the entry of `kind` a pack holds by the name `name`, read; `None` where none
    /// does: what the engine's loader of a sheet's images reads (`crate::ui::sheet_image`).
    #[cfg(feature = "ui")]
    pub(crate) fn read(&self, name: &str, kind: EntryKind) -> crate::AbyssResult<Option<Vec<u8>>> {
        match self.0.read() {
            Ok(packs) => packs.read(name, kind),
            Err(_) => Ok(None),
        }
    }
}

/// A reader of the packs mounted, then of the folder `files` reads.
struct PackedReader {
    packs: SharedPacks,
    files: Box<dyn ErasedAssetReader>,
}

impl PackedReader {
    /// The whole of the file at `path`, from a pack mounted or the folder: a stylesheet's.
    #[cfg(feature = "ui")]
    async fn bytes(&self, path: &Path) -> Result<Vec<u8>, AssetReaderError> {
        match self.packs.raw_at(path) {
            Some(Ok(bytes)) => Ok(bytes),
            Some(Err(broken)) => {
                Err(AssetReaderError::Io(Arc::new(std::io::Error::other(broken.to_string()))))
            }
            None => {
                let mut reader = self.files.read(path).await?;
                let mut bytes = Vec::new();
                reader
                    .read_to_end(&mut bytes)
                    .await
                    .map_err(|error| AssetReaderError::Io(Arc::new(error)))?;
                Ok(bytes)
            }
        }
    }
}

impl AssetReader for PackedReader {
    /// A stylesheet is read with its logical properties physical ones, and its right-to-left twin
    /// from the same file (`crate::ui::logical`); its sounds as its own text, as the engine's
    /// loader reads them (`crate::ui::sound`); an image a sheet names as nothing, as the engine's
    /// loader reads it (`crate::ui::sheet_image`); anything else as it is. A game built without
    /// the interface has no stylesheet.
    async fn read<'a>(&'a self, path: &'a Path) -> Result<Box<dyn Reader + 'a>, AssetReaderError> {
        #[cfg(feature = "ui")]
        {
            if crate::ui::sheet_image::reads_as_nothing(path) {
                return Ok(Box::new(VecReader::new(Vec::new())));
            }
            let not_found = |error| match error {
                AssetReaderError::NotFound(_) => AssetReaderError::NotFound(path.to_path_buf()),
                other => other,
            };
            if let Some(sheet) = crate::ui::sound::sheet_of(path) {
                let bytes = self.bytes(&sheet).await.map_err(not_found)?;
                return Ok(Box::new(VecReader::new(bytes)));
            }
            if let Some((file, right_to_left)) = crate::ui::logical::sheet_file(path) {
                let bytes = self.bytes(&file).await.map_err(not_found)?;
                let sheet = file.to_string_lossy().replace('\\', "/");
                return Ok(Box::new(VecReader::new(crate::ui::logical::physical_bytes(
                    bytes,
                    right_to_left,
                    &sheet,
                ))));
            }
        }
        match self.packs.raw_at(path) {
            Some(Ok(bytes)) => Ok(Box::new(VecReader::new(bytes))),
            Some(Err(broken)) => {
                Err(AssetReaderError::Io(Arc::new(std::io::Error::other(broken.to_string()))))
            }
            None => self.files.read(path).await,
        }
    }

    async fn read_meta<'a>(
        &'a self,
        path: &'a Path,
    ) -> Result<Box<dyn Reader + 'a>, AssetReaderError> {
        self.files.read_meta(path).await
    }

    async fn read_directory<'a>(
        &'a self,
        path: &'a Path,
    ) -> Result<Box<PathStream>, AssetReaderError> {
        self.files.read_directory(path).await
    }

    async fn is_directory<'a>(&'a self, path: &'a Path) -> Result<bool, AssetReaderError> {
        self.files.is_directory(path).await
    }
}

/// The asset server's default source: Bevy's own for the folder `root`, read through the packs
/// mounted first.
pub fn source(root: &str, packs: SharedPacks) -> AssetSourceBuilder {
    let mut files = AssetSource::get_default_reader(root.to_owned());
    AssetSourceBuilder::platform_default(root, None)
        .with_reader(move || Box::new(PackedReader { packs: packs.clone(), files: files() }))
}
