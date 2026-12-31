//! A model's meshes and materials, read from its import.

use super::*;

impl AssetRegistry {
    /// Starts loading a mesh from a file and returns the id it will have.
    ///
    /// A loaded mesh is an ordinary mesh: the same list, id range and attach command as one built
    /// from vertex data.
    ///
    /// # The path names a primitive, not a file
    ///
    /// A glTF holds scenes, nodes, meshes, materials and textures, so the path has a label naming
    /// the piece, `models/pyramid.gltf#Mesh0/Primitive0`, in Bevy's sub-asset syntax
    /// (bevy_gltf 0.20.1, `src/label.rs:75`). A Bevy primitive is what this engine calls a mesh: a
    /// glTF mesh may have one primitive per material, and a `Mesh3d` draws one.
    ///
    /// # It returns before the mesh is read
    ///
    /// As with [`load_image`](Self::load_image), the id is usable at once, and Bevy draws nothing
    /// for it until it is read from its model's import. A model is never read from its source,
    /// so a mesh requested before its import is reported
    /// ([`use_imported_model`](Self::use_imported_model)) waits, and one whose file is outside
    /// the asset root fails; [`state`](Self::state) tells which.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] without an asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root.
    pub fn load_mesh(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_mesh_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a mesh, reading the file the way the file says it should be read.
    ///
    /// Everything [`load_mesh`](Self::load_mesh) says holds. A model's settings are its import's,
    /// which was made as they say ([`crate::model::import`]), so they change nothing here and are
    /// only read.
    ///
    /// # Errors
    ///
    /// As [`load_mesh`](Self::load_mesh), plus [`AbyssError::InvalidImportSettings`] for a setting
    /// this build does not name.
    pub fn load_mesh_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        if let Some(&found) = self.loaded_meshes.get(path) {
            self.meshes.hold(found);
            return Ok(found);
        }

        settings.read()?;

        // Made by a package's or the game's importer, kept in a file of its own in the editor's
        // cache, and read out of it as a model's import is.
        if let Some((artifact, label)) = self.mesh_imports.get(path).cloned() {
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);
            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Imported(artifact))
                .or_default()
                .wanted
                .push((id, label));
            return Ok(id);
        }

        // Imported into the project's cache: a handle to fill in, and its mesh read out of the
        // import on Bevy's IO threads, with whatever else is asked for of the same file this frame.
        let (file, label) = path.split_once('#').unwrap_or((path, ""));
        if let Some(artifact) = self.model_imports.get(file).cloned() {
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);

            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Imported(artifact))
                .or_default()
                .wanted
                .push((id, label.to_owned()));
            self.want_skins(file);
            return Ok(id);
        }

        // One an importer made, in a pack a built game reads under its own name, `rocks.vox#Rock`,
        // or the file's own path standing for it: read out of its entry by the label it was
        // packed under.
        if let Some((_, entry)) = self.packs.named(path)
            && entry.kind == EntryKind::Mesh
            && let Some((_, packed)) = entry.name.split_once('#')
        {
            let label = packed.to_owned();
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);
            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Packed(path.to_owned()))
                .or_default()
                .wanted
                .push((id, label));
            return Ok(id);
        }

        // In a pack a built game reads, as its import: read on Bevy's IO threads, as an import is.
        if matches!(self.packs.named(file), Some((_, entry)) if entry.kind == EntryKind::Mesh) {
            let handle = world
                .get_resource::<Assets<Mesh>>()
                .ok_or(AbyssError::AssetsNotEnabled)?
                .reserve_handle();
            let id = self.meshes.insert(handle);

            self.loaded_meshes.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            self.reading_meshes.insert(id);
            self.mesh_reads
                .entry(MeshFile::Packed(file.to_owned()))
                .or_default()
                .wanted
                .push((id, label.to_owned()));
            self.want_skins(file);
            return Ok(id);
        }

        // Not imported yet: a handle to fill in as its model's import lands
        // ([`use_imported_model`](Self::use_imported_model) reads every mesh asked for of the
        // file), and nothing drawn until then. A model is never read from its source, so Bevy's
        // glTF loader is not asked. One whose file is not under the asset root has failed.
        let handle = world
            .get_resource::<Assets<Mesh>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.meshes.insert(handle);

        self.loaded_meshes.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        if self.on_disk(file) {
            self.reading_meshes.insert(id);
        } else {
            bevy_log::warn!("{path} is not drawn: {file} is not under the asset root");
            self.failed_meshes.insert(id);
        }
        Ok(id)
    }

    /// Starts loading a material from a file and returns the id it will have.
    ///
    /// A loaded material is an ordinary material: the same list, id range and attach command as
    /// one created from a [`MaterialSpec`]. The engine describes what the file says and builds
    /// the material from that description, not from Bevy's own conversion, so what the engine
    /// reports and what it draws are one value that a scene file, an inspector and the renderer
    /// cannot disagree on; what the spec cannot hold is lost (see [`MaterialSpec`]).
    ///
    /// # The path names a material inside a model
    ///
    /// `models/pyramid.gltf#Material0`, the same upstream syntax as for a mesh (bevy_gltf 0.20.1,
    /// `src/label.rs:80`): what the model's import in the project's cache says of it
    /// ([`crate::model::scene`]), as the model's prefab draws it. A model is never read from its
    /// source.
    ///
    /// # It returns before the import has landed
    ///
    /// The id is usable at once; until the import lands the surface is Bevy's default white, then
    /// it takes the import's values at the next tick, and again at each reimport.
    /// [`state`](Self::state) tells which, and [`material_spec`](Self::material_spec) refuses to
    /// describe the placeholder.
    ///
    /// # Or a material file of the game's own
    ///
    /// `materials/red.mat`, naming the shader it runs (Bevy's own surface or one in the game's
    /// `shaders` folder) and its values; see [`material_file`]. It is read at once, like a shader,
    /// and one running a shader is of [`AssetKind::ShaderMaterial`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] without an asset server, and
    /// [`AbyssError::InvalidAssetPath`] for a path that tries to leave the asset root or names
    /// neither a material file nor a model's material; for a material file,
    /// [`AbyssError::InvalidMaterial`] for one that cannot be read or holds invalid values, and
    /// the errors of loading the shader it names.
    pub fn load_material(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_material_with(world, path, ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a material, reading the file the way the file says it should be read.
    ///
    /// Everything [`load_material`](Self::load_material) says holds. **No setting a material
    /// carries changes a material**, and the settings are passed anyway, as a mesh of the same
    /// model is asked for; they are only read.
    ///
    /// # Errors
    ///
    /// As [`load_material`](Self::load_material), plus [`AbyssError::InvalidImportSettings`] for a
    /// setting this build does not name.
    pub fn load_material_with(
        &mut self,
        world: &mut World,
        path: &str,
        settings: ImportSettings,
    ) -> AbyssResult<u64> {
        validate_path(path)?;

        if let Some(&found) = self.loaded_materials.get(path) {
            // One standing for a file that was not there is the file's once it is back, and
            // otherwise the file is missing, as a load of it would say.
            if self.missing_materials.contains(&found) {
                let back = self.reload_material(world, path)?.unwrap_or(found);
                if self.missing_materials.contains(&back) {
                    return Err(AbyssError::InvalidMaterial(format!("`{path}` is not there")));
                }
                self.hold_material(back);
                return Ok(back);
            }
            self.materials.hold(found);
            return Ok(found);
        }

        // A material file of the game's own, which the engine reads itself, and no setting
        // touches; see `material_file`. In a pack a built game reads, it is packed.
        // One an importer made, which the editor keeps as a material file, is read as one.
        if material_file::is_material_file(path) || self.material_imports.contains_key(path) {
            if let Some(bytes) = self.packs.read(path, EntryKind::Material)? {
                let id = self.load_packed_material(world, &bytes)?;
                self.loaded_materials.insert(path.to_owned(), id);
                self.paths.insert(id, path.to_owned());
                return Ok(id);
            }

            return self.load_material_file(world, path);
        }

        settings.read()?;

        let Some((model, label)) = path.split_once('#') else {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is neither a material file nor a model's material, `models/x.gltf#Material0`"
            )));
        };

        // A model's material its Materials section draws as a material file of the project's,
        // packed in its place by the build, as the model's prefab draws it.
        if let Some(bytes) = self.packs.read(path, EntryKind::Material)? {
            let id = self.load_packed_material(world, &bytes)?;
            self.loaded_materials.insert(path.to_owned(), id);
            self.paths.insert(id, path.to_owned());
            return Ok(id);
        }

        // The placeholder is Bevy's default material rather than anything of the engine's, so a
        // surface that is still loading looks like an unset surface rather than like a mistake.
        let handle = world
            .get_resource_mut::<Assets<SurfaceMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .add(SurfaceMaterial::default());
        let id = self.materials.insert(handle);

        self.loaded_materials.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        let packed = self.packed_description(model).is_some();
        let arrival = if packed || self.on_disk(model) {
            Arrival::Waiting
        } else {
            bevy_log::warn!("{path} is drawn white: {model} is not under the asset root");
            Arrival::Failed
        };
        self.material_sources.insert(
            id,
            MaterialSource::Imported { model: model.to_owned(), label: label.to_owned(), arrival },
        );

        // Its import landed already, or its description is packed: what it says, at once.
        if packed || self.model_imports.contains_key(model) {
            self.describe_material(world, id);
        }
        Ok(id)
    }

    /// Makes every material of `model` that is still the import's what its import says now.
    pub(super) fn describe_materials(&mut self, world: &mut World, model: &str) {
        let ids: Vec<u64> = self
            .material_sources
            .iter()
            .filter(|(_, source)| {
                matches!(source, MaterialSource::Imported { model: of, .. } if of == model)
            })
            .map(|(&id, _)| id)
            .collect();

        for id in ids {
            self.describe_material(world, id);
        }
    }

    /// Makes material `id` what its model's import says, its textures asked for as the model's
    /// prefab names them; or failed, for an import with no material of its label or one that cannot
    /// be read, which leaves the surface as it was.
    pub(super) fn describe_material(&mut self, world: &mut World, id: u64) {
        let Some(MaterialSource::Imported { model, label, .. }) =
            self.material_sources.get(&id).cloned()
        else {
            return;
        };

        let spec = self.model_description(&model).and_then(|described| {
            // What a primitive the file gives no material is drawn with, as the prefab draws it.
            if label == "DefaultMaterial" {
                let vertex_colors = u32::from(described.default_vertex_colors);
                return Some(MaterialSpec { vertex_colors, ..MaterialSpec::default() });
            }
            let material = described.materials.iter().find(|material| material.label == label)?;
            Some(self.imported_spec(world, &model, &described, material))
        });

        let arrival = match spec.map(|spec| (spec, self.resolve(&spec))) {
            Some((spec, Ok(textures))) => {
                if let Ok(built) = spec.build(textures)
                    && let Ok(handle) = self.material(id)
                    && let Some(mut materials) = world.get_resource_mut::<Assets<SurfaceMaterial>>()
                    && let Some(mut slot) = materials.get_mut(&handle)
                {
                    *slot = built;
                }
                Arrival::Described(spec)
            }
            _ => {
                bevy_log::warn!("{model}#{label} is not in its import, so it is drawn white");
                Arrival::Failed
            }
        };

        self.material_sources.insert(id, MaterialSource::Imported { model, label, arrival });
    }

    /// What an imported model's import says of it, read once each time it lands; none for an
    /// import that cannot be read.
    pub(super) fn model_description(
        &mut self,
        model: &str,
    ) -> Option<Arc<crate::model::scene::Description>> {
        if let Some(found) = self.model_descriptions.get(model) {
            return Some(found.clone());
        }

        // A built game's, which no import is told of: as the build packed it.
        if !self.model_imports.contains_key(model) {
            let json = self.packed_description(model)?;
            let Some(described) = crate::model::scene::Description::from_json(&json) else {
                bevy_log::warn!("{model}'s packed description cannot be read");
                return None;
            };
            let described = Arc::new(described);
            self.model_descriptions.insert(model.to_owned(), described.clone());
            return Some(described);
        }

        let artifact = crate::model::description_of(self.model_imports.get(model)?);
        let read = std::fs::read_to_string(&artifact)
            .ok()
            .and_then(|json| crate::model::scene::Description::from_json(&json));
        let Some(described) = read else {
            bevy_log::warn!(
                "{model}'s import says nothing that can be read: {}",
                artifact.display()
            );
            return None;
        };

        let described = Arc::new(described);
        self.model_descriptions.insert(model.to_owned(), described.clone());
        Some(described)
    }

    /// A model's description as a mounted pack holds it, JSON; none where no pack does.
    pub(super) fn packed_description(&self, model: &str) -> Option<String> {
        let name = format!("{model}{}", crate::pack::MODEL_DESCRIPTION);
        let bytes = self.packs.read(&name, EntryKind::ModelDescription).ok()??;
        String::from_utf8(bytes).ok()
    }

    /// One of a model's materials as the engine says a surface: its numbers as the import has
    /// them, and each texture it names asked for.
    pub(super) fn imported_spec(
        &mut self,
        world: &mut World,
        model: &str,
        described: &crate::model::scene::Description,
        material: &crate::model::scene::Material,
    ) -> MaterialSpec {
        use crate::model::scene::Alpha;

        // The model's description says its colors as Bevy's material holds them, linear, and a spec says them in sRGB.
        let srgb = |[red, green, blue, alpha]: [f32; 4]| {
            use crate::material_values::linear_to_srgb;
            [linear_to_srgb(red), linear_to_srgb(green), linear_to_srgb(blue), alpha]
        };
        let [red, green, blue] = material.emissive;
        let mut texture = |index: Option<usize>| {
            index
                .and_then(|index| described.textures.get(index))
                .and_then(|texture| self.model_texture(world, model, texture))
                .unwrap_or(NO_ASSET)
        };

        MaterialSpec {
            base_color: srgb(material.base_color),
            emissive: srgb([red, green, blue, 1.0]),
            metallic: material.metallic,
            perceptual_roughness: material.roughness,
            alpha_cutoff: material.alpha_cutoff,
            tiling: material.tiling,
            offset: material.offset,
            unlit: u32::from(material.unlit),
            double_sided: u32::from(material.double_sided),
            alpha_mode: match material.alpha {
                Alpha::Opaque => AlphaKind::Opaque,
                Alpha::Mask => AlphaKind::Mask,
                Alpha::Blend => AlphaKind::Blend,
            } as u32,
            base_color_texture: texture(material.base_color_texture),
            emissive_texture: texture(material.emissive_texture),
            metallic_roughness_texture: texture(material.metallic_roughness_texture),
            normal_map_texture: texture(material.normal_texture),
            occlusion_texture: texture(material.occlusion_texture),
            uv1_textures: material.uv1_textures,
            vertex_colors: u32::from(material.vertex_colors),
            ..MaterialSpec::default()
        }
    }

    /// The image one of a model's textures is, asked for as the model's prefab names it: one the
    /// model carries by the model's path and its label, `models/x.gltf#Texture0`, and one beside
    /// the model by its own path; none for one the import could not make or outside the asset root.
    pub(super) fn model_texture(
        &mut self,
        world: &mut World,
        model: &str,
        texture: &crate::model::scene::Texture,
    ) -> Option<u64> {
        let path = match &texture.file {
            None if texture.problem.is_none() => format!("{model}#{}", texture.label),
            None => return None,
            Some(file) => beside(model, file)?,
        };
        self.fetch_image(world, &path, ImportSettings::NOTHING_SAID).ok()
    }
}
