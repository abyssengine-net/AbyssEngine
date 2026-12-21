//! Terrain files, read for the Terrains that name them (`crate::terrain`).
//!
//! A Terrain names its file by the file's identity: the world asks for the files named that it does
//! not keep yet, and at the next tick each is read here, from the pack a built game plays from or
//! from the project's folders, and kept for every Terrain naming it. A file that cannot be read is
//! said in the log once, and not read again until it is forgotten. A game's code reading a
//! terrain before then has its file read at once ([`AssetRegistry::read_terrain`]).

use bevy_ecs::prelude::World;

use super::AssetRegistry;
use super::index::FileId;
use crate::error::{AbyssError, AbyssResult};
use crate::pack::EntryKind;
use crate::terrain::{TerrainData, TerrainFiles};

impl AssetRegistry {
    /// Reads the terrain file `file` into the world's terrains, where it does not keep it: what a
    /// game's code reading a terrain does before the tick would.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for an identity that names no file, one found unreadable
    /// before, and what reading it refuses.
    pub fn read_terrain(&self, world: &mut World, file: [u64; 2]) -> AbyssResult<()> {
        let mut files = world.get_resource_or_insert_with(TerrainFiles::default);
        if file == [0; 2] || files.peek(file).is_some() {
            return Ok(());
        }
        // Found unreadable before: not read again, each time a game asks, until it is forgotten.
        if let Some(why) = files.why_unreadable(file) {
            return Err(AbyssError::InvalidTerrain(why.to_owned()));
        }
        match self.terrain_file(file) {
            Ok(data) => {
                files.hold(file, data);
                Ok(())
            }
            Err(why) => {
                let text = match &why {
                    AbyssError::InvalidTerrain(text) => text.clone(),
                    other => other.to_string(),
                };
                files.unknown(file, text);
                Err(why)
            }
        }
    }

    /// What the terrain file `file` holds: its pack entry where a pack the game reads has one, else
    /// the file in the project's folders.
    fn terrain_file(&self, file: [u64; 2]) -> AbyssResult<TerrainData> {
        let Some(path) = self.index.path_of(FileId(crate::audio::file_of(file))).map(str::to_owned)
        else {
            return Err(AbyssError::InvalidTerrain(format!(
                "no file is {}",
                FileId(crate::audio::file_of(file)).text()
            )));
        };
        let bytes = match self.packs.read(&path, EntryKind::File)? {
            Some(bytes) => bytes,
            None => {
                let on_disk = self.roots.asset_file(&path)?;
                std::fs::read(&on_disk).map_err(|error| {
                    AbyssError::InvalidTerrain(format!(
                        "`{path}` cannot be read from {}: {error}",
                        on_disk.display()
                    ))
                })?
            }
        };
        TerrainData::read(&bytes)
            .map_err(|why| AbyssError::InvalidTerrain(format!("`{path}`: {why}")))
    }

    /// Reads each terrain file a Terrain asked for since the last tick. Called at each tick.
    pub(super) fn settle_terrains(&mut self, world: &mut World) {
        let Some(wanted) =
            world.get_resource_mut::<TerrainFiles>().map(|mut files| files.take_wanted())
        else {
            return;
        };
        for file in wanted {
            if let Err(why) = self.read_terrain(world, file) {
                bevy_log::warn!(
                    "A Terrain names a file that cannot be read, so it is not drawn: {why}"
                );
            }
        }
    }
}
