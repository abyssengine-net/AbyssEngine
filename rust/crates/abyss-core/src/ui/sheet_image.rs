//! The images a stylesheet names, read as the engine reads an image: by its import, in a built
//! game too, and a localized image in the current language.
//!
//! bevy_flair has Bevy's asset server read each image a sheet's `url()` names, by path, when the
//! sheet is read (bevy_flair_style 0.8.1, `src/placeholder.rs:135-146`), and Bevy's own loader
//! reads that file as is. A built game has no such file: its pack holds an image as its import
//! (`crate::pack::image_entry`), which that loader does not read, so a sheet's images would show
//! in the editor and not in the game. And a localized image, a `.localized` file, is an image to
//! none of Bevy's loaders.
//!
//! So each image a sheet names is renamed as an engine image, its path followed by [`SUFFIX`],
//! `ui/panel.png.sheet-image`, where flair reads it: `-bevy-image` by the engine's own
//! `Handle<Image>` reader, given to flair in place of its own ([`install`]), and `background` and
//! `background-image` by the engine's twins of them (`super::conic`). The engine's readers read
//! such a path as nothing (`crate::pack::reader`, `crate::packages`), and [`SheetImageLoader`]
//! reads the image it names as the engine reads one: its import in the project's cache, as the
//! editor gave it ([`imported`]), or in a mounted pack; else its source, as Bevy reads one. A
//! localized image is the file it currently shows, reread when the language changes
//! ([`shown_again`]) or that file is reimported.

use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, RwLock};

use bevy_app::App;
use bevy_asset::io::Reader;
use bevy_asset::{AssetApp, AssetLoader, AssetServer, LoadContext, RenderAssetUsages};
use bevy_ecs::error::BevyError;
use bevy_ecs::prelude::*;
use bevy_flair::core::{PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::Parser;
use bevy_flair::parser::{CssError, ReflectParseCss, parse_property_value_with};
use bevy_flair::style::placeholder::AssetPathPlaceholder;
use bevy_image::{
    CompressedImageFormatSupport, CompressedImageFormats, Image, ImageSampler, ImageType,
};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::TypePath;

use crate::asset::localized::{LocalizedFiles, default_in, is_localized};
use crate::error::AbyssError;
use crate::import::ImportSettings;
use crate::pack::EntryKind;
use crate::pack::reader::SharedPacks;

/// What follows the path of an image a sheet names, which the engine reads.
pub const SUFFIX: &str = ".sheet-image";

/// The extension [`SheetImageLoader`] reads, [`SUFFIX`] without its dot.
const EXTENSION: &str = "sheet-image";

/// The path an image a sheet names at `path` is read by: [`SUFFIX`] after it, but for a part of a
/// file, named after a `#`, which Bevy reads as it is.
pub(crate) fn named(path: &str) -> String {
    if path.contains('#') { path.to_owned() } else { format!("{path}{SUFFIX}") }
}

/// `message` with each image a sheet names called by its own path, as the sheet wrote it, not the
/// one the engine reads it by; `None` where it names none.
pub(crate) fn as_written(message: &str) -> Option<String> {
    message.contains(SUFFIX).then(|| message.replace(SUFFIX, ""))
}

/// The image a path [`named`] names; `None` for any other path.
pub(crate) fn image_named(path: &str) -> Option<&str> {
    path.strip_suffix(SUFFIX).filter(|image| !image.is_empty())
}

/// Whether a reader is asked for the path of an image a sheet names, which it reads as nothing:
/// the engine's loader reads the image.
pub(crate) fn reads_as_nothing(path: &Path) -> bool {
    path.to_string_lossy().ends_with(SUFFIX)
}

/// An image a sheet names, `url("ui/panel.png")` or `"ui/panel.png"`, as the engine reads it.
pub(crate) fn path(parser: &mut Parser) -> Result<ReflectValue, CssError> {
    let path = parser.expect_url_or_string()?;
    Ok(ReflectValue::new(AssetPathPlaceholder::<Image>::new(named(&path))))
}

/// Reads an image property, `-bevy-image`, as flair does (bevy_flair_css_parser 0.8.1,
/// `src/reflect/assets.rs:38-42`), its image named as the engine reads it.
fn image_property(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    parse_property_value_with(parser, path)
}

/// What [`SheetImageLoader`] reads by on Bevy's IO threads, as the world has it.
#[derive(Resource, Clone, Default)]
pub struct SheetImageSources(Arc<Sources>);

#[derive(Default)]
struct Sources {
    /// Each image's import in the project's cache, by its path: the file, and its settings.
    imports: RwLock<HashMap<String, (PathBuf, ImportSettings)>>,
    /// The compressed formats the GPU samples, once its renderer has said: every one before, as a
    /// world with no renderer reads them (see `AssetRegistry::import_reading`).
    formats: RwLock<Option<CompressedImageFormats>>,
    /// The localized images a sheet has named, by their paths as the asset server holds them, to be
    /// read again as what they show changes.
    localized: Mutex<HashSet<String>>,
}

impl SheetImageSources {
    fn import_of(&self, path: &str) -> Option<(PathBuf, ImportSettings)> {
        self.0.imports.read().ok()?.get(path).cloned()
    }

    fn formats(&self) -> CompressedImageFormats {
        self.0
            .formats
            .read()
            .ok()
            .and_then(|formats| *formats)
            .unwrap_or_else(CompressedImageFormats::all)
    }
}

/// Gives flair the engine's reader of an image property, and the asset server the engine's loader
/// of the images sheets name.
pub(crate) fn install(app: &mut App) {
    {
        let registry = app.world().resource::<AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) =
            registry.get_mut(std::any::TypeId::of::<bevy_asset::Handle<Image>>())
        {
            registration.insert(ReflectParseCss(image_property));
        }
    }
    let sources = app.world_mut().get_resource_or_init::<SheetImageSources>().clone();
    let packs = app.world_mut().get_resource_or_init::<SharedPacks>().clone();
    let files = app.world_mut().get_resource_or_init::<LocalizedFiles>().clone();
    app.register_asset_loader(SheetImageLoader { sources, packs, files });
    // Before the first frame's documents, once the renderer has started and said what it samples
    // (bevy_render 0.20.1, `src/settings.rs:192-200`, as it is finished).
    app.add_systems(bevy_app::PreStartup, share_formats);
}

/// Tells the loader the compressed formats the GPU samples, where the world has a renderer.
fn share_formats(
    support: Option<Res<CompressedImageFormatSupport>>,
    sources: Res<SheetImageSources>,
) {
    if let Some(support) = support
        && let Ok(mut formats) = sources.0.formats.write()
    {
        *formats = Some(support.0);
    }
}

/// Says the image at `path` is imported into `import`, or no longer for `None`, and has every image
/// a sheet names read again that could show it: its own, and each localized one.
pub(crate) fn imported(world: &World, path: &str, import: Option<(&Path, ImportSettings)>) {
    let Some(sources) = world.get_resource::<SheetImageSources>() else {
        return;
    };
    if let Ok(mut imports) = sources.0.imports.write() {
        match import {
            Some((artifact, settings)) => {
                imports.insert(path.to_owned(), (artifact.to_owned(), settings));
            }
            None => {
                imports.remove(path);
            }
        }
    }
    let localized: Vec<String> =
        sources.0.localized.lock().map(|named| named.iter().cloned().collect()).unwrap_or_default();
    read_again(world, std::iter::once(crate::packages::to_bevy(&named(path))).chain(localized));
}

/// Has the image a sheet names of the localized asset at `path` read again, as the file it shows
/// has changed.
pub(crate) fn shown_again(world: &World, path: &str) {
    read_again(world, [crate::packages::to_bevy(&named(path))]);
}

/// Has the asset server read each of `paths` again where it has read it.
fn read_again(world: &World, paths: impl IntoIterator<Item = String>) {
    if let Some(server) = world.get_resource::<AssetServer>()
        && bevy_tasks::IoTaskPool::try_get().is_some()
    {
        for path in paths {
            server.reload(path);
        }
    }
}

/// Reads an image a sheet names as the engine reads one: the file a localized one shows, by its
/// import in the project's cache or in a pack mounted, else by its source.
#[derive(TypePath)]
pub struct SheetImageLoader {
    sources: SheetImageSources,
    packs: SharedPacks,
    files: LocalizedFiles,
}

impl AssetLoader for SheetImageLoader {
    type Asset = Image;
    type Settings = ();
    type Error = BevyError;

    async fn load(
        &self,
        _reader: &mut dyn Reader,
        _settings: &(),
        load_context: &mut LoadContext<'_>,
    ) -> Result<Image, BevyError> {
        let named = crate::packages::from_bevy(load_context.path());
        let path = image_named(&named)
            .ok_or_else(|| AbyssError::InvalidAssetPath(format!("`{named}` names no image")))?;
        let file = if is_localized(path) {
            if let Ok(mut localized) = self.sources.0.localized.lock() {
                localized.insert(crate::packages::to_bevy(&named));
            }
            match self.files.file_of(path) {
                Some(file) => file,
                None => {
                    let bytes =
                        load_context.read_asset_bytes(crate::packages::to_bevy(path)).await?;
                    let text = String::from_utf8(bytes).map_err(|_| {
                        AbyssError::InvalidAssetPath(format!("`{path}` is not text"))
                    })?;
                    default_in(path, &text)?
                }
            }
        } else {
            path.to_owned()
        };

        let formats = self.sources.formats();
        if let Some((artifact, settings)) = self.sources.import_of(&file) {
            let (srgb, sampler) = reading(settings)?;
            return Ok(crate::texture::read(&artifact, srgb, sampler, formats)?);
        }
        if let Some(bytes) = self.packs.read(&file, EntryKind::Image)? {
            let (settings, ktx2) = crate::pack::image_of(&file, &bytes)?;
            let (srgb, sampler) = reading(settings)?;
            return Ok(crate::texture::read_bytes(Path::new(&file), ktx2, srgb, sampler, formats)?);
        }
        let bytes = load_context.read_asset_bytes(crate::packages::to_bevy(&file)).await?;
        let extension = file.rsplit_once('.').map_or("", |(_, extension)| extension);
        Ok(Image::from_buffer(
            &bytes,
            ImageType::Extension(extension),
            formats,
            true,
            ImageSampler::Default,
            RenderAssetUsages::default(),
        )?)
    }

    fn extensions(&self) -> &[&str] {
        &[EXTENSION]
    }
}

/// How an import made with `settings` is read for a sheet: its colors as it was imported, and
/// sampled as it says.
fn reading(
    settings: ImportSettings,
) -> Result<(bool, bevy_image::ImageSamplerDescriptor), BevyError> {
    let wanted = settings.image()?;
    Ok((wanted.srgb(), wanted.sampler()))
}

#[cfg(test)]
mod tests;
