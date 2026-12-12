//! Where assets are read from (the asset folder, packages and packs) and the material files read there.

use super::*;

/// Materials as files of their own, `.mat` files in the assets; see [`material_file`].
impl AssetRegistry {
    /// Where material files are read from from now on: the world's asset root on disk.
    pub fn set_asset_folder(&mut self, folder: PathBuf) {
        self.roots.assets = folder;
    }

    /// Reads the packages from `packages` from now on: the table the world's asset server reads
    /// them through as well. See [`crate::packages`].
    pub fn set_packages(&mut self, packages: crate::packages::Packages) {
        self.roots.packages = packages;
    }

    /// The world's packages.
    pub fn packages(&self) -> &crate::packages::Packages {
        &self.roots.packages
    }

    /// Where files are read from: the asset root, the `shaders` folder and each package's.
    pub fn roots(&self) -> &crate::packages::Roots {
        &self.roots
    }

    /// Whether the file the asset path `path` names is on disk - the project's, or its package's -
    /// or there is no asset root to look in, as for a world made without one.
    pub(super) fn on_disk(&self, path: &str) -> bool {
        self.roots.assets.as_os_str().is_empty()
            || self.roots.asset_file(path).is_ok_and(|file| file.is_file())
    }

    /// Reads a material file and makes the material it says, known by the file's path from then
    /// on, so a scene writes the path and asking for the file again gives the same id.
    ///
    /// **At once**, as a shader is read: a material file is a few lines of text, and what it says -
    /// a shader, values, the paths of images - is known before anything is drawn with it. The
    /// images it names are loaded as any image is, and drawn when they arrive.
    pub(super) fn load_material_file(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        let file = self.read_material_file(path)?;
        let id = self.make_from_file(world, path, &file)?;

        self.loaded_materials.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        self.material_files.insert(id, file);
        Ok(id)
    }

    /// What the material file at `path` under the asset root says, or, for a material an importer
    /// made, the file the editor keeps it as.
    pub(super) fn read_material_file(&self, path: &str) -> AbyssResult<MaterialFile> {
        validate_path(path)?;

        let file = match self.material_imports.get(path) {
            Some(kept) => kept.clone(),
            None => self.roots.asset_file(path)?,
        };
        let text = std::fs::read_to_string(&file).map_err(|error| {
            AbyssError::InvalidMaterial(format!(
                "`{path}` cannot be read from {}: {error}",
                file.display()
            ))
        })?;

        MaterialFile::parse(path, &text)
    }

    /// Makes the material a file says, under a new id with no path; the caller gives it one.
    pub(super) fn make_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
    ) -> AbyssResult<u64> {
        match file.shader_in(&self.index) {
            None => {
                let spec = self.standard_from_file(world, path, file)?;
                self.create_material(world, &spec)
            }
            Some(shader) => {
                let (built, shader) = self.shaded_from_file(world, path, file, &shader)?;
                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let id = self.shaded.insert(materials.add(built));

                self.runs.insert(id, shader);
                Ok(id)
            }
        }
    }

    /// Bevy's own surface as a file says it, the images it names loaded: the colors as their
    /// format says, and the rest - numbers a shader reads, not colors - as they are.
    pub(super) fn standard_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
    ) -> AbyssResult<MaterialSpec> {
        let (mut spec, [base, emissive, metallic_roughness, normal_map, occlusion]) =
            file.standard(path, &self.index)?;

        spec.base_color_texture = self.file_image(world, base, ImportColor::AsFormat)?;
        spec.emissive_texture = self.file_image(world, emissive, ImportColor::AsFormat)?;
        spec.metallic_roughness_texture =
            self.file_image(world, metallic_roughness, ImportColor::Linear)?;
        spec.normal_map_texture = self.file_image(world, normal_map, ImportColor::Linear)?;
        spec.occlusion_texture = self.file_image(world, occlusion, ImportColor::Linear)?;
        Ok(spec)
    }

    /// The image a material file names for a slot, loaded, or [`NO_ASSET`] for none.
    pub(super) fn file_image(
        &mut self,
        world: &mut World,
        path: Option<String>,
        color: ImportColor,
    ) -> AbyssResult<u64> {
        match path {
            None => Ok(NO_ASSET),
            Some(path) => self.fetch_image(
                world,
                &path,
                ImportSettings { color: color as u32, ..ImportSettings::NOTHING_SAID },
            ),
        }
    }

    /// A material running `shader` as a file says it, and the shader's id: the values the file
    /// gives, the rest as the shader says they start, and the images it names loaded.
    pub(super) fn shaded_from_file(
        &mut self,
        world: &mut World,
        path: &str,
        file: &MaterialFile,
        shader: &str,
    ) -> AbyssResult<(ShaderMaterial, u64)> {
        let shader = self.fetch_shader(world, shader)?;
        let layout = self.layouts.get(&shader).cloned().ok_or(AbyssError::AssetNotFound(shader))?;
        let given = file.shader_values(path, &layout.params)?;

        let mut built = ShaderMaterial::new(self.shaders.handle(shader)?, &layout);
        built.variants = self.variants_of(shader);
        built.alpha = file.shader_alpha(path)?;
        built.double_sided = file.shader_double_sided(path)?;
        built.default_prepass = default_prepass(world);

        for param in &layout.params {
            if let Some(words) = given.get(&param.name) {
                built.write(param, words);
            }
        }

        for (slot, name) in layout.textures.iter().enumerate() {
            if let Some(image) = name.as_deref().and_then(|name| file.texture_in(name, &self.index))
            {
                let image = self.fetch_image(world, &image, ImportSettings::NOTHING_SAID)?;
                let handle = self.image(image)?;

                if let Some(texture) = built.texture_mut(slot) {
                    *texture = Some(handle);
                }
            }
        }

        Ok((built, shader))
    }

    /// Rereads a material file that has been read, and returns its material's current id; `None`
    /// for a file not read yet, which is read when something asks for it.
    ///
    /// It works in place, as for a shader: everything drawn with the material shows the file's
    /// new contents, and values the file omits start at its shader's defaults. A file that
    /// switches between Bevy's own surface and a game's shader gets a new id, since those are two
    /// asset types and an id has one: a new material is made, everything drawn with the old one
    /// switches to it, and the world releases the old one, which goes once nothing else holds
    /// it. Switching from one shader to another keeps the id.
    ///
    /// # Errors
    ///
    /// As [`load_material`](Self::load_material) for a material file. A file that cannot be read
    /// leaves the material as it was, since a half-typed file is a moment in someone's editing.
    pub fn reload_material(&mut self, world: &mut World, path: &str) -> AbyssResult<Option<u64>> {
        if !material_file::is_material_file(path) && !self.material_imports.contains_key(path) {
            return Ok(None);
        }

        let Some(&id) = self.loaded_materials.get(path) else {
            return Ok(None);
        };

        let file = self.read_material_file(path)?;

        let now = match (file.shader_in(&self.index), AssetKind::of(id)) {
            (None, Some(AssetKind::Material)) => {
                let spec = self.standard_from_file(world, path, &file)?;
                self.update_material(world, id, &spec)?;
                id
            }
            (Some(shader), Some(AssetKind::ShaderMaterial)) => {
                let (built, shader) = self.shaded_from_file(world, path, &file, &shader)?;
                let handle = self.shaded.handle(id)?;

                // `get_mut`, so the handle every entity holds keeps naming it.
                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                if let Some(mut running) = materials.get_mut(&handle) {
                    *running = built;
                }

                self.runs.insert(id, shader);
                id
            }
            _ => {
                let was = self.any_material(id)?;
                let made = self.make_from_file(world, path, &file)?;
                repoint(world, &was, &self.any_material(made)?);

                // What a snapshot holds of the old one is drawn with this one when put back.
                for (_, _, now) in &mut self.replaced_materials {
                    if *now == id {
                        *now = made;
                    }
                }
                self.replaced_materials.push((id, ReplacedMaterial::of(&was), made));

                self.forget_path(id);
                self.material_files.remove(&id);
                // The world's hold, if it still has one; whatever else holds it still does.
                let _ = self.release(id);

                self.loaded_materials.insert(path.to_owned(), made);
                self.paths.insert(made, path.to_owned());
                made
            }
        };

        self.material_files.insert(now, file);
        // A file back where one was missing is the material again.
        self.missing_materials.remove(&id);
        self.missing_materials.remove(&now);
        Ok(Some(now))
    }

    /// A material as a material file says it: its shader, every value it has now, and the images
    /// its slots hold by their paths.
    ///
    /// For a material read out of a file, what that file said that the shader does not take is
    /// kept; for any other - a glTF's, or one made in code - the text is what a new file for it
    /// would say. An image made from pixels has no path, and its slot is written empty.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no
    /// material, and [`AbyssError::AssetNotReady`] for a glTF's whose file has not arrived.
    pub fn material_file_text(&mut self, world: &World, id: u64) -> AbyssResult<String> {
        let mut file = self.material_files.get(&id).cloned().unwrap_or_default();

        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) {
            let handle = self.shaded.handle(id)?;
            let shader = self.shader_of_any(id)?;
            let layout = self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(shader))?;
            let materials = world
                .get_resource::<Assets<ShaderMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;
            let running = materials.get(&handle).ok_or(AbyssError::AssetNotFound(id))?;

            file.set_shader(self.paths.get(&shader).map(String::as_str));
            file.set_shader_alpha(running.alpha);
            file.set_shader_double_sided(running.double_sided);

            for param in &layout.params {
                file.set_value(&param.name, material_file::value_of(param, &running.read(param)));
            }

            for (slot, name) in layout.textures.iter().enumerate() {
                if let Some(name) = name {
                    let image = running
                        .texture(slot)
                        .and_then(|texture| self.images.id_of(texture.id()))
                        .and_then(|image| self.paths.get(&image));
                    file.set_texture(name, image.map(String::as_str));
                }
            }
        } else {
            let spec = self.material_spec(world, id)?;
            let path = |image: u64| self.paths.get(&image).cloned();

            file.write_standard(
                &spec,
                [
                    path(spec.base_color_texture),
                    path(spec.emissive_texture),
                    path(spec.metallic_roughness_texture),
                    path(spec.normal_map_texture),
                    path(spec.occlusion_texture),
                ],
            );
        }

        file.name_by_id(&self.index);
        Ok(file.to_text())
    }

    /// Says where every file the engine may be asked for by its identity is now; see
    /// [`index`]. Replaces what it was told before.
    pub fn use_asset_index(&mut self, index: AssetIndex) {
        self.index = index;
    }

    /// The `.abymat` the material file at `path` packs into, every file it names by its identity;
    /// a game's shader's values laid out as the shader file says now. See [`material_binary`].
    ///
    /// # Errors
    ///
    /// As [`material_binary::pack`], and [`AbyssError::InvalidMaterial`] or
    /// [`AbyssError::InvalidShader`] for a material file or a shader file that cannot be read.
    pub fn pack_material(&self, path: &str) -> AbyssResult<Vec<u8>> {
        let file = self.read_material_file(path)?;
        let layout = match file.shader_in(&self.index) {
            None => None,
            Some(shader) => {
                let source = crate::shading::read(&self.roots, &shader)?;
                Some(crate::shading::layout::read(&source)?)
            }
        };
        material_binary::pack(&file, path, &self.index, layout.as_ref())
    }

    /// Makes the material a packed `.abymat` says, under a new id with no path: each file it names
    /// found by its identity, its images loaded as a material file's are, and a game's shader's
    /// values its block as packed - or carried by name into the shader as it is, if it has changed
    /// since. See [`material_binary`].
    ///
    /// # Errors
    ///
    /// As [`material_binary::read`], and [`AbyssError::InvalidMaterial`] for an identity the index
    /// does not know.
    pub fn load_packed_material(&mut self, world: &mut World, bytes: &[u8]) -> AbyssResult<u64> {
        let packed = material_binary::read(bytes)?;

        match &packed {
            material_binary::PackedMaterial::Standard { spec, textures, labels } => {
                let paths = textures
                    .iter()
                    .zip(labels.iter())
                    .map(|(id, label)| {
                        id.map(|id| {
                            known_path(&self.index, id).map(|path| piece_of(path, label.as_deref()))
                        })
                        .transpose()
                    })
                    .collect::<AbyssResult<Vec<_>>>()?;
                let [base, emissive, metallic_roughness, normal_map, occlusion] =
                    <[Option<String>; 5]>::try_from(paths).expect("five slots");

                let mut spec = *spec;
                spec.base_color_texture = self.file_image(world, base, ImportColor::AsFormat)?;
                spec.emissive_texture = self.file_image(world, emissive, ImportColor::AsFormat)?;
                spec.metallic_roughness_texture =
                    self.file_image(world, metallic_roughness, ImportColor::Linear)?;
                spec.normal_map_texture =
                    self.file_image(world, normal_map, ImportColor::Linear)?;
                spec.occlusion_texture = self.file_image(world, occlusion, ImportColor::Linear)?;
                self.create_material(world, &spec)
            }
            material_binary::PackedMaterial::Shaded {
                shader,
                alpha,
                double_sided,
                textures,
                ..
            } => {
                let shader_path = known_path(&self.index, *shader)?;
                let in_folder =
                    crate::packages::shader_in(&shader_path).unwrap_or_else(|| shader_path.clone());
                let shader = self.fetch_shader(world, &in_folder)?;
                let layout =
                    self.layouts.get(&shader).cloned().ok_or(AbyssError::AssetNotFound(shader))?;

                let mut built = ShaderMaterial::new(self.shaders.handle(shader)?, &layout);
                built.variants = self.variants_of(shader);
                built.alpha = *alpha;
                built.double_sided = *double_sided;
                built.default_prepass = default_prepass(world);
                let words = packed.values_for(&layout).expect("a game's shader's values");
                for (vector, four) in built.values.iter_mut().zip(words.chunks(4)) {
                    *vector = bevy_math::UVec4::new(four[0], four[1], four[2], four[3]);
                }

                for (named, id) in textures {
                    let (name, label) = match named.split_once('#') {
                        Some((name, label)) => (name, Some(label)),
                        None => (named.as_str(), None),
                    };
                    if let Some(slot) = layout.texture(name) {
                        let path = piece_of(known_path(&self.index, *id)?, label);
                        let image = self.fetch_image(world, &path, ImportSettings::NOTHING_SAID)?;
                        let handle = self.image(image)?;
                        if let Some(texture) = built.texture_mut(slot) {
                            *texture = Some(handle);
                        }
                    }
                }

                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let id = self.shaded.insert(materials.add(built));
                self.runs.insert(id, shader);
                Ok(id)
            }
        }
    }

    /// Where each file it has been told of is; see [`use_asset_index`](Self::use_asset_index).
    pub fn asset_index(&self) -> &AssetIndex {
        &self.index
    }
}
