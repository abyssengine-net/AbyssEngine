//! Localized assets: an image, a sound or a font with a file for each of a game's languages,
//! named by a `.localized` file: its default, and a file for each language that has its own.
//!
//! # Which file each shows
//!
//! C# chooses, since it knows what the engine does not: the current language and its fallbacks,
//! which packs are mounted, and which add-ons the editor plays the game without. It sets the file
//! each localized asset shows ([`AssetRegistry::use_localized`]) as the language changes and as
//! packs come and go, and the engine keeps it in [`LocalizedFiles`]. A localized asset loaded
//! before C# has set one shows its file's default, read from the file itself.
//!
//! # In place
//!
//! A localized asset is one asset under one id, whatever file it shows, so nothing that uses it is
//! told of a change: an image is the shown file read into the image its id names (its import, its
//! pack entry, or its source, copied in once Bevy's loader has read it), and everything drawn with
//! it rebound; a sound is reread into its clip, with a playing sound continuing as it began; and a
//! font is reread by Bevy's asset server through [`LocalizedFontLoader`], by which a stylesheet's
//! `@font-face` names it.
//!
//! bevy_text reads a font once: it registers a font when its id is first seen and rereads every
//! font only when one is removed (bevy_text 0.20.1, `src/font.rs:52-67`), so a font reread into
//! its id would still draw as before. [`refresh_fonts`] removes a font of its own whenever any
//! font changes, so bevy_text rereads them all, the changed one as it now is.

use std::sync::{Arc, RwLock};

use bevy_asset::{AssetServer, Assets, Handle, LoadState};
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;
use bevy_image::{Image, ImageLoaderSettings};
use bevy_platform::collections::HashMap;
// What reads a localized font, which only the interface draws text in.
#[cfg(feature = "ui")]
use {
    bevy_app::App,
    bevy_asset::io::Reader,
    bevy_asset::{AssetApp, AssetEvent, AssetLoader, LoadContext},
    bevy_ecs::error::BevyError,
    bevy_ecs::message::MessageReader,
    bevy_ecs::schedule::IntoScheduleConfigs,
    bevy_ecs::system::{Local, ResMut},
    bevy_reflect::TypePath,
    bevy_text::Font,
};

use super::{AssetKind, AssetRegistry, validate_path};
use crate::error::{AbyssError, AbyssResult};
use crate::import::{ImportColor, ImportSettings};
use crate::pack::EntryKind;

/// A localized asset's extension, without its dot.
pub const EXTENSION: &str = "localized";

/// Whether `path` names a localized asset, by its extension.
pub fn is_localized(path: &str) -> bool {
    path.rsplit_once('.').is_some_and(|(_, extension)| extension.eq_ignore_ascii_case(EXTENSION))
}

/// The file each localized asset shows now, by its path, as C# said: shared with the font loader,
/// which reads on Bevy's IO threads.
#[derive(Resource, Clone, Default, Debug)]
pub struct LocalizedFiles(Arc<RwLock<HashMap<String, String>>>);

impl LocalizedFiles {
    /// The file the localized asset at `path` shows, where C# has said one.
    pub fn file_of(&self, path: &str) -> Option<String> {
        self.0.read().ok()?.get(path).cloned()
    }

    /// Says the localized asset at `path` shows `file`, or nothing said of it for `None`; whether
    /// that changed what it shows.
    fn set(&self, path: &str, file: Option<&str>) -> bool {
        let Ok(mut files) = self.0.write() else {
            return false;
        };
        match file {
            Some(file) => files.insert(path.to_owned(), file.to_owned()).as_deref() != Some(file),
            None => files.remove(path).is_some(),
        }
    }
}

/// What a localized asset's file names as its default: what it shows before C# has said.
///
/// # Errors
///
/// [`AbyssError::InvalidAssetPath`] for a file that is not JSON naming its default.
pub fn default_in(path: &str, text: &str) -> AbyssResult<String> {
    let refused = |why: &str| AbyssError::InvalidAssetPath(format!("`{path}` {why}"));
    let value: serde_json::Value =
        serde_json::from_str(text).map_err(|error| refused(&format!("is not JSON: {error}")))?;
    let default = value
        .get("default")
        .and_then(serde_json::Value::as_str)
        .filter(|default| !default.is_empty())
        .ok_or_else(|| refused("names no default"))?;
    validate_path(default)?;
    if is_localized(default) {
        return Err(refused("names another localized asset as its default"));
    }
    Ok(default.to_owned())
}

impl AssetRegistry {
    /// Says the localized asset at `path` shows `file` from now on - `None` forgets what was said,
    /// and it shows its default - and has the image, the sound or the font loaded of it show it,
    /// in place; see the module's notes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, one that is not a
    /// localized asset's, or a file that is one.
    pub fn use_localized(
        &mut self,
        world: &mut World,
        path: &str,
        file: Option<&str>,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        if !is_localized(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a localized asset: its extension is not .{EXTENSION}"
            )));
        }
        if let Some(file) = file {
            validate_path(file)?;
            if is_localized(file) {
                return Err(AbyssError::InvalidAssetPath(format!(
                    "`{path}` cannot show `{file}`, which is a localized asset itself"
                )));
            }
        }

        if !world.get_resource_or_init::<LocalizedFiles>().set(path, file) {
            return Ok(());
        }

        let shown = match file {
            Some(file) => file.to_owned(),
            None => self.localized_default(path)?,
        };
        if let Some(&id) = self.loaded_images.get(path) {
            self.show_localized_image(world, id, &shown)?;
        }
        if let Some(&id) = self.loaded_audio.get(path) {
            self.localized.insert(id, shown.clone());
            self.read_audio(world, id, &shown);
        }

        // A font is the asset server's, read again where one is loaded of it, and so is an image a
        // sheet names.
        if let Some(server) = world.get_resource::<AssetServer>()
            && bevy_tasks::IoTaskPool::try_get().is_some()
        {
            server.reload(crate::packages::to_bevy(path));
        }
        #[cfg(feature = "ui")]
        crate::ui::sheet_image::shown_again(world, path);
        Ok(())
    }

    /// The file the localized asset at `path` shows: what C# said, else its default; `None` for a
    /// path that is not a localized asset's.
    pub(super) fn localized_file(&self, world: &World, path: &str) -> AbyssResult<Option<String>> {
        if !is_localized(path) {
            return Ok(None);
        }
        match world.get_resource::<LocalizedFiles>().and_then(|files| files.file_of(path)) {
            Some(file) => Ok(Some(file)),
            None => self.localized_default(path).map(Some),
        }
    }

    /// What the localized asset at `path` names as its default, read out of a pack mounted, else
    /// the project's file.
    fn localized_default(&self, path: &str) -> AbyssResult<String> {
        let text = match self.packs.read(path, EntryKind::Localized)? {
            Some(bytes) => String::from_utf8(bytes).map_err(|_| {
                AbyssError::InvalidAssetPath(format!("`{path}` in a pack is not text"))
            })?,
            None => {
                let file = self.roots.asset_file(path)?;
                std::fs::read_to_string(&file).map_err(|error| {
                    AbyssError::InvalidAssetPath(format!(
                        "`{path}` cannot be read from {}: {error}",
                        file.display()
                    ))
                })?
            }
        };
        default_in(path, &text)
    }

    /// Starts loading the localized image at `path`, showing `file`, under an id of its own.
    pub(super) fn load_localized_image(
        &mut self,
        world: &mut World,
        path: &str,
        file: &str,
        color: ImportColor,
    ) -> AbyssResult<u64> {
        let handle = world
            .get_resource::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.images.insert(handle);

        self.loaded_images.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.asked_colors.insert(id, color);
        self.awaiting_images.insert(id);
        self.show_localized_image(world, id, file)?;
        Ok(id)
    }

    /// Has the localized image `id` show `file`: read at once from its import or its pack, or from
    /// its source once Bevy's loader has read it.
    fn show_localized_image(&mut self, world: &mut World, id: u64, file: &str) -> AbyssResult<()> {
        self.localized.insert(id, file.to_owned());
        self.localized_sources.remove(&id);
        let handle = self.image(id)?;
        let color = self.asked_colors.get(&id).copied().unwrap_or_default();

        if let Some(imported) = self.imports.get(file).cloned()
            && let Ok(image) = self.read_import(world, &imported, color)
        {
            return self.land_import(world, id, &handle, image);
        }
        if let Some(image) = self.packed_image(world, file, color)? {
            return self.land_import(world, id, &handle, image);
        }

        let server =
            world.get_resource::<AssetServer>().ok_or(AbyssError::AssetsNotEnabled)?.clone();
        let settings = match self.image_settings.get(file) {
            Some(&own) if color == ImportColor::AsFormat => own,
            Some(&own) => ImportSettings { color: color as u32, ..own },
            None => ImportSettings { color: color as u32, ..ImportSettings::NOTHING_SAID },
        };
        let source: Handle<Image> = server
            .load_builder()
            .with_settings(move |loading: &mut ImageLoaderSettings| {
                let _ = settings.apply_to_image(loading);
            })
            .load(crate::packages::to_bevy(file));
        self.localized_sources.insert(id, source);
        Ok(())
    }

    /// Shows again, in each localized image showing the file at `file`, what it is now: what a new
    /// import of it changes.
    pub(super) fn show_localized_again(&mut self, world: &mut World, file: &str) {
        let showing: Vec<u64> = self
            .localized
            .iter()
            .filter(|(id, shown)| {
                shown.as_str() == file && AssetKind::of(**id) == Some(AssetKind::Image)
            })
            .map(|(&id, _)| id)
            .collect();
        for id in showing {
            if let Err(why) = self.show_localized_image(world, id, file) {
                bevy_log::warn!("A localized image could not show {file}: {why}");
            }
        }
    }

    /// Copies into each localized image the source it shows, once Bevy's loader has read it.
    /// Called at each tick.
    pub(super) fn settle_localized(&mut self, world: &mut World) {
        let mut landed = Vec::new();
        for (&id, source) in &self.localized_sources {
            let Some(images) = world.get_resource::<Assets<Image>>() else {
                return;
            };
            if let Some(image) = images.get(source.id()) {
                landed.push((id, Some(image.clone())));
            } else if world.get_resource::<AssetServer>().is_some_and(|server| {
                matches!(server.get_load_state(source.id()), Some(LoadState::Failed(_)))
            }) {
                landed.push((id, None));
            }
        }

        for (id, image) in landed {
            self.localized_sources.remove(&id);
            let file = self.localized.get(&id).cloned().unwrap_or_default();
            match (image, self.image(id)) {
                (Some(image), Ok(handle)) => {
                    if let Err(why) = self.land_import(world, id, &handle, image) {
                        bevy_log::warn!("A localized image could not show {file}: {why}");
                    }
                }
                (None, _) => {
                    bevy_log::warn!("A localized image could not show {file}, which cannot be read")
                }
                (_, Err(_)) => {}
            }
        }
    }

    /// Forgets what the localized asset `id` shows, as it is let go of.
    pub(super) fn forget_localized(&mut self, id: u64) {
        self.localized.remove(&id);
        self.localized_sources.remove(&id);
    }
}

/// Reads a localized font: the file it shows, as C# said, else its default, read through the asset
/// server as any font is. Text is the interface's, so a game built without it reads no font.
#[cfg(feature = "ui")]
#[derive(TypePath)]
pub struct LocalizedFontLoader {
    files: LocalizedFiles,
}

#[cfg(feature = "ui")]
impl AssetLoader for LocalizedFontLoader {
    type Asset = Font;
    type Settings = ();
    type Error = BevyError;

    async fn load(
        &self,
        reader: &mut dyn Reader,
        _settings: &(),
        load_context: &mut LoadContext<'_>,
    ) -> Result<Font, BevyError> {
        let path = crate::packages::from_bevy(load_context.path());
        let file = match self.files.file_of(&path) {
            Some(file) => file,
            None => {
                let mut bytes = Vec::new();
                reader.read_to_end(&mut bytes).await?;
                let text = String::from_utf8(bytes)
                    .map_err(|_| AbyssError::InvalidAssetPath(format!("`{path}` is not text")))?;
                default_in(&path, &text)?
            }
        };
        let bytes = load_context.read_asset_bytes(crate::packages::to_bevy(&file)).await?;
        Ok(Font::from_bytes(bytes))
    }

    fn extensions(&self) -> &[&str] {
        &[EXTENSION]
    }
}

/// Registers the localized font loader and what has bevy_text read a font again as it changes.
#[cfg(feature = "ui")]
pub(crate) fn install_fonts(app: &mut App) {
    let files = app.world_mut().get_resource_or_init::<LocalizedFiles>().clone();
    app.register_asset_loader(LocalizedFontLoader { files });
    // At the start of a frame, once its clock has moved on, as a paused game's step is decided
    // before it (`crate::game`): bevy_text reads the fonts later in the frame (`PostUpdate`).
    app.add_systems(bevy_app::First, refresh_fonts.after(bevy_time::TimeSystems));
}

/// Has bevy_text read every font again where one has changed: a font of its own put in as one
/// has changed, and taken away at the next frame, once bevy_text has read it, so it reads them all;
/// see the module's notes.
#[cfg(feature = "ui")]
fn refresh_fonts(
    mut changes: MessageReader<AssetEvent<Font>>,
    mut fonts: ResMut<Assets<Font>>,
    mut standing: Local<Option<Handle<Font>>>,
) {
    if let Some(own) = standing.take() {
        fonts.remove(own.id());
    }
    let changed = changes.read().any(|change| matches!(change, AssetEvent::Modified { .. }));
    if changed {
        *standing = Some(fonts.add(Font::from_bytes(crate::ui::DEFAULT_FONT.to_vec())));
    }
}
