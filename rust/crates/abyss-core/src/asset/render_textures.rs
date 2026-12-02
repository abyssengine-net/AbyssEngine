//! Render textures, read as images for what names them: a material's slot, a sprite, an interface's
//! image, a camera's Target Texture.
//!
//! A render texture's file is settings, not pixels (`crate::render_texture`): a load of its path is
//! a picture made at the size it says, empty until a camera draws into it, known by the path as an
//! image read off a disk is, so a material and a camera naming the file name one picture. A camera
//! names it by the file's identity: the cameras ask for the files they name that are not read
//! yet, and at the next tick each is loaded here and given to them. A file that cannot be read is
//! said in the log once, and not read again until it is reloaded.

use bevy_asset::Assets;
use bevy_ecs::prelude::World;
use bevy_image::Image;

use super::AssetRegistry;
use super::index::FileId;
use crate::error::{AbyssError, AbyssResult};
use crate::pack::EntryKind;
use crate::render_texture::{self, RenderTextureFile, TargetTextures};

impl AssetRegistry {
    /// Makes the picture of the render texture at `path`, as [`load_image`](Self::load_image)
    /// loads any image, and says it is loaded by that path.
    pub(super) fn load_render_texture(
        &mut self,
        world: &mut World,
        path: &str,
    ) -> AbyssResult<u64> {
        let file = self.read_render_texture(path)?;
        let size = file.size_on(render_texture::screen_now(world));
        let handle = world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .add(render_texture::picture(&file, size));
        if let Some(mut textures) = world.get_resource_mut::<TargetTextures>() {
            textures.size_by_screen(&handle, file);
        }
        let id = self.images.insert(handle);
        self.loaded_images.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.render_textures.insert(id, file);
        Ok(id)
    }

    /// Reads the render texture at `path` again, for everything showing it and every camera drawing
    /// into it: its picture made again in place as the file now says. One nothing has loaded yet
    /// is left to be read when something does; and one a camera named that could not be read is
    /// asked for again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path that is not a render texture's, and what reading
    /// it says; the picture made before is kept.
    pub fn reload_render_texture(&mut self, world: &mut World, path: &str) -> AbyssResult<()> {
        super::validate_path(path)?;
        let file = self.read_render_texture(path)?;
        if let Some(found) = self.index.id_of(path)
            && let Some(mut textures) = world.get_resource_mut::<TargetTextures>()
        {
            textures.forget_unknown(found.0);
        }
        let Some(&id) = self.loaded_images.get(path) else {
            return Ok(());
        };
        let handle = self.images.handle(id)?;
        let size = file.size_on(render_texture::screen_now(world));
        let _ = world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .insert(&handle, render_texture::picture(&file, size));
        if let Some(mut textures) = world.get_resource_mut::<TargetTextures>() {
            textures.size_by_screen(&handle, file);
        }
        self.render_textures.insert(id, file);
        Ok(())
    }

    /// What the render texture at `path` says: its pack entry where a pack the game reads has one,
    /// else its file.
    fn read_render_texture(&self, path: &str) -> AbyssResult<RenderTextureFile> {
        if !render_texture::is_render_texture(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a render texture, `.{}`",
                render_texture::EXTENSION
            )));
        }
        if let Some(bytes) = self.packs.read(path, EntryKind::RenderTexture)? {
            let text = String::from_utf8(bytes).map_err(|_| {
                AbyssError::InvalidPack(format!(
                    "the render texture `{path}` in a pack is not text"
                ))
            })?;
            return RenderTextureFile::parse(path, &text);
        }
        let file = self.roots.asset_file(path)?;
        let text = std::fs::read_to_string(&file).map_err(|error| {
            AbyssError::InvalidImage(format!(
                "the render texture `{path}` cannot be read from {}: {error}",
                file.display()
            ))
        })?;
        RenderTextureFile::parse(path, &text)
    }

    /// Loads each render texture a camera asked for since the last tick and gives it to the cameras
    /// naming it. Called at each tick.
    pub(super) fn settle_render_textures(&mut self, world: &mut World) {
        let Some(wanted) =
            world.get_resource_mut::<TargetTextures>().map(|mut textures| textures.take_wanted())
        else {
            return;
        };
        for file in wanted {
            let landed = match self.index.path_of(FileId(file)).map(str::to_owned) {
                None => Err(format!("no file is {}", FileId(file).text())),
                Some(path) => self
                    .load_image(world, &path)
                    .and_then(|id| self.images.handle(id))
                    .map_err(|why| why.to_string()),
            };
            let Some(mut textures) = world.get_resource_mut::<TargetTextures>() else {
                return;
            };
            match landed {
                Ok(handle) => textures.landed(file, handle),
                Err(why) => {
                    bevy_log::warn!(
                        "A camera's Target Texture names a render texture that cannot be read, so it draws nothing: {why}"
                    );
                    textures.unknown(file);
                }
            }
        }
    }

    /// Makes a render texture with no file, `width` by `height` pixels, HDR where `hdr`, for a
    /// game's code to point a camera at and show as any image; the id it is known by.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`] for a side of no pixels or more than
    /// [`render_texture::LARGEST`], and [`AbyssError::AssetsNotEnabled`] with no asset collections
    /// in the world.
    pub fn create_render_texture(
        &mut self,
        world: &mut World,
        width: u32,
        height: u32,
        hdr: bool,
    ) -> AbyssResult<u64> {
        let largest = render_texture::LARGEST;
        if width == 0 || height == 0 || width > largest || height > largest {
            return Err(AbyssError::InvalidImage(format!(
                "a render texture is 1 to {largest} pixels each way, not {width} by {height}"
            )));
        }
        let file = RenderTextureFile { width, height, hdr, ..RenderTextureFile::default() };
        let size = file.size_on(render_texture::UNKNOWN_SCREEN);
        let handle = world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .add(render_texture::picture(&file, size));
        let id = self.images.insert(handle);
        self.render_textures.insert(id, file);
        Ok(id)
    }

    /// Whether the image `id` names is a render texture: drawn into by a camera, with no pixels of
    /// its own to read or replace.
    pub fn is_render_texture(&self, id: u64) -> bool {
        self.render_textures.contains_key(&id)
    }
}
