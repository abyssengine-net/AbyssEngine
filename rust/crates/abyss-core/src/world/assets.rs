//! Meshes, images, materials, shaders, packs and sprites, by id.

use super::*;

impl AbyssWorld {
    /// Whether assets are available on this world.
    pub fn has_assets(&self) -> bool {
        self.assets
    }

    /// Creates a mesh from vertex data and returns the id the caller names it by.
    ///
    /// See [`crate::asset`] for why an id rather than a handle.
    pub fn create_mesh(&mut self, data: &crate::asset::MeshData) -> AbyssResult<u64> {
        // The registry has to be mutated while the world is borrowed, which `self` will not allow.
        // Taking it out for the duration keeps the two borrows disjoint; putting it back is
        // unconditional, including on the error path, so a rejected mesh loses nothing.
        self.with_registry(|world, registry| registry.create_mesh(world, data))
    }

    /// Replaces a mesh made by code with other vertex data, whole, under the same id; see
    /// [`crate::asset::AssetRegistry::update_mesh`].
    pub fn update_mesh(&mut self, id: u64, data: &crate::asset::MeshData) -> AbyssResult<()> {
        // Taken out and put back unconditionally, as `create_mesh` does.
        self.with_registry(|world, registry| registry.update_mesh(world, id, data))
    }

    /// How many times a mesh's data has been replaced since it was made; see
    /// [`crate::asset::AssetRegistry::mesh_revision`].
    pub fn mesh_revision(&self, id: u64) -> u32 {
        self.asset_registry.mesh_revision(id)
    }

    /// Starts loading an image from a file, relative to the asset root.
    ///
    /// Returns immediately with the id the image will be known by; ask
    /// [`asset_state`](Self::asset_state) whether it has arrived. See [`crate::asset`].
    pub fn load_image(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_image_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading an image, read the way its own file says it should be read.
    ///
    /// See [`crate::import`] for why the settings belong to the file rather than to this call.
    pub fn load_image_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_image_with(world, path, settings))
    }

    /// Says how the project's image at `path` is read where it is read from its source; see
    /// [`crate::asset::AssetRegistry::use_image_settings`].
    pub fn use_image_settings(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<()> {
        self.asset_registry.use_image_settings(path, settings)
    }

    /// Says that the image at `path` has been imported into `artifact`, so every load of the path
    /// reads the import, and the image already loaded from it is the import from now on; see
    /// [`crate::asset::AssetRegistry::use_imported`].
    pub fn use_imported(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_imported(world, path, artifact, settings))
    }

    /// Says that the model at `path` has been imported into `artifact`, so every mesh of it is read
    /// out of the import, and each already loaded is too, in place; see
    /// [`crate::asset::AssetRegistry::use_imported_model`].
    pub fn use_imported_model(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
    ) -> AbyssResult<()> {
        self.try_bevy_world_mut()?;
        self.asset_registry.use_imported_model(path, artifact)
    }

    /// Says a mesh an importer made is kept in `artifact` under `label`; see
    /// [`crate::asset::AssetRegistry::use_imported_mesh`].
    ///
    /// # Errors
    ///
    /// As that says.
    pub fn use_imported_mesh(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
        label: &str,
    ) -> AbyssResult<()> {
        self.try_bevy_world_mut()?;
        self.asset_registry.use_imported_mesh(path, artifact, label)
    }

    /// Says a material an importer made is kept as the material file `file`; see
    /// [`crate::asset::AssetRegistry::use_imported_material`].
    ///
    /// # Errors
    ///
    /// As that says.
    pub fn use_imported_material(&mut self, path: &str, file: &std::path::Path) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_imported_material(world, path, file))
    }

    /// Says a clip an importer made is kept as the clip file `file`; see
    /// [`crate::asset::AssetRegistry::use_imported_clip`].
    ///
    /// # Errors
    ///
    /// As that says.
    pub fn use_imported_clip(&mut self, path: &str, file: &std::path::Path) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_imported_clip(world, path, file))
    }

    /// How far along the load of an asset is.
    pub fn asset_state(&self, id: u64) -> AbyssResult<crate::asset::AssetState> {
        self.asset_registry.state(self.try_bevy_world()?, id)
    }

    /// What file an image id was loaded from.
    pub fn asset_path(&self, id: u64) -> AbyssResult<&str> {
        self.asset_registry.asset_path(id)
    }

    /// Starts loading a mesh from a file and returns the id it will be known by.
    ///
    /// The path names a primitive inside a container - `models/pyramid.gltf#Meshes/Pyramid` -
    /// because a glTF file does not contain *a* mesh. See
    /// [`crate::asset::AssetRegistry::load_mesh`].
    pub fn load_mesh(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_mesh_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a mesh, read the way its own file says it should be read.
    ///
    /// The setting a model has today is the axis conversion. See [`crate::import`].
    pub fn load_mesh_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_mesh_with(world, path, settings))
    }

    /// Starts loading a model's clip - `models/fox.gltf#Walk` - and gives the id it is known by.
    /// See [`crate::asset::AssetRegistry::load_clip`].
    pub fn load_clip(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_clip(world, path))
    }

    /// Sorts sprites by the project's sorting layers `json` says - `settings/sorting.json` - from
    /// the next frame drawn; see [`crate::sprite::SortingLayers`]. Kept in a world with no sprites,
    /// for a game's code to find a layer in by its name.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSortingLayers`] for a list that cannot be read or used, saying why; the
    /// list the world had is kept.
    pub fn use_sorting_layers(&mut self, json: &str) -> AbyssResult<()> {
        let layers = crate::sprite::SortingLayers::parse(json)?;
        self.try_bevy_world_mut()?.insert_resource(layers);
        Ok(())
    }

    /// Gives the world the slices of the image at `path` (a sprite sheet, as its sidecar keeps it),
    /// or takes them away with none: every sprite drawing one moved to where its slice now is; see
    /// [`crate::sprite::sheet::use_sheet`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSpriteSheet`] for slices that cannot be read, saying why, the slices
    /// the world had kept; [`AbyssError::AssetsNotEnabled`] for a world with no assets.
    pub fn use_sprite_sheet(&mut self, path: &str, json: Option<&str>) -> AbyssResult<()> {
        crate::asset::validate_path(path)?;
        crate::sprite::sheet::use_sheet(self.try_bevy_world_mut()?, path, json)
    }

    /// The identity of the sorting layer called `name` in the project's list, if there is one.
    pub fn sorting_layer_named(&mut self, name: &str) -> Option<u32> {
        self.try_bevy_world_mut()
            .ok()?
            .get_resource::<crate::sprite::SortingLayers>()
            .and_then(|layers| layers.named(name))
    }

    /// How many images have been asked for.
    pub fn image_count(&self) -> u32 {
        self.asset_registry.image_count()
    }

    /// Creates a material and returns the id the caller names it by.
    pub fn create_material(&mut self, spec: &crate::asset::MaterialSpec) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.create_material(world, spec))
    }

    /// Starts loading a material from a file and returns the id it will be known by.
    ///
    /// The path names a material inside a container - `models/pyramid.gltf#Materials/Stone` - for the
    /// same reason a mesh's does. See [`crate::asset::AssetRegistry::load_material`].
    pub fn load_material(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_material_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a material, out of a file read the way that file says it should be read.
    ///
    /// No setting a file carries changes a material; they are passed for the reason
    /// [`crate::asset::AssetRegistry::load_material_with`] gives.
    pub fn load_material_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_material_with(world, path, settings))
    }

    /// What a material is, in the terms the engine can write down.
    ///
    /// Takes `&mut self` because describing a material read out of a file means giving its
    /// textures ids, and an id is a thing the registry has to remember. See
    /// [`crate::asset::AssetRegistry::material_spec`].
    pub fn material_spec(&mut self, id: u64) -> AbyssResult<crate::asset::MaterialSpec> {
        self.with_registry(|world, registry| registry.material_spec(world, id))
    }

    /// Changes a material that already exists, for everything drawn with it at once.
    ///
    /// The first write in the asset boundary, and the first anywhere in this engine that reaches
    /// more than one entity. See [`crate::asset::AssetRegistry::update_material`] for why editing
    /// a material loaded from a file makes it stop being that file's.
    pub fn update_material(
        &mut self,
        id: u64,
        spec: &crate::asset::MaterialSpec,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.update_material(world, id, spec))
    }

    /// The material standing for a material file that is not there; see
    /// [`crate::asset::AssetRegistry::missing_material`].
    ///
    /// # Errors
    ///
    /// As [`crate::asset::AssetRegistry::missing_material`].
    pub fn missing_material(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.missing_material(world, path))
    }

    /// What was read from a material file deleted, or a folder of them, drawn as missing; see
    /// [`crate::asset::AssetRegistry::mark_missing`].
    pub fn mark_materials_missing(&mut self, path: &str) -> u32 {
        self.with_registry(|world, registry| Ok(registry.mark_missing(world, path))).unwrap_or(0)
    }

    /// What was loaded from a file or folder renamed or moved, known by where it is now; see
    /// [`crate::asset::AssetRegistry::move_paths`].
    pub fn move_asset_paths(&mut self, from: &str, to: &str, shaders: bool) -> u32 {
        self.asset_registry.move_paths(from, to, shaders)
    }

    /// Makes a material that starts as another is; see
    /// [`crate::asset::AssetRegistry::copy_material`].
    pub fn copy_material(&mut self, id: u64) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.copy_material(world, id))
    }

    /// Makes an image from 8-bit RGBA pixels; see [`crate::asset::AssetRegistry::create_image`].
    pub fn create_image(
        &mut self,
        width: u32,
        height: u32,
        pixels: &[u8],
        color: crate::asset::ImageColor,
    ) -> AbyssResult<u64> {
        self.with_registry(|world, registry| {
            registry.create_image(world, width, height, pixels, color)
        })
    }

    /// Makes a render texture with no file, for a camera to draw into; see
    /// [`crate::asset::AssetRegistry::create_render_texture`].
    pub fn create_render_texture(
        &mut self,
        width: u32,
        height: u32,
        hdr: bool,
        mipmaps: bool,
    ) -> AbyssResult<u64> {
        self.with_registry(|world, registry| {
            registry.create_render_texture(world, width, height, hdr, mipmaps)
        })
    }

    /// Reads the render texture at `path` again, as the editor saves it; see
    /// [`crate::asset::AssetRegistry::reload_render_texture`].
    pub fn reload_render_texture(&mut self, path: &str) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.reload_render_texture(world, path))
    }

    /// Has the camera `camera`, by its bits, draw into the render texture `image` in place of the
    /// screen, at every frame or only when asked as `every_frame` says, or into the screen again for
    /// `None`: what a game's code says over the camera's Target Texture, which it takes away. See
    /// [`crate::render_texture`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for no entity, [`AbyssError::InvalidImage`] for an entity
    /// that is no camera or an image that is no render texture, which a camera cannot draw into,
    /// and what [`crate::asset::AssetRegistry::image`] says of an id naming no image.
    pub fn set_camera_texture(
        &mut self,
        camera: u64,
        image: Option<u64>,
        every_frame: bool,
    ) -> AbyssResult<()> {
        let entity = crate::world::entity_of(camera)?;
        let handle = match image {
            Some(id) if !self.asset_registry.is_render_texture(id) => {
                return Err(AbyssError::InvalidImage(format!(
                    "image {id} is no render texture, so a camera cannot draw into it: make one with CreateRenderTexture or a .rtex file"
                )));
            }
            Some(id) => Some(self.asset_registry.image(id)?),
            None => None,
        };
        let world = self.try_bevy_world_mut()?;
        let mut found =
            world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(camera))?;
        if !found.contains::<bevy_camera::Camera>() {
            return Err(AbyssError::InvalidImage(format!(
                "entity {camera} is no camera, so it draws into no render texture"
            )));
        }
        found.remove::<crate::render_texture::TargetTexture>();
        match handle {
            Some(handle) => {
                found.insert((
                    crate::render_texture::DrawsInto(handle),
                    crate::render_texture::AimedByCode { every_frame },
                ));
            }
            None => {
                found.remove::<(
                    crate::render_texture::DrawsInto,
                    crate::render_texture::AimedByCode,
                )>();
            }
        }
        Ok(())
    }

    /// Has the camera `camera`, by its bits, drawing into its picture only when asked, draw it again;
    /// see [`crate::render_texture::redraw`].
    ///
    /// # Errors
    ///
    /// As [`crate::render_texture::redraw`], and [`AbyssError::MalformedEntityId`] for bits that
    /// name no entity.
    pub fn redraw_camera(&mut self, camera: u64) -> AbyssResult<()> {
        let entity = crate::world::entity_of(camera)?;
        crate::render_texture::redraw(self.try_bevy_world_mut()?, entity)
    }

    /// Gives an image new pixels in place; see [`crate::asset::AssetRegistry::update_image`].
    pub fn update_image(
        &mut self,
        id: u64,
        width: u32,
        height: u32,
        pixels: &[u8],
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| {
            registry.update_image(world, id, width, height, pixels)
        })
    }

    /// Tells an image made from pixels how to be drawn, its mipmaps made; see
    /// [`crate::asset::AssetRegistry::set_image_sampling`].
    pub fn set_image_sampling(
        &mut self,
        id: u64,
        sampling: crate::asset::ImageSampling,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.set_image_sampling(world, id, sampling))
    }

    /// An image's pixels; see [`crate::asset::AssetRegistry::image_pixels`].
    pub fn image_pixels(&mut self, id: u64) -> AbyssResult<(u32, u32, Vec<u8>)> {
        self.with_registry(|world, registry| registry.image_pixels(world, id))
    }

    /// Lets go of an asset, which stays while anything else holds it; see
    /// [`crate::asset::AssetRegistry::release`].
    pub fn release_asset(&mut self, id: u64) -> AbyssResult<()> {
        self.asset_registry.release(id)
    }

    /// Reads a shader file out of the world's `shaders` folder; see
    /// [`crate::asset::AssetRegistry::load_shader`].
    pub fn load_shader(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_shader(world, path))
    }

    /// Reads a shader file again if it has been read, and says whether it had; see
    /// [`crate::asset::AssetRegistry::reload_shader`].
    pub fn reload_shader(&mut self, path: &str) -> AbyssResult<bool> {
        self.with_registry(|world, registry| registry.reload_shader(world, path))
    }

    /// Every variant drawing has asked a shader for since they were last read; see
    /// [`crate::asset::AssetRegistry::drawn_variants`].
    pub fn drawn_variants(&mut self) -> &str {
        self.asset_registry.drawn_variants()
    }

    /// Says the variants [`drawn_variants`](Self::drawn_variants) gave were read.
    pub fn drawn_variants_read(&mut self) {
        self.asset_registry.drawn_variants_read();
    }

    /// Forgets which variants of a shader drawing has asked for; see
    /// [`crate::asset::AssetRegistry::forget_variants`].
    pub fn forget_variants(&mut self, path: &str) {
        self.asset_registry.forget_variants(path);
    }

    /// Draws every game shader from its compiled variants, or from its text again; see
    /// [`crate::asset::AssetRegistry::use_compiled_shaders`].
    pub fn use_compiled_shaders(&mut self, on: bool) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_compiled_shaders(world, on))
    }

    /// Gives a shader the compiled variants it is drawn from; see
    /// [`crate::asset::AssetRegistry::use_compiled_variants`].
    pub fn use_compiled_variants(
        &mut self,
        path: &str,
        variants: &[(crate::shading::variants::Variant, std::path::PathBuf)],
    ) -> AbyssResult<bool> {
        self.with_registry(|world, registry| registry.use_compiled_variants(world, path, variants))
    }

    /// A compiler of the game's shaders as their files are now, for `target`; see
    /// [`crate::asset::AssetRegistry::shader_compiler`].
    pub fn shader_compiler(
        &self,
        target: crate::shading::variants::Target,
    ) -> AbyssResult<crate::shading::variants::Compiler> {
        self.try_bevy_world().and_then(|world| self.asset_registry.shader_compiler(world, target))
    }

    /// Reads a material file again if it has been read, and returns the id its material is known
    /// by now; see [`crate::asset::AssetRegistry::reload_material`].
    pub fn reload_material(&mut self, path: &str) -> AbyssResult<Option<u64>> {
        self.with_registry(|world, registry| registry.reload_material(world, path))
    }

    /// A material as a material file says it; see
    /// [`crate::asset::AssetRegistry::material_file_text`].
    pub fn material_file_text(&mut self, id: u64) -> AbyssResult<String> {
        self.with_registry(|world, registry| registry.material_file_text(world, id))
    }

    /// Says where every file the engine may be asked for by its identity is now; see
    /// [`crate::asset::index`].
    pub fn use_asset_index(&mut self, index: crate::asset::index::AssetIndex) {
        self.asset_registry.use_asset_index(index);
    }

    /// The `.abymat` a material file packs into; see
    /// [`crate::asset::AssetRegistry::pack_material`].
    pub fn pack_material(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_material(path)
    }

    /// Makes the material a packed `.abymat` says; see
    /// [`crate::asset::AssetRegistry::load_packed_material`].
    pub fn load_packed_material(&mut self, bytes: &[u8]) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_packed_material(world, bytes))
    }

    /// Makes a material that runs a shader; see
    /// [`crate::asset::AssetRegistry::create_shader_material`].
    pub fn create_shader_material(&mut self, shader: u64) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.create_shader_material(world, shader))
    }

    /// Gives one of a material's values new words; see
    /// [`crate::asset::AssetRegistry::set_value`].
    pub fn set_value(&mut self, material: u64, name: &str, words: &[u32]) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.set_value(world, material, name, words))
    }

    /// The words one of a material's values holds; see [`crate::asset::AssetRegistry::get_value`].
    pub fn get_value(&self, material: u64, name: &str) -> AbyssResult<Vec<u32>> {
        self.asset_registry.get_value(self.try_bevy_world()?, material, name)
    }

    /// Says how a material running a shader is drawn over what is behind it; see
    /// [`crate::asset::AssetRegistry::set_shader_alpha`].
    pub fn set_shader_alpha(
        &mut self,
        material: u64,
        alpha: crate::asset::AlphaKind,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.set_shader_alpha(world, material, alpha))
    }

    /// How a material running a shader is drawn over what is behind it; see
    /// [`crate::asset::AssetRegistry::shader_alpha`].
    pub fn shader_alpha(&self, material: u64) -> AbyssResult<crate::asset::AlphaKind> {
        self.asset_registry.shader_alpha(self.try_bevy_world()?, material)
    }

    /// Says whether a material running a shader is drawn from both sides; see
    /// [`crate::asset::AssetRegistry::set_shader_double_sided`].
    pub fn set_shader_double_sided(&mut self, material: u64, on: bool) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.set_shader_double_sided(world, material, on))
    }

    /// Whether a material running a shader is drawn from both sides.
    pub fn shader_double_sided(&self, material: u64) -> AbyssResult<bool> {
        self.asset_registry.shader_double_sided(self.try_bevy_world()?, material)
    }

    /// Gives a material's texture slot an image; see [`crate::asset::AssetRegistry::set_texture`].
    pub fn set_texture(&mut self, material: u64, name: &str, image: u64) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.set_texture(world, material, name, image))
    }

    /// What a shader takes, or what a material's shader does, as JSON; see
    /// [`crate::shading::ShaderLayout::to_json`].
    pub fn shader_layout_json(&self, id: u64) -> AbyssResult<String> {
        self.asset_registry.shader_layout(id).map(crate::shading::ShaderLayout::to_json)
    }

    /// What a pack holds of a shader as its part 0: its layout, what each value starts as
    /// included; see [`crate::pack::layout_entry`].
    pub fn packed_shader_layout(&self, id: u64) -> AbyssResult<Vec<u8>> {
        self.asset_registry.shader_layout(id).map(crate::pack::layout_entry)
    }

    /// Takes away a pack mounted from `path`, and says whether one was; see
    /// [`crate::asset::AssetRegistry::unmount_pack`].
    pub fn unmount_pack(&mut self, path: &std::path::Path) -> bool {
        let unmounted = self.asset_registry.unmount_pack(path);
        if let Some(shared) = self.bevy_world().get_resource::<crate::pack::reader::SharedPacks>() {
            shared.set(self.asset_registry.packs());
        }
        unmounted
    }

    /// Mounts a pack over any mounted already, and says how many entries it holds; see
    /// [`crate::asset::AssetRegistry::mount_pack`].
    pub fn mount_pack(&mut self, path: &std::path::Path) -> AbyssResult<usize> {
        self.with_registry(|world, registry| registry.mount_pack(world, path))
    }

    /// The packs mounted; see [`mount_pack`](Self::mount_pack).
    pub fn packs(&self) -> &crate::pack::Packs {
        self.asset_registry.packs()
    }

    /// Says the package `id` is the folder `folder`, which holds its `assets` and `shaders`, so a
    /// path in it - `acme.physics://models/rock.glb` - is read from there from now on, in place of
    /// any folder it was. See [`crate::packages`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPackage`] for an id that is not one.
    pub fn put_package(&mut self, id: &str, folder: &std::path::Path) -> AbyssResult<()> {
        self.asset_registry.packages().put(id, folder.to_path_buf())
    }

    /// Takes the package `id` out, so nothing more is read from it, and says whether there was
    /// one; what was read from it already stays as it is.
    pub fn take_out_package(&mut self, id: &str) -> bool {
        self.asset_registry.packages().take_out(id)
    }

    /// The shader a material runs, or `None` for Bevy's own surface.
    pub fn shader_of(&self, material: u64) -> AbyssResult<Option<u64>> {
        self.asset_registry.shader_of(material)
    }

    /// Gives a mesh a name; see [`crate::asset::AssetRegistry::name_mesh`] for why meshes only.
    pub fn name_mesh(&mut self, name: &str, id: u64) -> AbyssResult<()> {
        self.asset_registry.name_mesh(name, id)
    }

    /// The mesh a name refers to, if anything named one - or, for one of the engine's primitives,
    /// the engine's, made the first time it is asked for in a world with assets; see
    /// [`crate::primitive`].
    pub fn mesh_by_name(&mut self, name: &str) -> Option<u64> {
        // A primitive goes through the registry's own path even when it has been made, which keeps
        // one the engine let go of - Stop does, to one first asked for while a game played - for
        // good again.
        let Some(primitive) = crate::primitive::Primitive::named(name) else {
            return self.asset_registry.mesh_by_name(name);
        };

        self.with_registry(|world, registry| registry.primitive_mesh(world, primitive)).ok()
    }

    /// What a mesh is called, if anything named it.
    pub fn mesh_name(&self, id: u64) -> Option<&str> {
        self.asset_registry.mesh_name(id)
    }

    /// The image of one of the engine's shapes, by its name, made the first time it is asked for in
    /// a world with assets; see [`crate::sprite::Shape`]. `None` for any other name.
    pub fn image_by_name(&mut self, name: &str) -> Option<u64> {
        let shape = crate::sprite::Shape::named(name)?;

        self.with_registry(|world, registry| registry.shape_image(world, shape)).ok()
    }

    /// What an image is called: the name of the engine's shape it is, if it is one.
    pub fn image_name(&self, id: u64) -> Option<&str> {
        self.asset_registry.image_name(id)
    }

    /// What image an entity's sprite draws, as the id the caller holds; see
    /// [`crate::asset::sprite_image`].
    pub fn sprite_image(&self, entity: u64) -> Option<u64> {
        let entity = Entity::try_from_bits(entity)?;
        crate::asset::sprite_image(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// The size an entity's sprite takes from its image, in pixels; see
    /// [`crate::sprite::natural_size`].
    pub fn sprite_natural_size(&self, entity: u64) -> Option<[f32; 2]> {
        let entity = Entity::try_from_bits(entity)?;
        crate::sprite::natural_size(self.try_bevy_world().ok()?, entity).map(|size| size.to_array())
    }

    /// Has an entity's sprite draw an image, giving it a sprite if it has none; see
    /// [`crate::asset::set_sprite_image`]. False where the entity is gone.
    ///
    /// # Errors
    ///
    /// As [`crate::asset::set_sprite_image`], and as
    /// [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a world that cannot be reached.
    pub fn set_sprite_image(&mut self, entity: u64, image: u64) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        let set = self.with_registry(|world, registry| {
            let set = crate::asset::set_sprite_image(world, registry, entity, image)?;

            // The file its image was read from, for its Pixels Per Unit, as a scene's image choice
            // names it: an image given by code is drawn at its file's size, as one a scene gives
            // is, not a hundred pixels a unit; and a slice of the image it had is let go of.
            if set && image != crate::asset::NO_ASSET {
                let path = registry.asset_path(image)?;
                if !path.is_empty() {
                    crate::sprite::sheet::show(world, entity, path, None);
                }
            }
            Ok(set)
        });

        // A sprite given where there was none moves the entity to another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set
    }

    /// Has an entity's sprite draw the slice called `name` of an image cut into slices, giving it a
    /// sprite if it has none; see [`crate::sprite::sheet::show_named`]. False where the entity is
    /// gone.
    ///
    /// # Errors
    ///
    /// As [`crate::sprite::sheet::show_named`], and as
    /// [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a world that cannot be reached.
    pub fn set_sprite_slice(&mut self, entity: u64, image: u64, name: &str) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        let set = self.with_registry(|world, registry| {
            crate::sprite::sheet::show_named(world, registry, entity, image, name)
        });

        // A sprite given where there was none moves the entity to another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set
    }

    /// Has an entity's sprite drawn at another frame - the image at `path`, and the slice of it of
    /// identity `slice` or the whole of it - by a stand-in that is never saved; see
    /// [`crate::sprite::preview`]. False where the entity is gone.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, and what loading the
    /// image refuses.
    pub fn preview_sprite_frame(
        &mut self,
        entity: u64,
        path: &str,
        slice: Option<u64>,
    ) -> AbyssResult<bool> {
        crate::asset::validate_path(path)?;
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        self.with_registry(|world, registry| {
            crate::sprite::preview::show(world, registry, entity, path, slice)
        })
    }

    /// Stops drawing an entity's sprite at another frame; see [`crate::sprite::preview::end`].
    /// False where it was not.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a world that cannot be reached.
    pub fn end_sprite_preview(&mut self, entity: u64) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };
        Ok(crate::sprite::preview::end(self.try_bevy_world_mut()?, entity))
    }

    /// The assets the engine has created for this world.
    pub fn assets(&self) -> &crate::asset::AssetRegistry {
        &self.asset_registry
    }

    /// [`crate::asset::AssetRegistry::follow_replaced`], after values were put back onto entities.
    pub(crate) fn follow_replaced_materials(&mut self) {
        if let Ok(world) = hosted_world_mut(&mut self.hosted) {
            self.asset_registry.follow_replaced(world);
        }
    }

    /// Starts preparing what a game will draw: each mesh of `draws` with its material, and the
    /// instance under each of `roots`, drawn once where nobody sees it so the pipelines they take
    /// are compiled before they are seen. Gives the batch, which [`prepared`](Self::prepared) asks
    /// after; the entities it is given are despawned as it is done. See [`crate::prepare`].
    ///
    /// # Errors
    ///
    /// What [`crate::asset::attach_meshes`] says of a mesh or a material, and
    /// [`AbyssError::EntityNotFound`] for a root that is not there; nothing is started then.
    pub fn prepare(&mut self, draws: &[(u64, u64)], roots: &[u64]) -> AbyssResult<u64> {
        let roots = roots
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::EntityNotFound(bits)))
            .collect::<AbyssResult<Vec<Entity>>>()?;
        let (meshes, materials): (Vec<u64>, Vec<u64>) = draws.iter().copied().unzip();

        let world = self.try_bevy_world_mut()?;
        let drawn: Vec<Entity> =
            draws.iter().map(|_| world.spawn(crate::engine::EngineOwned).id()).collect();
        let given = self.with_registry(|world, registry| {
            crate::asset::attach_meshes(world, registry, &drawn, &meshes, &materials)
        });

        let begun =
            given.and_then(|_| crate::prepare::begin(self.bevy_world_mut(), drawn.clone(), &roots));
        if begun.is_err() {
            for entity in drawn {
                if let Ok(entity) = self.bevy_world_mut().get_entity_mut(entity) {
                    entity.despawn();
                }
            }
        }
        // What it spawned, and what it gave them and the roots, moved rows a chunk may point at.
        self.invalidate();
        begun
    }

    /// Whether batch `batch` of [`prepare`](Self::prepare) is done: true once it is, and for one
    /// never begun.
    pub fn prepared(&self, batch: u64) -> bool {
        self.try_bevy_world().map_or(true, |world| crate::prepare::done(world, batch))
    }

    /// What mesh and material an entity is drawn with, as the ids the caller holds.
    pub fn mesh_of(&self, entity: Entity) -> Option<(u64, u64)> {
        crate::asset::mesh_of(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// What mesh an entity carries, as the id the caller holds, material or no material; see
    /// [`crate::asset::mesh_carried`].
    pub fn mesh_carried(&self, entity: Entity) -> Option<u64> {
        crate::asset::mesh_carried(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// A mesh's corners and triangles as the main world holds it, imported or made: what a collider
    /// of it is made of. `None` for a mesh not loaded yet, or one [`crate::asset::geometry`] cannot
    /// read.
    ///
    /// # Errors
    ///
    /// What [`crate::asset::AssetRegistry::mesh`] says of an id that names no mesh.
    pub fn mesh_geometry(&self, mesh: u64) -> AbyssResult<Option<crate::asset::Geometry>> {
        let handle = self.asset_registry.mesh(mesh)?;
        let world = self.try_bevy_world()?;
        Ok(world
            .get_resource::<bevy_asset::Assets<bevy_mesh::Mesh>>()
            .and_then(|meshes| meshes.get(&handle))
            .and_then(crate::asset::geometry))
    }

    /// What material an entity is drawn with, as the id the caller holds, mesh or no mesh.
    pub fn material_of(&self, entity: Entity) -> Option<u64> {
        crate::asset::material_of(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }
}
