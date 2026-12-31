//! How long an asset is kept: holds, releases, moved paths, and its state.

use super::*;

impl AssetRegistry {
    /// Lets go of an asset: it stays while anything else holds it, and its id with it.
    ///
    /// The world stops keeping it, and **whatever else holds it still does** (an entity drawn with
    /// a mesh or a material, a material using an image). When the last goes, the asset goes at the
    /// next frame's edge and the id is refused from then on; see [`held`]. So a script can copy a
    /// material, put it on an entity and let go at once, and it lasts as long as the entity.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetReleased`] for an id already let go of, and
    /// [`AbyssError::AssetNotFound`] for one this world never gave out.
    pub fn release(&mut self, id: u64) -> AbyssResult<()> {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.release(id),
            Some(AssetKind::Material) => self.materials.release(id),
            Some(AssetKind::Image) => self.images.release(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.release(id),
            Some(AssetKind::Shader) => self.shaders.release(id),
            Some(AssetKind::Clip) => self.clips.release(id),
            Some(AssetKind::Audio) => self.audio.release(id),
            None => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// One more hold of a material, of either kind.
    pub(super) fn hold_material(&mut self, id: u64) {
        match AssetKind::of(id) {
            Some(AssetKind::Material) => self.materials.hold(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.hold(id),
            _ => {}
        }
    }

    /// The material standing for the material file at `path`, which is not there: drawn magenta
    /// and unlit, whatever the light, so what is drawn with it is seen to miss its material rather
    /// than not drawn at all; and known by the file's path, so a scene saves it as it named it, and
    /// the file put back is read into it ([`reload_material`](Self::reload_material)). One for
    /// each path, held again by each who asks.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path that is no material file's, and
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn missing_material(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if !material_file::is_material_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!("`{path}` is no material file")));
        }
        if let Some(&found) = self.loaded_materials.get(path)
            && self.missing_materials.contains(&found)
        {
            self.hold_material(found);
            return Ok(found);
        }

        let spec = MaterialSpec {
            base_color: [1.0, 0.0, 1.0, 1.0],
            unlit: true,
            ..MaterialSpec::default()
        };
        let id = self.create_material(world, &spec)?;
        self.paths.insert(id, path.to_owned());
        self.loaded_materials.insert(path.to_owned(), id);
        self.missing_materials.insert(id);
        Ok(id)
    }

    /// Has each material read from a material file at `path`, or in a folder there, stand for a
    /// file that is not there any more, as the editor deleted it: what was drawn with it is drawn
    /// with the [`missing_material`](Self::missing_material) of its path, which the world holds in
    /// its place; one a snapshot put back later follows it there too. Says how many.
    pub fn mark_missing(&mut self, world: &mut World, path: &str) -> u32 {
        let inside = |file: &str| {
            file.strip_prefix(path).is_some_and(|rest| rest.is_empty() || rest.starts_with('/'))
        };
        let gone: Vec<(String, u64)> = self
            .loaded_materials
            .iter()
            .filter(|(file, id)| {
                material_file::is_material_file(file)
                    && inside(file)
                    && !self.missing_materials.contains(id)
            })
            .map(|(file, &id)| (file.clone(), id))
            .collect();

        let mut count = 0;
        for (file, id) in gone {
            let Ok(was) = self.any_material(id) else {
                continue;
            };
            self.forget_path(id);
            self.material_files.remove(&id);
            let Ok(made) = self.missing_material(world, &file) else {
                continue;
            };
            let Ok(now) = self.any_material(made) else {
                continue;
            };
            repoint(world, &was, &now);

            for (_, _, to) in &mut self.replaced_materials {
                if *to == id {
                    *to = made;
                }
            }
            self.replaced_materials.push((id, ReplacedMaterial::of(&was), made));
            while self.is_held(id) && self.release(id).is_ok() {}
            count += 1;
        }
        count
    }

    /// Moves what the world loaded from `from` to `to`, as the editor renamed or moved it: a file,
    /// or a folder and everything in it, and a model's parts with the model
    /// (`models/a.gltf#Mesh0`); or a model's clip renamed (`models/a.gltf#Take 001` to
    /// `models/a.gltf#Walk`), its copy for an additive layer with it. Each keeps its id, and is
    /// named, written and changed by the path it is at now, so an entity drawn with a material
    /// renamed says its new name, a scene saves it, and an edit of it is written into the file
    /// where it is. A game's shaders, named under their own folder, move with `shaders`, and
    /// nothing else does then. Says how many moved.
    pub fn move_paths(&mut self, from: &str, to: &str, shaders: bool) -> u32 {
        let moved = |path: &str| -> Option<String> {
            let rest = path.strip_prefix(from)?;
            (rest.is_empty()
                || rest.starts_with('/')
                || rest.starts_with('#')
                || rest.starts_with('\0'))
            .then(|| format!("{to}{rest}"))
        };
        let ours = |id: u64| (AssetKind::of(id) == Some(AssetKind::Shader)) == shaders;

        let mut count = 0;
        for (&id, path) in &mut self.paths {
            if ours(id)
                && let Some(now) = moved(path)
            {
                *path = now;
                count += 1;
            }
        }

        let tables = if shaders {
            vec![&mut self.loaded_shaders]
        } else {
            vec![
                &mut self.loaded_meshes,
                &mut self.loaded_materials,
                &mut self.loaded_images,
                &mut self.loaded_clips,
                &mut self.loaded_audio,
            ]
        };
        for table in tables {
            let went: Vec<(String, String)> = table
                .keys()
                .filter_map(|path| moved(path).map(|now| (path.clone(), now)))
                .collect();
            for (was, now) in went {
                if let Some(id) = table.remove(&was) {
                    table.insert(now, id);
                }
            }
        }
        count
    }

    /// Moves whatever is drawn with a material a material file's was, before a reload made the
    /// file's another, onto the file's as it is now, the world's hold of the old one with it: for
    /// what a snapshot put back (Stop's, an undo's) that kept the old one, which would otherwise
    /// draw on with its path forgotten, as a material created in the world.
    pub fn follow_replaced(&mut self, world: &mut World) {
        for (was, from, now) in self.replaced_materials.clone() {
            let Ok(to) = self.any_material(now) else {
                continue;
            };
            repoint_from(world, from, &to);

            while self.is_held(was) && self.release(was).is_ok() {
                match AssetKind::of(now) {
                    Some(AssetKind::Material) => self.materials.hold(now),
                    Some(AssetKind::ShaderMaterial) => self.shaded.hold(now),
                    _ => {}
                }
            }
        }
    }

    /// Drops every asset let go of that nothing holds any more, and forgets what was kept about it.
    ///
    /// Called as a frame is ticked over, after every command buffer has been applied: see
    /// [`held`] for why not at the release itself.
    pub fn retire(&mut self) {
        let gone: Vec<u64> = self
            .meshes
            .retire()
            .into_iter()
            .chain(self.materials.retire())
            .chain(self.images.retire())
            .chain(self.shaded.retire())
            .chain(self.shaders.retire())
            .chain(self.clips.retire())
            .chain(self.audio.retire())
            .collect();

        for id in gone {
            if let Some(relative) = self.relatives.remove(&id) {
                let _ = self.clips.release(relative);
            }
            for image in self.clip_images.remove(&id).unwrap_or_default() {
                let _ = self.images.release(image);
            }
            if let Some(clip) = self.frame_clips.remove(&id) {
                self.retired_frames.push(clip);
            }
            if AssetKind::of(id) == Some(AssetKind::Audio)
                && let Some(path) = self.paths.get(&id)
            {
                self.retired_audio.push(path.clone());
            }
            self.forget_path(id);
            self.material_sources.remove(&id);
            self.material_files.remove(&id);
            self.runs.remove(&id);
            self.shader_imports.remove(&id);
            self.layouts.remove(&id);
            self.asked_colors.remove(&id);
            self.render_textures.remove(&id);
            self.image_samplings.remove(&id);
            self.from_imports.remove(&id);
            self.waiting_imports.remove(&id);
            self.reading_meshes.remove(&id);
            self.failed_meshes.remove(&id);
            self.awaiting_images.remove(&id);
            self.clip_loops.remove(&id);
            self.clip_events.remove(&id);
            self.reading_clips.remove(&id);
            self.failed_clips.remove(&id);
            self.mesh_skins.remove(&id);
            self.reading_audio.remove(&id);
            self.failed_audio.remove(&id);
            self.forget_localized(id);

            if let Some(name) = self.named_meshes.remove(&id) {
                self.mesh_names.remove(&name);
            }
        }
    }

    /// Which ids the world keeps now, with a handle to each so none can go before
    /// [`restore_holds`](Self::restore_holds) puts them back.
    pub fn holds(&self) -> AssetHolds {
        AssetHolds {
            meshes: self.meshes.holds(),
            materials: self.materials.holds(),
            images: self.images.holds(),
            shaders: self.shaders.holds(),
            shaded: self.shaded.holds(),
            clips: self.clips.holds(),
            audio: self.audio.holds(),
        }
    }

    /// Keeps exactly what [`holds`](Self::holds) listed: what was let go of since is kept again,
    /// and what was asked for since is let go of - and goes, once nothing holds it.
    pub fn restore_holds(&mut self, holds: &AssetHolds) {
        self.meshes.restore(&holds.meshes);
        self.materials.restore(&holds.materials);
        self.images.restore(&holds.images);
        self.shaders.restore(&holds.shaders);
        self.shaded.restore(&holds.shaded);
        self.clips.restore(&holds.clips);
        self.audio.restore(&holds.audio);
    }

    /// Whether an id is one the world keeps, rather than one let go of that is still in use.
    pub fn is_held(&self, id: u64) -> bool {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.is_held(id),
            Some(AssetKind::Material) => self.materials.is_held(id),
            Some(AssetKind::Image) => self.images.is_held(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.is_held(id),
            Some(AssetKind::Shader) => self.shaders.is_held(id),
            Some(AssetKind::Clip) => self.clips.is_held(id),
            Some(AssetKind::Audio) => self.audio.is_held(id),
            None => false,
        }
    }

    /// How many loads the world keeps an id for: one for each not given back; none for one let
    /// go of, or never given out.
    pub fn holds_of(&self, id: u64) -> u32 {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.holds_of(id),
            Some(AssetKind::Material) => self.materials.holds_of(id),
            Some(AssetKind::Image) => self.images.holds_of(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.holds_of(id),
            Some(AssetKind::Shader) => self.shaders.holds_of(id),
            Some(AssetKind::Clip) => self.clips.holds_of(id),
            Some(AssetKind::Audio) => self.audio.holds_of(id),
            None => 0,
        }
    }

    /// What file an asset was loaded from, or `""` for one that was created rather than loaded.
    ///
    /// The empty string is a fact and not a failure: a mesh built from vertex data a caller
    /// supplied came from no file, and saying so is what lets a scene decide between writing a
    /// path and writing a name. An id naming nothing at all is still an error.
    pub fn asset_path(&self, id: u64) -> AbyssResult<&str> {
        self.exists(id)?;
        // A clip's relative version was loaded from the clip's own path.
        let path = self.paths.get(&id).map(String::as_str).unwrap_or_default();
        Ok(path.strip_suffix(clips::RELATIVE).unwrap_or(path))
    }

    /// Checks that an id names something this registry holds.
    pub(super) fn exists(&self, id: u64) -> AbyssResult<()> {
        let (found, missing) = match AssetKind::of(id) {
            Some(AssetKind::Mesh) => (self.meshes.contains(id), self.meshes.missing(id)),
            Some(AssetKind::Material) => (self.materials.contains(id), self.materials.missing(id)),
            Some(AssetKind::Image) => (self.images.contains(id), self.images.missing(id)),
            Some(AssetKind::ShaderMaterial) => (self.shaded.contains(id), self.shaded.missing(id)),
            Some(AssetKind::Shader) => (self.shaders.contains(id), self.shaders.missing(id)),
            Some(AssetKind::Clip) => (self.clips.contains(id), self.clips.missing(id)),
            Some(AssetKind::Audio) => (self.audio.contains(id), self.audio.missing(id)),
            None => (false, AbyssError::AssetNotFound(id)),
        };

        if found { Ok(()) } else { Err(missing) }
    }

    /// Whether an id was given out and has since gone.
    pub(super) fn gone(&self, id: u64) -> bool {
        match AssetKind::of(id) {
            Some(AssetKind::Mesh) => self.meshes.gone(id),
            Some(AssetKind::Material) => self.materials.gone(id),
            Some(AssetKind::Image) => self.images.gone(id),
            Some(AssetKind::ShaderMaterial) => self.shaded.gone(id),
            Some(AssetKind::Shader) => self.shaders.gone(id),
            Some(AssetKind::Clip) => self.clips.gone(id),
            Some(AssetKind::Audio) => self.audio.gone(id),
            None => false,
        }
    }

    /// How many images have ids now.
    pub fn image_count(&self) -> u32 {
        self.images.len() as u32
    }

    /// How far along an asset's load is.
    ///
    /// An id the engine created rather than loaded (a material, a mesh from vertex data) is
    /// [`AssetState::NotLoaded`]: nothing is on its way.
    ///
    /// **Which list an id belongs to is read off the id**, by its range, so a mesh and a material
    /// never answer for each other.
    pub fn state(&self, world: &World, id: u64) -> AbyssResult<AssetState> {
        let Some(server) = world.get_resource::<AssetServer>() else {
            return Err(AbyssError::AssetsNotEnabled);
        };

        // Gone is a state rather than an error here, because this is the call that answers "is it
        // still there": a game streaming a level out polls it and should not have to catch.
        if self.gone(id) {
            return Ok(AssetState::Unloaded);
        }

        if self.missing_materials.contains(&id) {
            return Ok(AssetState::Missing);
        }

        // `get_load_state` answers `None` for a handle the server has never been asked about,
        // which is every created asset - and a missing answer is "nothing is coming" either way,
        // so inventing a busier state than the truth would leave a caller waiting.
        let found = match AssetKind::of(id) {
            // An import is read the moment it is asked for, or swapped in once its source landed.
            Some(AssetKind::Image) if self.from_imports.contains(&id) => {
                self.image(id)?;
                Some(LoadState::Loaded)
            }
            // One inside a model, waiting for its model's import to land.
            Some(AssetKind::Image) if self.awaiting_images.contains(&id) => {
                self.image(id)?;
                Some(LoadState::Loading)
            }
            // A cubemap or a 3D texture is put in its handle from its import or a pack once either
            // is in hand, and never asked of the server, which has not heard of the handle (see
            // `load_cubemap` and `load_volume`).
            // A render texture's picture is made at once, as its file is read: there once it is in
            // the collection, which the server never hears of (`super::render_textures`).
            Some(AssetKind::Image)
                if self.is_cubemap(id) || self.is_volume(id) || self.is_render_texture(id) =>
            {
                let handle = self.image(id)?;
                world
                    .get_resource::<Assets<Image>>()
                    .is_some_and(|images| images.contains(handle.id()))
                    .then_some(LoadState::Loaded)
            }
            Some(AssetKind::Image) => server.get_load_state(self.image(id)?.id()),
            // A material is one of two things, and the id alone cannot tell them apart - so this
            // asks what the material was made from rather than what kind its number says. One was
            // built in memory from values the caller gave and has never been in flight; the other
            // is a model's, and what is in flight is the model's **import**, not the material,
            // because the material itself exists from the moment it was asked for.
            // One read out of a material file was read the moment it was asked for.
            Some(AssetKind::Material) => match self.material_sources.get(&id) {
                Some(MaterialSource::Imported { arrival, .. }) => match arrival {
                    Arrival::Waiting => Some(LoadState::Loading),
                    Arrival::Described(_) => Some(LoadState::Loaded),
                    Arrival::Failed => return Ok(AssetState::Failed),
                },
                Some(MaterialSource::Created(_)) if self.material_files.contains_key(&id) => {
                    Some(LoadState::Loaded)
                }
                Some(MaterialSource::Created(_)) => None,
                None => return Err(AbyssError::AssetNotFound(id)),
            },
            // One asked for from an import is on its way until it is read, and has failed if it
            // could not be; one whose import landed is the import, whatever its source did.
            Some(AssetKind::Mesh) if self.reading_meshes.contains(&id) => {
                self.mesh(id)?;
                Some(LoadState::Loading)
            }
            Some(AssetKind::Mesh) if self.failed_meshes.contains(&id) => {
                self.mesh(id)?;
                return Ok(AssetState::Failed);
            }
            Some(AssetKind::Mesh) if self.from_imports.contains(&id) => {
                self.mesh(id)?;
                Some(LoadState::Loaded)
            }
            Some(AssetKind::Mesh) => server.get_load_state(self.mesh(id)?.id()),
            // A shader is read the moment it is asked for, so it is never on its way; a material
            // running one is made from it, never read, unless a material file said it, at once.
            Some(AssetKind::Shader) => {
                self.shaders.handle(id)?;
                Some(LoadState::Loaded)
            }
            Some(AssetKind::ShaderMaterial) => {
                self.shaded.handle(id)?;
                self.material_files.contains_key(&id).then_some(LoadState::Loaded)
            }
            // Read with its model's skins and clips; see `clips`.
            Some(AssetKind::Clip) => return self.clip_state(id),
            // Read on Bevy's IO threads; see `audio`.
            Some(AssetKind::Audio) => return self.audio_state(id),
            None => return Err(AbyssError::AssetNotFound(id)),
        };

        Ok(match found {
            Some(LoadState::Loaded) => AssetState::Loaded,
            Some(LoadState::Loading) => AssetState::Loading,
            Some(LoadState::Failed(_)) => AssetState::Failed,
            Some(LoadState::NotLoaded) | None => AssetState::NotLoaded,
        })
    }
}
