//! Images: loaded by path, imported, cubemaps and volumes, and made in code.

use super::*;

impl AssetRegistry {
    /// The image of one of the engine's shapes, made and named the first time it is asked for and
    /// the same one after that; see [`crate::sprite::Shape`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn shape_image(
        &mut self,
        world: &mut World,
        shape: crate::sprite::Shape,
    ) -> AbyssResult<u64> {
        if let Some(made) = self.image_by_name(shape.name()) {
            // Let go of since, as a primitive's mesh can be, and still drawn: kept for good again.
            self.images.keep(made);
            return Ok(made);
        }

        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.add(shape.image());

        // One unit across, as the engine's cube and quad are.
        if let Some(mut sheets) = world.get_resource_mut::<crate::sprite::sheet::SpriteSheets>() {
            sheets.name_made(handle.id(), shape.size().0 as f32);
        }

        let id = self.images.insert(handle);
        self.image_names.insert(shape.name().to_owned(), id);
        self.named_images.insert(id, shape.name().to_owned());
        Ok(id)
    }

    /// The image a name refers to, if one of the engine's shapes was made with it.
    pub fn image_by_name(&self, name: &str) -> Option<u64> {
        self.image_names.get(name).copied()
    }

    /// What an image is called: the name of the engine's shape it is, if it is one.
    pub fn image_name(&self, id: u64) -> Option<&str> {
        self.named_images.get(&id).map(String::as_str)
    }

    /// The id a caller holds for an image's handle, if the engine made or loaded it.
    pub fn image_id(&self, handle: &Handle<Image>) -> Option<u64> {
        self.images.id_of(handle.id())
    }

    /// Starts loading an image from a file and returns the id it will be known by.
    ///
    /// **It returns before the file is read:** `AssetServer::load` hands back a handle at once and
    /// reads on a task pool, so the id is usable at once (a material can reference it, an entity be
    /// spawned with it) while [`AssetRegistry::state`] says whether anything is in it. Blocking
    /// would stall a frame on a disk.
    ///
    /// The same path twice is the same id and one load, or there would be two of everything
    /// downstream: panel entries, GPU textures, and a thing unequal to itself.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_image(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_image_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// An image as something the registry loads for itself asks for it - a material file's - which
    /// adds no hold to one loaded already: the material holds it with a handle of its own.
    pub(super) fn fetch_image(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        match self.loaded_images.get(path) {
            Some(&found) => Ok(found),
            None => self.load_image_with(world, path, settings),
        }
    }

    /// Starts loading an image, reading it the way the file says it should be read.
    ///
    /// Everything [`load_image`](Self::load_image) says holds, and the settings are the file's own
    /// rather than this caller's - see [`crate::import`] for why that distinction is what makes
    /// per-load settings safe here at all. Where the project has said how the file is read
    /// ([`use_image_settings`](Self::use_image_settings)), its source is read so whatever the
    /// caller gave, but for what its numbers are read as where the caller asked: a material's
    /// normal map is numbers whatever its file says.
    ///
    /// # Errors
    ///
    /// As [`load_image`](Self::load_image), plus [`AbyssError::InvalidImportSettings`] for a
    /// setting this build does not name.
    pub fn load_image_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        // A 3D texture is never a flat image, here as in a built game, whose pack refuses it (see
        // `texture::read_bytes`): its source, a grid of slices, would be drawn as one picture.
        if self.imports.get(path).is_some_and(|imported| is_volume(&imported.settings)) {
            return Err(AbyssError::InvalidImage(format!(
                "{path} is imported as a 3D texture, which a Fog Volume draws; a material, a sprite \
                 or an interface draws a 2D one"
            )));
        }

        if let Some(&found) = self.loaded_images.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        // A render texture: a picture made as its file says, which no loader reads; see
        // [`render_textures`](super::render_textures).
        if crate::render_texture::is_render_texture(path) {
            return self.load_render_texture(world, path);
        }

        // Read before anything is inserted, so a setting this build does not name costs the caller
        // an error rather than an id that names a load nobody asked for.
        settings.read()?;
        let color = settings.image()?.color;

        // A localized image, showing the file it is shown in now; see [`localized`].
        if let Some(file) = self.localized_file(world, path)? {
            return self.load_localized_image(world, path, &file, color);
        }

        // Imported into the project's cache: read at once, as it is, rather than the source. A
        // cubemap's import is a sky's, never drawn flat, and kept for its sky; see `flat_import`.
        if let Some(imported) = self.flat_import(path) {
            match self.read_import(world, &imported, color) {
                Ok(image) => {
                    let mut images = world
                        .get_resource_mut::<Assets<Image>>()
                        .ok_or(AbyssError::AssetsNotEnabled)?;
                    let handle = images.add(image);
                    let id = self.images.insert(handle);

                    self.loaded_images.insert(path.to_owned(), id);
                    self.paths.insert(id, path.to_owned());
                    self.asked_colors.insert(id, color);
                    self.from_imports.insert(id);
                    return Ok(id);
                }
                // The cache lost it, or something in it cannot be read: the source still can be,
                // and the editor imports it again when it sees the cache say otherwise.
                Err(_) => {
                    self.imports.remove(path);
                    #[cfg(feature = "ui")]
                    crate::ui::sheet_image::imported(world, path, None);
                }
            }
        }

        // In a pack a built game reads, as its import: read at once, as an import is.
        if let Some(image) = self.packed_image(world, path, color)? {
            let mut images =
                world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
            let id = self.images.insert(images.add(image));

            self.loaded_images.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.asked_colors.insert(id, color);
            self.from_imports.insert(id);

            // Its slices beside it, cut as the project cut them.
            let named = format!("{path}{}", crate::sprite::sheet::PACKED);
            if let Some(slices) = self.packs.read(&named, EntryKind::SpriteSheet)?
                && world.contains_resource::<crate::sprite::sheet::SpriteSheets>()
            {
                let json = std::str::from_utf8(&slices).map_err(|_| {
                    AbyssError::InvalidPack(format!("the slices of {path} in a pack are not text"))
                })?;
                crate::sprite::sheet::use_sheet(world, path, Some(json))?;
            }
            return Ok(id);
        }

        // An image inside a model - its `#Textures/Bark` - is its model's import's, which nothing has
        // landed yet: a handle to fill in as it lands, and nothing drawn until then. A model is
        // never read from its source, so Bevy's glTF loader is not asked; nor is a noise or a packed
        // texture, whose file is settings no loader reads.
        if path.contains('#') || crate::texture::is_made(path) {
            let handle = world
                .get_resource::<Assets<Image>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.images.insert(handle);

            self.loaded_images.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.asked_colors.insert(id, color);
            self.awaiting_images.insert(id);
            return Ok(id);
        }

        let server =
            world.get_resource::<AssetServer>().ok_or(AbyssError::AssetsNotEnabled)?.clone();

        let settings = match self.image_settings.get(path) {
            Some(&own) if color == ImportColor::AsFormat => own,
            Some(&own) => ImportSettings { color: color as u32, ..own },
            None => settings,
        };
        let handle: Handle<Image> = server
            .load_builder()
            .with_settings(move |loading: &mut ImageLoaderSettings| {
                // Infallible by now: `read` refused anything this build cannot name, here and as
                // the project said how the file is read, and the settings are `Copy`, so what the
                // closure holds is that same value.
                let _ = settings.apply_to_image(loading);
            })
            .load(crate::packages::to_bevy(path));

        let id = self.images.insert(handle);

        self.loaded_images.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.asked_colors.insert(id, color);
        Ok(id)
    }

    /// Says how the project's image at `path` is read, as its import settings say: every load of it
    /// from its source from now on reads it so, whoever asks - a sprite a scene names, a frame of
    /// a clip, a material file's slot - drawn with its own filter and wrap and its colors read as
    /// it says, where it has no import to read. What a game played from its folders tells its
    /// world of each image, before anything is loaded: an image read from its source already
    /// keeps how it was read. Nothing said forgets what was.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, and
    /// [`AbyssError::InvalidImportSettings`] for settings this build does not name.
    pub fn use_image_settings(&mut self, path: &str, settings: ImportSettings) -> AbyssResult<()> {
        validate_path(path)?;
        settings.read()?;

        if settings.says_nothing() {
            self.image_settings.remove(path);
        } else {
            self.image_settings.insert(path.to_owned(), settings);
        }
        Ok(())
    }

    /// Records that the image at `path` has been imported into `artifact` with `settings`, so
    /// every load of the path reads the import, and an image already loaded from it becomes the
    /// import from now on, under its existing id.
    ///
    /// # In place
    ///
    /// The image's handle is kept, so every material drawn with it draws the import without being
    /// told. Each such material is also marked changed, since a material keeps the texture it was
    /// bound to until it is (see [`crate::paint::set_view_texture`] for the same with a camera's
    /// texture), and an import is always a texture of its own; see [`crate::texture::read`]. An
    /// image still loading from its source is swapped at the first tick after it lands, since
    /// its load would otherwise land on top of the import.
    ///
    /// Called again for the same path with new settings, it reads the same import again: a
    /// filter or aniso change is a sampler change and needs no import.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root,
    /// [`AbyssError::InvalidImportSettings`] for settings this build does not know, and
    /// [`AbyssError::InvalidImage`] for an unreadable import, which leaves the path reading its
    /// source.
    pub fn use_imported(
        &mut self,
        world: &mut World,
        path: &str,
        artifact: &std::path::Path,
        settings: ImportSettings,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        settings.read()?;

        let imported = Imported { artifact: artifact.to_owned(), settings };
        self.imports.insert(path.to_owned(), imported);

        // Its sky and its volume, first: neither import is ever a flat image's (see
        // `flat_import`), and one of another kind takes the sky or the volume drawn from the path
        // away.
        if let Some(&id) = self.loaded_cubemaps.get(path) {
            self.fill_cubemap(world, path, id);
        }
        if let Some(&id) = self.loaded_volumes.get(path) {
            self.fill_volume(world, path, id);
        }
        if self.flat_import(path).is_none() {
            if let Some(&id) = self.loaded_images.get(path) {
                let volume = is_volume(&settings);
                let kind = if volume {
                    "a 3D texture, which only a Fog Volume draws"
                } else {
                    "a Cubemap, which only a sky draws"
                };
                bevy_log::warn!(
                    "{path} is imported as {kind}: a material, a sprite or an interface drawing it \
                     is never given it"
                );

                // Its flat image emptied, as a built game never has one: its source, a grid of
                // slices, is no picture. Imported flat again, it is the import once more.
                if volume
                    && let Ok(handle) = self.image(id)
                    && let Some(mut images) = world.get_resource_mut::<Assets<Image>>()
                {
                    images.remove(handle.id());
                }
            }
            return Ok(());
        }

        if let Some(id) = self.loaded_images.get(path).copied()
            && let Err(why) = self.swap_import(world, id)
        {
            self.imports.remove(path);
            #[cfg(feature = "ui")]
            crate::ui::sheet_image::imported(world, path, None);
            return Err(why);
        }
        // And each localized image showing it, as it is now, and each image a sheet names that
        // could show it.
        self.show_localized_again(world, path);
        #[cfg(feature = "ui")]
        crate::ui::sheet_image::imported(world, path, Some((artifact, settings)));
        Ok(())
    }

    /// Records that the model at `path` has been imported into `artifact`, so every mesh of it is
    /// read from the import from now on (including meshes already requested, in place, under
    /// their ids), and every material of it takes the import's values at the next tick.
    ///
    /// # Off the main thread, and in place
    ///
    /// The meshes are read on Bevy's IO threads, all those requested from one file in a frame in
    /// one read, and each goes into the asset its id already names: every entity drawn with it
    /// draws the import without being told, and Bevy recomputes its bounds as the asset changes
    /// (bevy_camera 0.20.1, `src/visibility/mod.rs:568-591`). A mesh requested earlier draws
    /// nothing until then, since a model is never read from its source. Called again for the
    /// same path, as after a reimport with other settings, it rereads the meshes and resets the
    /// materials to the new import's values, except those someone has edited.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root or naming a mesh within
    /// a file instead of the file, and [`AbyssError::InvalidMesh`] for an import whose tables
    /// cannot be read, which leaves the path as it was.
    pub fn use_imported_model(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        if path.contains('#') {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` names a part of a file; an import is of the whole file"
            )));
        }

        crate::model::contents(artifact)?;
        self.model_imports.insert(path.to_owned(), artifact.to_owned());
        // Its materials made what the import says, at the next tick, which has the world.
        self.model_descriptions.remove(path);
        self.described_models.push(path.to_owned());
        // Its skins and clips read again, and every clip of it loaded changed in place.
        self.want_animation(path);

        let file = format!("{path}#");
        let loaded: Vec<(u64, String)> = self
            .loaded_meshes
            .iter()
            .filter_map(|(loaded, &id)| {
                loaded.strip_prefix(&file).map(|label| (id, label.to_owned()))
            })
            .collect();
        self.mesh_reads
            .entry(MeshFile::Imported(artifact.to_owned()))
            .or_default()
            .wanted
            .extend(loaded);
        Ok(())
    }

    /// Says the mesh a package's or the game's importer made, loaded by `path` - `rocks.vox#Rock`,
    /// or the file's own path for its first - is kept in `artifact`, a mesh file holding it under
    /// `label`: read out of it from now on, and read again where it is loaded, as after the file is
    /// imported again. The editor's, as each import lands.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root.
    pub fn use_imported_mesh(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
        label: &str,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        self.mesh_imports.insert(path.to_owned(), (artifact.to_owned(), label.to_owned()));
        if let Some(&id) = self.loaded_meshes.get(path) {
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Imported(artifact.to_owned()))
                .or_default()
                .wanted
                .push((id, label.to_owned()));
        }
        Ok(())
    }

    /// Says the material a package's or the game's importer made, loaded by `path` -
    /// `rocks.vox#Stone`, or the file's own path for its first - is kept as the material file
    /// `file`: read as it says from now on, and read again where it is loaded. The editor's, as each
    /// import lands.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root; what reading the file
    /// again says, for one loaded already that cannot be read.
    pub fn use_imported_material(
        &mut self,
        world: &mut World,
        path: &str,
        file: &std::path::Path,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        self.material_imports.insert(path.to_owned(), file.to_owned());
        self.reload_material(world, path).map(|_| ())
    }

    /// Lands what has been read of imported models and sets off the reads asked for since; see
    /// [`use_imported_model`](Self::use_imported_model). Called at each tick.
    pub(super) fn settle_meshes(&mut self, world: &mut World) {
        let mut read = Vec::new();
        for reads in self.mesh_reads.values_mut() {
            let done =
                reads.reading.as_mut().and_then(|(_, task)| bevy_tasks::futures::check_ready(task));
            if let Some(result) = done
                && let Some((asked, _)) = reads.reading.take()
            {
                read.push((asked, result));
            }
        }

        for (asked, result) in read {
            match result {
                Ok(meshes) => {
                    let mut meshes: HashMap<String, AbyssResult<Mesh>> =
                        meshes.into_iter().collect();
                    for (at, (id, label)) in asked.iter().enumerate() {
                        let (id, label) = (*id, label.clone());
                        // Two paths can ask for one mesh of a file, as an imported file's own path
                        // and its first mesh's do: each but the last has a copy.
                        let again = asked[at + 1..].iter().any(|(_, later)| *later == label);
                        let read =
                            if again { meshes.get(&label).cloned() } else { meshes.remove(&label) };
                        match read {
                            Some(Ok(mesh)) => self.land_mesh(world, id, mesh),
                            Some(Err(why)) => self.mesh_unread(id, &why),
                            None => self.mesh_unread(id, &AbyssError::InvalidMesh(label)),
                        }
                    }
                }
                Err(why) => {
                    for (id, _) in asked {
                        self.mesh_unread(id, &why);
                    }
                }
            }
        }

        // A read for each file with something asked of it and none on its way already: what is
        // asked meanwhile waits for the next, so a file imported again is read again whole.
        let Some(pool) = bevy_tasks::IoTaskPool::try_get() else {
            return;
        };
        for (file, reads) in &mut self.mesh_reads {
            if reads.reading.is_some() || reads.wanted.is_empty() {
                continue;
            }

            // Each mesh once, however many times it was asked for before the read set off.
            let mut asked = std::mem::take(&mut reads.wanted);
            asked.sort_by_key(|(id, _)| *id);
            asked.dedup_by_key(|(id, _)| *id);
            let labels: Vec<String> = asked.iter().map(|(_, label)| label.clone()).collect();
            let task = match file {
                MeshFile::Imported(artifact) => {
                    let artifact = artifact.clone();
                    pool.spawn(async move { crate::model::read_meshes(&artifact, &labels) })
                }
                // The pack's entry read on the IO thread too, made whole there, and its meshes
                // read out of it as out of a file.
                MeshFile::Packed(name) => {
                    let found =
                        self.packs.named(name).map(|(pack, entry)| (pack.clone(), entry.clone()));
                    let name = name.clone();
                    pool.spawn(async move {
                        let (pack, entry) = found.ok_or_else(|| {
                            AbyssError::InvalidMesh(format!("{name} is in no pack mounted now"))
                        })?;
                        let bytes = pack.read(&entry)?;
                        crate::model::read_meshes_from(std::path::Path::new(&name), bytes, &labels)
                    })
                }
            };
            reads.reading = Some((asked, task));
        }
    }

    /// Puts mesh `id`'s import in place.
    pub(super) fn land_mesh(&mut self, world: &mut World, id: u64, mesh: Mesh) {
        let Ok(handle) = self.mesh(id) else {
            return;
        };
        let Some(mut meshes) = world.get_resource_mut::<Assets<Mesh>>() else {
            return;
        };

        match meshes.insert(handle.id(), mesh) {
            Ok(_) => {
                self.reading_meshes.remove(&id);
                self.failed_meshes.remove(&id);
                self.from_imports.insert(id);
            }
            Err(why) => self.mesh_unread(id, &AbyssError::InvalidMesh(why.to_string())),
        }
    }

    /// Says a mesh's import could not be read: one with nothing read yet has failed, and one read
    /// from an import before keeps what it was.
    pub(super) fn mesh_unread(&mut self, id: u64, why: &AbyssError) {
        let path = self.paths.get(&id).map_or("a mesh", String::as_str);
        bevy_log::warn!(
            "{path} could not be read from its import, so {}: {why}",
            if self.reading_meshes.contains(&id) {
                "it is not drawn"
            } else {
                "it is drawn as it was"
            }
        );

        if self.reading_meshes.remove(&id) {
            self.failed_meshes.insert(id);
        }
    }

    /// Swaps any image whose import landed while its source was still being read, now that the
    /// source has, and lands what has been read of imported models. Called at each tick.
    pub fn settle_imports(&mut self, world: &mut World) {
        self.settle_meshes(world);
        self.settle_animations(world);
        self.settle_frames(world);
        self.settle_audio(world);
        self.settle_controllers(world);
        self.settle_render_textures(world);
        self.settle_terrains(world);
        #[cfg(feature = "video")]
        self.settle_videos(world);
        self.settle_localized(world);

        for model in std::mem::take(&mut self.described_models) {
            self.describe_materials(world, &model);
        }

        let waiting: Vec<u64> = self.waiting_imports.keys().copied().collect();

        for id in waiting {
            let Ok(handle) = self.image(id) else {
                self.waiting_imports.remove(&id);
                continue;
            };

            if source_loading(world, &handle) {
                continue;
            }

            if let Some(image) = self.waiting_imports.remove(&id) {
                // Read already, when it landed: what is left cannot fail but for a world with no
                // images, which has nothing to draw it with either.
                let _ = self.land_import(world, id, &handle, image);
            }
        }
    }

    /// An import read as an image, its numbers read as `color` asks or as it was imported.
    ///
    /// Its compressed formats are the ones the GPU says it samples, which Bevy's renderer records
    /// beside its device as it starts (bevy_render 0.20.1, `src/settings.rs:192-200`). A world with
    /// no renderer has no GPU to refuse one, and reads them all: the `NONE` it records for Bevy's
    /// loader is only for want of a device to ask (see `crate::render`).
    pub(super) fn read_import(
        &self,
        world: &World,
        imported: &Imported,
        color: ImportColor,
    ) -> AbyssResult<Image> {
        let (srgb, sampler, formats) = Self::import_reading(world, imported.settings, color)?;
        crate::texture::read(&imported.artifact, srgb, sampler, formats)
    }

    /// How an import made with `settings` is read when `color` is asked for: whether its colors
    /// are sRGB, how it is sampled, and which compressed formats the GPU takes.
    pub(super) fn import_reading(
        world: &World,
        settings: ImportSettings,
        color: ImportColor,
    ) -> AbyssResult<(bool, bevy_image::ImageSamplerDescriptor, CompressedImageFormats)> {
        let wanted = settings.image()?;
        let srgb = match color {
            ImportColor::AsFormat => wanted.srgb(),
            ImportColor::Srgb => true,
            ImportColor::Linear => false,
        };
        let formats = if world.contains_resource::<RenderDevice>() {
            world
                .get_resource::<CompressedImageFormatSupport>()
                .map_or(CompressedImageFormats::NONE, |support| support.0)
        } else {
            CompressedImageFormats::all()
        };

        Ok((srgb, wanted.sampler(), formats))
    }

    /// What `path` is imported as in the project's cache, for what draws it as a flat image: none
    /// for a cubemap's import, which is a sky's six faces, or a 3D texture's. It stays in
    /// [`imports`](Self) for the sky or the volume; a flat image's load of the path reads its
    /// source instead.
    pub(super) fn flat_import(&self, path: &str) -> Option<Imported> {
        self.imports
            .get(path)
            .filter(|imported| {
                imported.settings.image().map(|wanted| wanted.texture_type)
                    != Ok(crate::import::ImportTextureType::Cubemap)
                    && !is_volume(&imported.settings)
            })
            .cloned()
    }

    /// Starts loading the cubemap the image at `path` is imported as, a sky's six faces, and
    /// returns the id it is known by: its own, apart from the flat image the same path is, so a
    /// material drawing the file and a sky drawing its cubemap never take each other's texture.
    ///
    /// **Only an import is read**: the one in the project's cache, or a pack's, at once; one made
    /// later, or made again, as it lands ([`use_imported`](Self::use_imported)). A source is a flat
    /// image, never read for it, so until a cubemap is in hand, or where the import is of another
    /// Texture Type, the id names nothing in the world and nothing is drawn with it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_cubemap(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if let Some(&found) = self.loaded_cubemaps.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.reserve_handle();
        let lights = [images.reserve_handle(), images.reserve_handle()];
        if let Some(mut kept) = world.get_resource_mut::<crate::skybox::SkyLights>() {
            kept.keep(&handle, lights.clone());
        }
        let id = self.images.insert(handle);
        self.loaded_cubemaps.insert(path.to_owned(), id);
        self.sky_lights.insert(id, lights);
        self.paths.insert(id, path.to_owned());
        self.fill_cubemap(world, path, id);
        Ok(id)
    }

    /// Whether image `id` is a cubemap [`load_cubemap`](Self::load_cubemap) gave.
    pub fn is_cubemap(&self, id: u64) -> bool {
        self.loaded_cubemaps.values().any(|&found| found == id)
    }

    /// Starts loading the 3D texture the image at `path` is imported as, and returns the id it is
    /// known by: its own, apart from the flat image the same path is, as a cubemap's is
    /// ([`load_cubemap`](Self::load_cubemap)), so a material drawing the file and a fog volume
    /// drawing its slices never take each other's texture.
    ///
    /// **Only an import is read**, the project cache's or a pack's, as for a cubemap: a source is a
    /// flat picture of a grid of slices, never read for it, so until a 3D texture is in hand, or
    /// where the import is a flat one, the id names nothing in the world and nothing is drawn with
    /// it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_volume(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;
        if let Some(&found) = self.loaded_volumes.get(path) {
            self.images.hold(found);
            return Ok(found);
        }

        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.reserve_handle();
        let id = self.images.insert(handle);
        self.loaded_volumes.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.fill_volume(world, path, id);
        Ok(id)
    }

    /// Whether image `id` is a 3D texture [`load_volume`](Self::load_volume) gave.
    pub fn is_volume(&self, id: u64) -> bool {
        self.loaded_volumes.values().any(|&found| found == id)
    }

    /// Puts what `path` is imported as into 3D texture `id` where it is one, and empties it where
    /// there is no import or the import is flat, which the log says.
    pub(super) fn fill_volume(&mut self, world: &mut World, path: &str, id: u64) {
        let Ok(handle) = self.image(id) else {
            return;
        };
        let read = match self.imports.get(path) {
            Some(imported) => Self::import_reading(world, imported.settings, ImportColor::AsFormat)
                .and_then(|(srgb, sampler, formats)| {
                    crate::texture::read_volume(&imported.artifact, srgb, sampler, formats)
                })
                .map(Some),
            None => self.packed_volume(world, path),
        };

        let Some(mut images) = world.get_resource_mut::<Assets<Image>>() else {
            return;
        };
        match read {
            Ok(Some(image)) => {
                let _ = images.insert(handle.id(), image);
            }
            Ok(None) => {
                images.remove(handle.id());
            }
            Err(why) => {
                images.remove(handle.id());
                bevy_log::warn!("{path} fills no volume: {why}");
            }
        }
    }

    /// The 3D texture a pack mounted holds at `path`; `None` where no pack holds the path.
    pub(super) fn packed_volume(&self, world: &World, path: &str) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (srgb, sampler, formats) =
            Self::import_reading(world, imported, ImportColor::AsFormat)?;
        crate::texture::read_volume_bytes(std::path::Path::new(path), ktx2, srgb, sampler, formats)
            .map(Some)
    }

    /// Puts what `path` is imported as into cubemap `id` where it is a cube, and the light its sky
    /// gives into that light's two cubes; and empties them where there is no import, or the import
    /// is of another Texture Type, which the log says.
    pub(super) fn fill_cubemap(&mut self, world: &mut World, path: &str, id: u64) {
        let Ok(handle) = self.image(id) else {
            return;
        };
        let (read, lit) = match self.imports.get(path) {
            Some(imported) => {
                let reading = Self::import_reading(world, imported.settings, ImportColor::AsFormat);
                let read = reading.clone().and_then(|(_, sampler, formats)| {
                    crate::texture::read_cube(&imported.artifact, sampler, formats)
                });
                let lit = reading.and_then(|(_, _, formats)| {
                    let [diffuse, specular] = crate::texture::light_maps_of(&imported.artifact);
                    let light = |at: &std::path::Path| {
                        crate::texture::read_cube(at, ImageSamplerDescriptor::linear(), formats)
                    };
                    Ok([light(&diffuse)?, light(&specular)?])
                });
                (read.map(Some), lit.map(Some))
            }
            None => (self.packed_cube(world, path), self.packed_light(world, path)),
        };

        let lights = self.sky_lights.get(&id).cloned();
        let sky = matches!(read, Ok(Some(_)));
        let Some(mut images) = world.get_resource_mut::<Assets<Image>>() else {
            return;
        };
        match read {
            Ok(Some(image)) => {
                let _ = images.insert(handle.id(), image);
            }
            Ok(None) => {
                images.remove(handle.id());
            }
            Err(why) => {
                images.remove(handle.id());
                bevy_log::warn!("{path} draws no sky: {why}");
            }
        }

        let Some(lights) = lights else {
            return;
        };
        match lit {
            Ok(Some(maps)) => {
                for (light, map) in lights.iter().zip(maps) {
                    let _ = images.insert(light.id(), map);
                }
            }
            failed => {
                for light in &lights {
                    images.remove(light.id());
                }
                // Where the sky was read, the light beside it was not: why the sky's own log says.
                if let (true, Err(why)) = (sky, failed) {
                    bevy_log::warn!("{path} lights nothing: {why}");
                }
            }
        }
    }

    /// The cubemap a pack mounted holds at `path`; `None` where no pack holds the path.
    pub(super) fn packed_cube(&self, world: &World, path: &str) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (_, sampler, formats) = Self::import_reading(world, imported, ImportColor::AsFormat)?;
        crate::texture::read_cube_bytes(std::path::Path::new(path), ktx2, sampler, formats)
            .map(Some)
    }

    /// The light a pack mounted holds beside the cubemap at `path`, its diffuse cube and its
    /// specular one; `None` where no pack holds the path's light.
    pub(super) fn packed_light(
        &self,
        world: &World,
        path: &str,
    ) -> AbyssResult<Option<[Image; 2]>> {
        let mut maps = Vec::with_capacity(2);
        for suffix in crate::texture::LIGHT_SUFFIXES {
            let entry = format!("{path}{suffix}");
            let Some(bytes) = self.packs.read(&entry, EntryKind::Image)? else {
                return Ok(None);
            };
            let (imported, ktx2) = crate::pack::image_of(&entry, &bytes)?;
            let (_, _, formats) = Self::import_reading(world, imported, ImportColor::AsFormat)?;
            maps.push(crate::texture::read_cube_bytes(
                std::path::Path::new(&entry),
                ktx2,
                ImageSamplerDescriptor::linear(),
                formats,
            )?);
        }
        Ok(maps.try_into().ok())
    }

    /// The image a pack mounted holds at `path`, read as its import is, its numbers read as `color`
    /// asks; `None` where no pack holds one.
    pub(super) fn packed_image(
        &self,
        world: &World,
        path: &str,
        color: ImportColor,
    ) -> AbyssResult<Option<Image>> {
        let Some(bytes) = self.packs.read(path, EntryKind::Image)? else {
            return Ok(None);
        };
        let (imported, ktx2) = crate::pack::image_of(path, &bytes)?;
        let (srgb, sampler, formats) = Self::import_reading(world, imported, color)?;
        crate::texture::read_bytes(std::path::Path::new(path), ktx2, srgb, sampler, formats)
            .map(Some)
    }

    /// Makes image `id` its import, in place; or, its source still being read, reads the import
    /// now - so one that cannot be read is refused now - and keeps it until the source has landed.
    pub(super) fn swap_import(&mut self, world: &mut World, id: u64) -> AbyssResult<()> {
        self.waiting_imports.remove(&id);

        let Some(path) = self.paths.get(&id).cloned() else {
            return Ok(());
        };
        let Some(imported) = self.flat_import(&path) else {
            return Ok(());
        };
        let handle = self.image(id)?;

        let color = self.asked_colors.get(&id).copied().unwrap_or_default();
        let image = self.read_import(world, &imported, color)?;

        if source_loading(world, &handle) {
            self.waiting_imports.insert(id, image);
            return Ok(());
        }

        self.land_import(world, id, &handle, image)
    }

    /// Puts an import's image in place of image `id`'s, and has everything drawn with it bound
    /// to it again.
    pub(super) fn land_import(
        &mut self,
        world: &mut World,
        id: u64,
        handle: &Handle<Image>,
        image: Image,
    ) -> AbyssResult<()> {
        world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .insert(handle.id(), image)
            .map_err(|error| AbyssError::InvalidImage(format!("image {id}: {error}")))?;
        self.from_imports.insert(id);
        self.awaiting_images.remove(&id);

        rebind_users(world, handle.id());
        Ok(())
    }

    /// The handle an image id names.
    pub fn image(&self, id: u64) -> AbyssResult<Handle<Image>> {
        self.images.handle(id)
    }

    /// Makes an image from 8-bit RGBA pixels and returns the id it is known by.
    ///
    /// A picture a game draws itself - a minimap, a noise texture, a color ramp - rather than one
    /// it reads off a disk. It is an ordinary image: a material's texture slot takes its id, and
    /// [`update_image`](Self::update_image) changes it in place for everything using it.
    ///
    /// # Errors
    ///
    /// As [`image_from_pixels`], and [`AbyssError::AssetsNotEnabled`] with no asset collections in
    /// the world.
    pub fn create_image(
        &mut self,
        world: &mut World,
        width: u32,
        height: u32,
        pixels: &[u8],
        color: ImageColor,
    ) -> AbyssResult<u64> {
        let image = image_from_pixels(width, height, pixels, color)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

        Ok(self.images.insert(images.add(image)))
    }

    /// Gives an image new pixels, in place, for every material using it.
    ///
    /// The size may change. **What the pixels are stays what the image was**: sRGB stays sRGB and
    /// linear stays linear, because the materials using it already treat it as one or the other.
    ///
    /// **An image read out of a file stops being that file's**, as a material does when it is
    /// changed: its path is dropped, so a scene does not name a file that no longer says what the
    /// image is, and loading the file again gives a fresh image.
    ///
    /// # Errors
    ///
    /// As [`image_from_pixels`]; [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`]
    /// for an id that names no image; and [`AbyssError::AssetNotReady`] for one still being read
    /// off a disk, whose bytes would land on top of the new ones a frame later.
    pub fn update_image(
        &mut self,
        world: &mut World,
        id: u64,
        width: u32,
        height: u32,
        pixels: &[u8],
    ) -> AbyssResult<()> {
        let handle = self.image(id)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

        let (color, sampler) = match images.get(&handle) {
            Some(image) if image.texture_descriptor.format.is_srgb() => {
                (ImageColor::Srgb, image.sampler.clone())
            }
            Some(image) => (ImageColor::Linear, image.sampler.clone()),
            None => return Err(AbyssError::AssetNotReady(id)),
        };

        // Built before anything is changed, so pixels of the wrong length leave the image as it
        // was. Drawn as it was: as it was told to be, mipmaps made of the new pixels, or with the
        // sampler it had, a file's point filter kept.
        let mut image = image_from_pixels(width, height, pixels, color)?;
        match self.image_samplings.get(&id) {
            Some(sampling) => image = sampling.apply(image)?,
            None => image.sampler = sampler,
        }

        // `get_mut` rather than `insert`, for the reason a material is changed that way: every
        // material using the image holds this handle, and it has to keep naming the same asset.
        if let Some(mut slot) = images.get_mut(&handle) {
            *slot = image;
        }

        // And each of those marked changed, as for an import: a material keeps the texture it was
        // bound to until it is, so the new pixels would otherwise never be drawn.
        rebind_users(world, handle.id());
        self.forget_path(id);
        Ok(())
    }

    /// Tells an image made from pixels how to be drawn: its filter, wrap and anisotropy, and
    /// mipmaps made of its pixels - kept for every pixels [`update_image`](Self::update_image)
    /// gives it after.
    ///
    /// # Errors
    ///
    /// As [`ImageSampling`] says; [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`]
    /// for an id that names no image; [`AbyssError::AssetNotReady`] for one still being read off a
    /// disk; and [`AbyssError::InvalidImage`] for one not made from pixels, a file's, whose sampler
    /// and mipmaps its import settings say.
    pub fn set_image_sampling(
        &mut self,
        world: &mut World,
        id: u64,
        sampling: ImageSampling,
    ) -> AbyssResult<()> {
        let handle = self.image(id)?;
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let Some(image) = images.get(&handle) else {
            return Err(AbyssError::AssetNotReady(id));
        };

        let format = image.texture_descriptor.format;
        if !matches!(format, TextureFormat::Rgba8UnormSrgb | TextureFormat::Rgba8Unorm)
            || self.paths.contains_key(&id)
        {
            return Err(AbyssError::InvalidImage(format!(
                "image {id} was read from a file, whose import settings say how it is drawn; only an image made from pixels is told"
            )));
        }

        // Made again from its own pixels, the top level of what it holds.
        let (width, height) = (image.width(), image.height());
        let own = (width as usize) * (height as usize) * 4;
        let pixels = image
            .data
            .as_deref()
            .and_then(|data| data.get(..own))
            .ok_or_else(|| AbyssError::InvalidImage(format!("image {id} has no pixels kept")))?
            .to_vec();
        let color = if format.is_srgb() { ImageColor::Srgb } else { ImageColor::Linear };
        let made = sampling.apply(image_from_pixels(width, height, &pixels, color)?)?;

        if let Some(mut slot) = images.get_mut(&handle) {
            *slot = made;
        }
        rebind_users(world, handle.id());
        self.image_samplings.insert(id, sampling);
        Ok(())
    }

    /// An image's pixels: its width, its height and four bytes a texel, row by row from the top
    /// left, of its first level - decoded from blocks for a compressed import, so what a texture
    /// was imported as is what is read, here and in a built game alike; see
    /// [`crate::texture::pixels_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no
    /// image; [`AbyssError::AssetNotReady`] for one still being read off a disk; and
    /// [`AbyssError::InvalidImage`] for one whose pixels are not kept in the main world.
    pub fn image_pixels(&self, world: &World, id: u64) -> AbyssResult<(u32, u32, Vec<u8>)> {
        let handle = self.image(id)?;
        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let image = images.get(&handle).ok_or(AbyssError::AssetNotReady(id))?;

        crate::texture::pixels_of(image).ok_or_else(|| {
            AbyssError::InvalidImage(format!("image {id} keeps no pixels it can be read from"))
        })
    }
}
