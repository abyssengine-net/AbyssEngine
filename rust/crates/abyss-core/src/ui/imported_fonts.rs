//! Fonts imported from files of a kind a package's importer reads, a bitmap font's `.fnt`: named by
//! a sheet's `@font-face` by the file's own path, and read as the font its import made.
//!
//! # Which loader reads it
//!
//! bevy_flair asks the asset server for a font by its path (bevy_flair_style 0.9.0,
//! `src/asset_loader.rs:92-111`), and the server picks the loader by the font's type where one
//! loader reads it, and else by the path's extension (bevy_asset 0.20.1,
//! `src/server/loaders.rs:153-238`). A font has two already, Bevy's of `.ttf` and `.otf` and the
//! engine's of `.localized`, so a file of another kind is read by the extension's own: a loader of
//! the engine's ([`ImportedFontLoader`]), registered for each extension as it is known
//! ([`read_as_font`]) - in the editor as an importer says it reads it, and in a game as a pack
//! holding such a font is mounted (`crate::asset::AssetRegistry::mount_pack`).
//!
//! # What it reads
//!
//! A pack holds what the import made under the file's path, as it holds any font, so a game reads
//! it as it would read the file. The editor reads the project's own files, so it is told where each
//! import is kept ([`imported`]), reads that, and has the font read again as it is imported again.

use std::path::PathBuf;
use std::sync::{Arc, RwLock};

use bevy_asset::io::Reader;
use bevy_asset::{AssetLoader, AssetServer, LoadContext};
use bevy_ecs::prelude::*;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::TypePath;
use bevy_text::Font;

/// The extensions a font is imported from, and, in the editor, where each import is kept, by the
/// file's path as the engine names it; shared with the loaders on the asset server's threads.
#[derive(Resource, Clone, Default)]
pub struct ImportedFonts(Arc<RwLock<Imported>>);

#[derive(Default)]
struct Imported {
    extensions: HashSet<String>,
    kept: HashMap<String, PathBuf>,
}

/// The extensions a font's own loaders read, which an imported one never takes the place of.
const OWN: [&str; 3] = ["ttf", "otf", "localized"];

/// Has the world read a file whose extension is `extension`, with or without its dot, as a font
/// imported from it: once for each extension. Nothing for a font's own extensions.
pub fn read_as_font(world: &mut World, extension: &str) {
    let extension = extension.trim_start_matches('.').to_ascii_lowercase();
    if extension.is_empty() || OWN.contains(&extension.as_str()) {
        return;
    }
    let fonts = world.get_resource_or_init::<ImportedFonts>().clone();
    let new = fonts.0.write().is_ok_and(|mut held| held.extensions.insert(extension.clone()));
    if !new {
        return;
    }
    if let Some(server) = world.get_resource::<AssetServer>() {
        // One leaked name for each extension a game imports fonts from: what a loader's
        // extensions are borrowed as (bevy_asset 0.20.1, `src/loader.rs:39`).
        let name: &'static str = Box::leak(extension.into_boxed_str());
        server.register_loader(ImportedFontLoader { extensions: [name], fonts });
    }
}

/// Says the font imported from the project's file `path` is kept at `kept`, and has it read again
/// where it has been read: what the editor says as each import is made.
pub fn imported(world: &mut World, path: &str, kept: PathBuf) {
    if let Some(extension) = std::path::Path::new(path).extension().and_then(|it| it.to_str()) {
        read_as_font(world, extension);
    }
    let fonts = world.get_resource_or_init::<ImportedFonts>().clone();
    if let Ok(mut held) = fonts.0.write() {
        held.kept.insert(path.to_owned(), kept);
    }
    if let Some(server) = world.get_resource::<AssetServer>() {
        let bevy = crate::packages::to_bevy(path);
        let loaded = server.get_handle::<Font>(bevy.clone()).is_some();
        if loaded {
            server.reload(bevy);
        }
    }
}

/// Whether `extension` is read as a font imported from it.
pub fn reads_as_font(world: &World, extension: &str) -> bool {
    let extension = extension.trim_start_matches('.').to_ascii_lowercase();
    world
        .get_resource::<ImportedFonts>()
        .is_some_and(|fonts| fonts.0.read().is_ok_and(|held| held.extensions.contains(&extension)))
}

/// Reads a font imported from a file of one extension: where the editor keeps its import, else as
/// the file is read, a pack's entry holding what the import made.
#[derive(TypePath)]
pub struct ImportedFontLoader {
    extensions: [&'static str; 1],
    fonts: ImportedFonts,
}

impl AssetLoader for ImportedFontLoader {
    type Asset = Font;
    type Settings = ();
    type Error = bevy_ecs::error::BevyError;

    async fn load(
        &self,
        reader: &mut dyn Reader,
        _settings: &(),
        load_context: &mut LoadContext<'_>,
    ) -> Result<Font, Self::Error> {
        let path = crate::packages::from_bevy(load_context.path());
        let kept = self.fonts.0.read().ok().and_then(|held| held.kept.get(&path).cloned());
        let bytes = match kept {
            #[cfg(not(target_arch = "wasm32"))]
            Some(kept) => std::fs::read(&kept).map_err(|error| {
                crate::AbyssError::InvalidFont(format!(
                    "the font imported from {path}, kept at {}, cannot be read: {error}",
                    kept.display()
                ))
            })?,
            _ => {
                let mut bytes = Vec::new();
                reader.read_to_end(&mut bytes).await?;
                bytes
            }
        };
        Ok(Font::from_bytes(bytes))
    }

    fn extensions(&self) -> &[&str] {
        &self.extensions
    }
}

#[cfg(test)]
mod tests;
