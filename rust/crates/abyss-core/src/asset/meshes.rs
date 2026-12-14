//! Meshes and materials made in code, and the names meshes are found by.

use super::*;

impl AssetRegistry {
    /// Creates a mesh from vertex data and returns the id it is known by.
    pub fn create_mesh(&mut self, world: &mut World, data: &MeshData) -> AbyssResult<u64> {
        data.validate()?;
        self.add_mesh(world, data.build())
    }

    /// Replaces a mesh made by code with other vertex data, whole - as many corners and triangles
    /// as it now has - under the same id: every entity drawing it draws the new data from the next
    /// frame, and Bevy works out its bounds again, as it does for any mesh asset changed.
    ///
    /// A mesh read from a file is the file's, and one of the engine's own shapes is every cube's or
    /// plane's: neither is replaced, and saying so is an error rather than a change a scene would
    /// not keep or every cube would show.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMesh`] for data that cannot describe a mesh, a file's mesh or one of
    /// the engine's own; the id's own error for an id that names no mesh;
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn update_mesh(&mut self, world: &mut World, id: u64, data: &MeshData) -> AbyssResult<()> {
        data.validate()?;
        let handle = self.meshes.handle(id)?;
        if let Some(path) = self.paths.get(&id) {
            return Err(AbyssError::InvalidMesh(format!(
                "mesh {id} is read from `{path}`, and only a mesh made by code is replaced; make one of its data instead"
            )));
        }

        if let Some(name) = self.named_meshes.get(&id)
            && crate::primitive::Primitive::named(name).is_some()
        {
            return Err(AbyssError::InvalidMesh(format!(
                "mesh {id} is the engine's own `{name}`, which every one of them draws; make a mesh of your own instead"
            )));
        }

        let mut meshes =
            world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let Some(mut mesh) = meshes.get_mut(&handle) else {
            return Err(self.meshes.missing(id));
        };

        *mesh = data.build();
        let revision = self.mesh_revisions.entry(id).or_default();
        *revision = revision.wrapping_add(1);
        Ok(())
    }

    /// How many times a mesh's data has been replaced since it was made: 0 for one never replaced,
    /// and for an id that names no mesh. A collider of it made at one revision is of another mesh
    /// at the next.
    pub fn mesh_revision(&self, id: u64) -> u32 {
        self.mesh_revisions.get(&id).copied().unwrap_or(0)
    }

    /// Keeps a mesh already built and returns the id it is known by.
    pub(super) fn add_mesh(&mut self, world: &mut World, mesh: Mesh) -> AbyssResult<u64> {
        let mut meshes =
            world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;

        Ok(self.meshes.insert(meshes.add(mesh)))
    }

    /// The mesh of one of the engine's primitives, made and named the first time it is asked for
    /// and the same one after that; see [`crate::primitive`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn primitive_mesh(
        &mut self,
        world: &mut World,
        primitive: crate::primitive::Primitive,
    ) -> AbyssResult<u64> {
        if let Some(made) = self.mesh_by_name(primitive.name()) {
            // Made before and let go of since - Stop does that to one first asked for while a game
            // played - and still drawn somewhere: the engine's own mesh is kept for good again.
            self.meshes.keep(made);
            return Ok(made);
        }

        let id = self.add_mesh(world, primitive.mesh())?;
        self.mesh_names.insert(primitive.name().to_owned(), id);
        self.named_meshes.insert(id, primitive.name().to_owned());
        Ok(id)
    }

    /// Creates a material and returns the id it is known by.
    pub fn create_material(&mut self, world: &mut World, spec: &MaterialSpec) -> AbyssResult<u64> {
        // Resolved before the collection is borrowed, and refused loudly if any id names nothing:
        // a texture silently dropped would look exactly like a texture that had not finished
        // loading, and the caller would wait for a file that was never asked for.
        let textures = self.resolve(spec)?;
        let built = spec.build(textures)?;

        let mut materials = world
            .get_resource_mut::<Assets<StandardMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;

        let id = self.materials.insert(materials.add(built));
        self.material_sources.insert(id, MaterialSource::Created(*spec));
        Ok(id)
    }

    /// Makes a material that starts as another is, and returns the id it is known by.
    ///
    /// Every entity drawn with a material shares it, so a copy is how one gets a surface of its
    /// own: copy, put it on that entity, change it. **What is copied is the material now**, the
    /// same image handles, so a copy costs a material and not a texture.
    ///
    /// **A copy of a file's material is that file's material too** until changed: described by the
    /// same model's import with the same path, written by a scene as the original is, and waiting
    /// for an import not landed yet. Changing it makes it the caller's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no
    /// material, and [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn copy_material(&mut self, world: &mut World, id: u64) -> AbyssResult<u64> {
        // A material running a shader is copied whole: its values, its textures and its shader.
        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) {
            let original = self.shaded.handle(id)?;
            let shader = self.shader_of_any(id)?;

            let mut materials = world
                .get_resource_mut::<Assets<ShaderMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;
            let now = materials.get(&original).cloned().ok_or(AbyssError::AssetNotFound(id))?;
            let copy = self.shaded.insert(materials.add(now));

            self.runs.insert(copy, shader);
            return Ok(copy);
        }

        let original = self.material(id)?;
        let source =
            self.material_sources.get(&id).cloned().ok_or(AbyssError::AssetNotFound(id))?;

        let mut materials = world
            .get_resource_mut::<Assets<StandardMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;

        let now = materials.get(&original).cloned().ok_or(AbyssError::AssetNotFound(id))?;
        let copy = self.materials.insert(materials.add(now));
        self.made_like(id, copy, source);
        Ok(copy)
    }

    /// Keeps the copy `copy` of the material `id` made as `source` says the original is: made what
    /// the import says, as the original is, whenever its import lands.
    fn made_like(&mut self, id: u64, copy: u64, source: MaterialSource) {
        if matches!(source, MaterialSource::Imported { .. })
            && let Some(path) = self.paths.get(&id).cloned()
        {
            self.paths.insert(copy, path);
        }
        self.material_sources.insert(copy, source);
    }

    /// Gives an id to `copy`, a copy of the material `original` made where the registry was not at
    /// hand - a clip's, for the object it keys (`crate::animation::material`) - kept as
    /// [`copy_material`](Self::copy_material) keeps one, and lets go of it at once, so that it goes
    /// with what is drawn with it. Nothing for a copy of a material with no id.
    pub(crate) fn take_in_copy(
        &mut self,
        original: &Handle<StandardMaterial>,
        copy: Handle<StandardMaterial>,
    ) {
        let Some(id) = self.material_id(original) else {
            return;
        };
        let Some(source) = self.material_sources.get(&id).cloned() else {
            return;
        };
        let made = self.materials.insert(copy);
        self.made_like(id, made, source);
        // Held by the entity drawn with it, which it goes with; see `held`.
        let _ = self.materials.release(made);
    }

    /// [`take_in_copy`](Self::take_in_copy) for a material running a game's shader.
    pub(crate) fn take_in_shaded_copy(
        &mut self,
        original: &Handle<ShaderMaterial>,
        copy: Handle<ShaderMaterial>,
    ) {
        let Some(id) = self.shaded_id(original) else {
            return;
        };
        let Ok(shader) = self.shader_of_any(id) else {
            return;
        };
        let made = self.shaded.insert(copy);
        self.runs.insert(made, shader);
        // As a standard material's copy.
        let _ = self.shaded.release(made);
    }

    /// Changes an existing material in place, for everything drawn with it.
    ///
    /// The edit reaches every entity at once, since they share the handle: `Assets::get_mut`
    /// queues an `AssetEvent::Modified` when the borrow drops (bevy_asset 0.20.1,
    /// `src/assets.rs:665` and `:680`), and the render world re-extracts what that event names
    /// (bevy_render 0.20.1, `src/render_asset.rs:327`).
    ///
    /// # A material stops being the file's once changed
    ///
    /// A model's surface is [described](MaterialSource::Imported) by its import, which an edit
    /// makes untrue, so:
    ///
    /// - the source becomes [`Created`](MaterialSource::Created), holding the new values;
    /// - the path is dropped, so [`asset_path`](Self::asset_path) answers `""` and a scene writes
    ///   the numbers, where writing the path would lose the edit on the next open;
    /// - it no longer belongs to the import, so a later import or reimport cannot overwrite the
    ///   edit, which would otherwise depend on how fast a disk is.
    ///
    /// With the path released, loading that file again gives a new id and a fresh load.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] if no material has that id, or a texture id in the spec
    /// names nothing; [`AbyssError::InvalidMaterial`] for an alpha mode this build does not
    /// know; [`AbyssError::AssetsNotEnabled`] without asset collections in the world.
    pub fn update_material(
        &mut self,
        world: &mut World,
        id: u64,
        spec: &MaterialSpec,
    ) -> AbyssResult<()> {
        let handle = self.material(id)?;

        // Both fallible steps happen before anything is changed, so a spec naming a texture that
        // does not exist leaves the material exactly as it was rather than half rebuilt.
        let textures = self.resolve(spec)?;
        let built = spec.build(textures)?;

        {
            let mut materials = world
                .get_resource_mut::<Assets<StandardMaterial>>()
                .ok_or(AbyssError::AssetsNotEnabled)?;

            // `get_mut` rather than `insert`: the handle has to keep naming the same asset,
            // because every entity in the world already holds a copy of it.
            let mut slot = materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(id))?;
            *slot = built;
        }

        let imported =
            matches!(self.material_sources.get(&id), Some(MaterialSource::Imported { .. }));

        self.material_sources.insert(id, MaterialSource::Created(*spec));

        if imported {
            self.forget_path(id);
        }

        Ok(())
    }

    /// Drops what file an id came from, and the file's claim on the id if it has one.
    ///
    /// **Only if the file maps to this id.** A copy of a file's material carries the file's path
    /// without being what a load of that file gives back, and changing the copy must not make the
    /// next load of the file miss the original.
    pub(super) fn forget_path(&mut self, id: u64) {
        let Some(path) = self.paths.remove(&id) else {
            return;
        };

        let loaded = match AssetKind::of(id) {
            Some(AssetKind::Mesh) => &mut self.loaded_meshes,
            // A material file running a shader is a material read from a file too.
            Some(AssetKind::Material | AssetKind::ShaderMaterial) => &mut self.loaded_materials,
            Some(AssetKind::Image) => &mut self.loaded_images,
            Some(AssetKind::Shader) => &mut self.loaded_shaders,
            Some(AssetKind::Clip) => &mut self.loaded_clips,
            Some(AssetKind::Audio) => &mut self.loaded_audio,
            None => return,
        };

        if loaded.get(&path) == Some(&id) {
            loaded.remove(&path);
        }
    }

    /// The handle a mesh id names.
    pub fn mesh(&self, id: u64) -> AbyssResult<Handle<Mesh>> {
        self.meshes.handle(id)
    }

    /// The handle a material id names.
    pub fn material(&self, id: u64) -> AbyssResult<Handle<StandardMaterial>> {
        self.not_shaded(id)?;
        self.materials.handle(id)
    }

    /// Refuses a material that runs a shader where Bevy's own surface is meant: it has values a
    /// shader names, and no [`MaterialSpec`].
    pub(super) fn not_shaded(&self, id: u64) -> AbyssResult<()> {
        if AssetKind::of(id) == Some(AssetKind::ShaderMaterial) && self.shaded.contains(id) {
            return Err(AbyssError::InvalidMaterial(format!(
                "{} runs {}, so it has no spec: its values are set by the names its shader gives them",
                named(id),
                self.shader_name(id)
            )));
        }

        Ok(())
    }

    /// The id a mesh handle is known by, if the engine created it.
    pub fn mesh_id(&self, handle: &Handle<Mesh>) -> Option<u64> {
        self.meshes.id_of(handle.id())
    }

    /// The id a material handle is known by, if the engine created it.
    pub fn material_id(&self, handle: &Handle<StandardMaterial>) -> Option<u64> {
        self.materials.id_of(handle.id())
    }

    /// How many meshes have ids now.
    pub fn mesh_count(&self) -> u32 {
        self.meshes.len() as u32
    }

    /// How many materials have ids now.
    pub fn material_count(&self) -> u32 {
        self.materials.len() as u32
    }

    /// What a material is, in the terms the engine can write down.
    ///
    /// For a **created** material, the caller's own description, kept: what was asked for, which a
    /// file wants, not the `StandardMaterial` as a system may have changed it since.
    ///
    /// For a **model's** material, what the model's import says ([`crate::model::scene`]), its
    /// textures the images the model's prefab names (one it carries, `models/x.gltf#Texture0`, or
    /// the file beside it), as image ids a caller can hold.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] if no material has that id,
    /// and [`AbyssError::AssetNotReady`] for a model's material whose import has not landed, or
    /// never will; [`state`](Self::state) is how to wait for it.
    pub fn material_spec(&mut self, _world: &World, id: u64) -> AbyssResult<MaterialSpec> {
        self.not_shaded(id)?;
        let source =
            self.material_sources.get(&id).cloned().ok_or_else(|| self.materials.missing(id))?;

        match source {
            MaterialSource::Created(spec)
            | MaterialSource::Imported { arrival: Arrival::Described(spec), .. } => Ok(spec),
            MaterialSource::Imported { .. } => Err(AbyssError::AssetNotReady(id)),
        }
    }

    /// The handles a spec's five texture ids name, refusing any that names nothing.
    pub(super) fn resolve(&self, spec: &MaterialSpec) -> AbyssResult<MaterialTextures> {
        let slot = |id: u64| -> AbyssResult<Option<Handle<Image>>> {
            match id {
                NO_ASSET => Ok(None),
                id => Ok(Some(self.image(id)?)),
            }
        };

        Ok(MaterialTextures {
            base_color: slot(spec.base_color_texture)?,
            emissive: slot(spec.emissive_texture)?,
            metallic_roughness: slot(spec.metallic_roughness_texture)?,
            normal_map: slot(spec.normal_map_texture)?,
            occlusion: slot(spec.occlusion_texture)?,
        })
    }

    /// Gives a mesh a name, so something outside this process can refer to it.
    ///
    /// Only meshes: an image has a path and a material can be written down in full, but a generated
    /// mesh's id means nothing in another process, so a scene refers to it by a name whoever
    /// assembles the world supplies. The six names of the engine's primitives
    /// ([`crate::primitive`]) are refused, so a scene naming one always means the engine's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] if no mesh has that id, and
    /// [`AbyssError::InvalidAssetName`] for an empty one or one of the engine's.
    pub fn name_mesh(&mut self, name: &str, id: u64) -> AbyssResult<()> {
        if name.is_empty() {
            return Err(AbyssError::InvalidAssetName("a mesh name cannot be empty".into()));
        }

        if crate::primitive::Primitive::named(name).is_some() {
            return Err(AbyssError::InvalidAssetName(format!(
                "'{name}' is the name of the engine's own mesh, which a scene finds it by"
            )));
        }

        if !self.meshes.contains(id) {
            return Err(self.meshes.missing(id));
        }

        // Renaming is allowed and the name it replaces stops meaning anything, which is the only
        // behavior that keeps the two maps agreeing with each other.
        if let Some(previous) = self.named_meshes.insert(id, name.to_owned()) {
            self.mesh_names.remove(&previous);
        }

        if let Some(displaced) = self.mesh_names.insert(name.to_owned(), id)
            && displaced != id
        {
            self.named_meshes.remove(&displaced);
        }

        Ok(())
    }

    /// The mesh a name refers to, if anything named one.
    pub fn mesh_by_name(&self, name: &str) -> Option<u64> {
        self.mesh_names.get(name).copied()
    }

    /// What a mesh is called, if anything named it.
    pub fn mesh_name(&self, id: u64) -> Option<&str> {
        self.named_meshes.get(&id).map(String::as_str)
    }
}
