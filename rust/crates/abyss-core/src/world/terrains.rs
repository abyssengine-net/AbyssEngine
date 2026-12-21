//! Terrains, as a game's code reads their ground and the editor makes their files.

use bevy_math::Vec3;

use super::*;
use crate::terrain;

impl AbyssWorld {
    /// The height of the ground of the Terrain on `entity` under `point` in the world: where a line
    /// straight up the terrain's own Y through the point meets it, kept to its edge off it; see
    /// [`crate::terrain`]. Its file is read now where the world does not hold it yet, so a game's
    /// code reads the ground from its first frame.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity,
    /// [`AbyssError::EntityNotFound`] for an entity that is gone,
    /// [`AbyssError::ComponentNotPresent`] for one with no Terrain, and
    /// [`AbyssError::InvalidTerrain`] for one whose file cannot be read.
    pub fn terrain_height_at(&mut self, entity: u64, point: [f32; 3]) -> AbyssResult<f32> {
        let target = self.terrain_read(entity)?;
        terrain::height_at(self.try_bevy_world_mut()?, target, Vec3::from_array(point))
    }

    /// Which way is up from the ground of the Terrain on `entity` under `point`, in the world.
    ///
    /// # Errors
    ///
    /// Those of [`terrain_height_at`](Self::terrain_height_at).
    pub fn terrain_normal_at(&mut self, entity: u64, point: [f32; 3]) -> AbyssResult<[f32; 3]> {
        let target = self.terrain_read(entity)?;
        terrain::normal_at(self.try_bevy_world_mut()?, target, Vec3::from_array(point))
            .map(|normal| normal.to_array())
    }

    /// Which of the Terrain on `entity`'s layers is most there under `point` in the world, the
    /// first 0.
    ///
    /// # Errors
    ///
    /// Those of [`terrain_height_at`](Self::terrain_height_at).
    pub fn terrain_layer_at(&mut self, entity: u64, point: [f32; 3]) -> AbyssResult<u32> {
        let target = self.terrain_read(entity)?;
        terrain::layer_at(self.try_bevy_world_mut()?, target, Vec3::from_array(point))
    }

    /// The entity `entity` packs, its Terrain's file read where the world does not hold it.
    fn terrain_read(&mut self, entity: u64) -> AbyssResult<Entity> {
        let target = entity_of(entity)?;
        self.with_registry(|world, registry| {
            let file = terrain::file_of(world, target)?;
            registry.read_terrain(world, file)?;
            Ok(target)
        })
    }

    /// The heights and weights of the Terrain on `entity`, as the world holds them: flat ground for
    /// one naming no file.
    #[cfg(feature = "editor")]
    fn terrain_data(&mut self, entity: u64) -> AbyssResult<std::sync::Arc<terrain::TerrainData>> {
        let target = self.terrain_read(entity)?;
        Ok(terrain::held_of(self.try_bevy_world_mut()?, target)?.data)
    }

    /// How many samples a side the Terrain on `entity` has.
    ///
    /// # Errors
    ///
    /// Those of [`terrain_height_at`](Self::terrain_height_at).
    #[cfg(feature = "editor")]
    pub fn terrain_resolution(&mut self, entity: u64) -> AbyssResult<u32> {
        Ok(self.terrain_data(entity)?.resolution())
    }

    /// The file of the Terrain on `entity` made `resolution` samples a side, its ground keeping its
    /// shape: what the editor writes and hands back with [`hold_terrain`](Self::hold_terrain).
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a resolution a terrain may not have, and those of
    /// [`terrain_height_at`](Self::terrain_height_at).
    #[cfg(feature = "editor")]
    pub fn terrain_resampled(&mut self, entity: u64, resolution: u32) -> AbyssResult<Vec<u8>> {
        Ok(self.terrain_data(entity)?.resampled(resolution)?.written())
    }

    /// The file of the Terrain on `entity` with the heights `bytes` holds in `format`, another
    /// tool's, in place of its own; see [`terrain::data::import_heights`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for bytes that are no heights in that format, and those of
    /// [`terrain_height_at`](Self::terrain_height_at).
    #[cfg(feature = "editor")]
    pub fn terrain_with_heights(
        &mut self,
        entity: u64,
        bytes: &[u8],
        format: terrain::data::HeightsFormat,
    ) -> AbyssResult<Vec<u8>> {
        let data = self.terrain_data(entity)?;
        Ok(terrain::data::import_heights(&data, bytes, format)?.written())
    }

    /// The heights of the Terrain on `entity` as a file of `format`, for another tool.
    ///
    /// # Errors
    ///
    /// Those of [`terrain_height_at`](Self::terrain_height_at).
    #[cfg(feature = "editor")]
    pub fn terrain_heights(
        &mut self,
        entity: u64,
        format: terrain::data::HeightsFormat,
    ) -> AbyssResult<Vec<u8>> {
        let data = self.terrain_data(entity)?;
        terrain::data::export_heights(&data, format)
    }

    /// The file of the Terrain on `entity` with layer `layer` taken away, its weight given to the
    /// rest: what goes with taking the layer off its list.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a layer past the most a terrain blends, and those of
    /// [`terrain_height_at`](Self::terrain_height_at).
    #[cfg(feature = "editor")]
    pub fn terrain_without_layer(&mut self, entity: u64, layer: u32) -> AbyssResult<Vec<u8>> {
        if layer as usize >= terrain::data::MAX_LAYERS {
            return Err(AbyssError::InvalidTerrain(format!(
                "a terrain blends layers 0 to {}, and {layer} is none of them",
                terrain::data::MAX_LAYERS - 1
            )));
        }
        Ok(self.terrain_data(entity)?.without_layer(layer as usize).written())
    }

    /// Keeps `bytes`, a terrain's file, as what `file` holds, newer than any before: what the
    /// editor hands the world as it writes the file, so every Terrain naming it is drawn and read
    /// as written without reading it back.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for bytes that are no terrain's file, and for no file.
    #[cfg(feature = "editor")]
    pub fn hold_terrain(&mut self, file: [u64; 2], bytes: &[u8]) -> AbyssResult<()> {
        terrain::hold(self.try_bevy_world_mut()?, file, bytes)
    }
}
