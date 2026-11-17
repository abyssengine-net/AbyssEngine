//! Animator controllers, read for the animators that name them.
//!
//! An animator names its controller by the file's identity ([`crate::animation::Animator`]). The
//! animators run each frame ask for the files they name that have not been read; at the next tick
//! each is read here — from a pack the game reads, else from the asset folder — its clips loaded
//! as any clip is, and given to the animators ([`crate::animation::states::Controllers`]). A file
//! that cannot be read is said in the log once, and not read again until it is reloaded.
//!
//! A controller and its clips stay loaded once an animator has named it, for as long as the world.

use std::sync::Arc;

use bevy_ecs::prelude::World;

use super::AssetRegistry;
use super::index::FileId;
use crate::animation::controller::{self, ControllerFile};
use crate::animation::states::{Controllers, LoadedController};
use crate::error::{AbyssError, AbyssResult};
use crate::pack::EntryKind;

impl AssetRegistry {
    /// Reads each controller an animator asked for since the last tick. Called at each tick.
    pub(super) fn settle_controllers(&mut self, world: &mut World) {
        let Some(wanted) = world
            .get_resource_mut::<Controllers>()
            .map(|mut controllers| controllers.take_wanted())
        else {
            return;
        };
        for file in wanted {
            let Some(path) = self.index.path_of(file).map(str::to_owned) else {
                bevy_log::warn!(
                    "An animator names a controller no file is, {}, so it plays only what a game's code plays on it",
                    file.text()
                );
                if let Some(mut controllers) = world.get_resource_mut::<Controllers>() {
                    controllers.unread(file);
                }
                continue;
            };
            if let Err(why) = self.land_controller(world, file, &path) {
                bevy_log::warn!(
                    "An animator names a controller that cannot be read, so it plays only what a game's code plays on it: {why}"
                );
                if let Some(mut controllers) = world.get_resource_mut::<Controllers>() {
                    controllers.unread(file);
                }
            }
        }
    }

    /// Reads the controller at `path` again, for every animator naming it: what they play, kept
    /// by its name where the file still has it. One no animator has named yet is left to be read
    /// when one does.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path that is not a controller file's, and what
    /// reading it says; the controller read before is kept.
    pub fn reload_controller(&mut self, world: &mut World, path: &str) -> AbyssResult<()> {
        super::validate_path(path)?;
        if !controller::is_controller_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a controller file, `.{}`",
                controller::EXTENSION
            )));
        }
        let Some(file) = self.index.id_of(path) else {
            return Ok(());
        };
        let tried =
            world.get_resource::<Controllers>().is_some_and(|controllers| controllers.tried(file));
        if !tried {
            return Ok(());
        }
        self.land_controller(world, file, path)
    }

    /// What a built game reads of the controller at `path`: its pack entry; see
    /// [`controller::pack`].
    ///
    /// # Errors
    ///
    /// As [`reload_controller`](Self::reload_controller), for a path that is not a controller
    /// file's or a file that cannot be read.
    pub fn pack_controller(&self, path: &str) -> AbyssResult<Vec<u8>> {
        super::validate_path(path)?;
        let file = self.read_controller(path)?;
        Ok(controller::pack(&file, &self.index))
    }

    /// What the controller at `path` says: its pack entry where a pack the game reads has one,
    /// else its file.
    fn read_controller(&self, path: &str) -> AbyssResult<ControllerFile> {
        if !controller::is_controller_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a controller file, `.{}`",
                controller::EXTENSION
            )));
        }
        if let Some(bytes) = self.packs.read(path, EntryKind::Controller)? {
            return controller::read_packed(path, &bytes);
        }
        let file = self.roots.asset_file(path)?;
        let text = std::fs::read_to_string(&file).map_err(|error| {
            AbyssError::InvalidAnimation(format!(
                "the controller `{path}` cannot be read from {}: {error}",
                file.display()
            ))
        })?;
        ControllerFile::parse(path, &text)
    }

    /// Reads the controller `file` is, at `path`, loads its clips, and gives it to the animators,
    /// letting go of the clips of the one it replaces.
    fn land_controller(&mut self, world: &mut World, file: FileId, path: &str) -> AbyssResult<()> {
        let mut read = self.read_controller(path)?;
        // Each clip by where its model is now, where its model's identity is known.
        for layer in &mut read.layers {
            for state in &mut layer.states {
                state.place_clips(&self.index);
            }
        }
        // A layer that adds lays on its clips' movement away from their first frames.
        let loaded = LoadedController::new(path, read, &mut |clip: &str, relative: bool| {
            let id = if relative {
                self.load_relative_clip(world, clip)?
            } else {
                self.load_clip(world, clip)?
            };
            Ok((id, self.clip(id)?))
        });
        let replaced = world
            .get_resource_mut::<Controllers>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .landed(file, Arc::new(loaded));
        if let Some(replaced) = replaced {
            for id in replaced.clip_ids().collect::<Vec<_>>() {
                let _ = self.release(id);
            }
        }
        Ok(())
    }
}
