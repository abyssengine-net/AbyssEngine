//! Shaders: loaded by path, compiled variants, and the materials that run a game's shader.

use super::*;
use crate::material_values::{MaterialValue, StandardValue};

/// A game's shaders and the materials that run them; see [`crate::shading`].
impl AssetRegistry {
    /// Where shader files are read from from now on: the world's `shaders` folder.
    pub fn set_shader_folder(&mut self, folder: PathBuf) {
        self.roots.shaders = folder;
    }

    /// Reads a shader file out of the `shaders` folder and returns the id it is known by.
    ///
    /// **At once, not on the asset server's time**, unlike an image or a model: a shader is a few
    /// kilobytes of text, and reading it here is what lets what it takes be known the moment it is
    /// asked for - a script sets a material's values on the next line. The file is compiled by
    /// the renderer when something is first drawn with it, and a mistake in it is said in the log
    /// then. Asking for one file twice gives one id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path leaving the folder;
    /// [`AbyssError::InvalidShader`] for a file that cannot be read, or whose values cannot be (see
    /// [`crate::shading::layout`]); [`AbyssError::AssetsNotEnabled`] with no asset collections in
    /// the world.
    pub fn load_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        if let Some(&found) = self.loaded_shaders.get(path) {
            self.shaders.hold(found);
            return Ok(found);
        }

        self.fetch_shader(world, path)
    }

    /// A shader as something the registry loads for itself asks for it - a material file's - which
    /// adds no hold to one loaded already: the material holds it with a handle of its own.
    pub(super) fn fetch_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        if let Some(&found) = self.loaded_shaders.get(path) {
            return Ok(found);
        }

        if let Some(id) = self.load_packed_shader(world, path)? {
            return Ok(id);
        }

        let source = crate::shading::read(&self.roots, path)?;
        let layout = crate::shading::layout::read(&source)?;

        let shader = crate::shading::game_shader(source, path);
        let imports = shader.imports.clone();
        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let id = self.shaders.insert(shaders.add(shader));

        self.layouts.insert(id, layout);
        self.paths.insert(id, path.to_owned());
        self.loaded_shaders.insert(path.to_owned(), id);
        let imports = self.fetch_imports(world, &imports)?;
        self.shader_imports.insert(id, imports);
        Ok(id)
    }

    /// Reads every file of the game's that a shader imports, by the module its path names it
    /// ([`crate::shading::game_shader`]), and every one those import: Bevy composes a shader only
    /// once it holds every module it imports, and waits silently for a missing one. An import Bevy
    /// holds already (its library, a file read before) is left, and one no file is, left to Bevy to
    /// say.
    ///
    /// Gives back every game file the shader imports, read now or before, for the shader to hold
    /// ([`shader_imports`](Self::shader_imports)): Bevy keeps a shader its pipelines were made
    /// with, and Stop letting go of what the game read would otherwise take its imports from under
    /// it.
    pub(super) fn fetch_imports(
        &mut self,
        world: &mut World,
        imports: &[bevy_shader::ShaderImport],
    ) -> AbyssResult<Vec<Handle<Shader>>> {
        let shaders = world.get_resource::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let held: Vec<&bevy_shader::ShaderImport> =
            shaders.iter().map(|(_, shader)| &shader.import_path).collect();
        let mut kept: Vec<Handle<Shader>> = self
            .loaded_shaders
            .values()
            .filter_map(|&id| self.shaders.handle(id).ok())
            .filter(|handle| {
                shaders.get(handle).is_some_and(|shader| imports.contains(&shader.import_path))
            })
            .collect();
        let wanted: Vec<&bevy_shader::ShaderImport> =
            imports.iter().filter(|import| !held.contains(import)).collect();
        if wanted.is_empty() {
            return Ok(kept);
        }

        for (prefix, folder) in self.roots.shader_folders() {
            for under in crate::shading::variants::shader_files_under(&folder) {
                let path = format!("{prefix}{under}");
                if wanted.contains(&&crate::shading::game_module(&path))
                    && !self.loaded_shaders.contains_key(&path)
                {
                    let id = self.fetch_shader(world, &path)?;
                    kept.push(self.shaders.handle(id)?);
                }
            }
        }

        Ok(kept)
    }

    /// A game's shader out of a pack a built game reads, if one holds it: its layout, and its
    /// compiled variants, which every draw of it is given - there is no text to draw from.
    pub(super) fn load_packed_shader(
        &mut self,
        world: &mut World,
        path: &str,
    ) -> AbyssResult<Option<u64>> {
        let name = crate::packages::shader_named(path);
        let Some((pack, entry)) =
            self.packs.named(&name).map(|(pack, entry)| (pack.clone(), entry.clone()))
        else {
            return Ok(None);
        };
        if entry.kind != EntryKind::Shader || entry.part != 0 {
            return Ok(None);
        }

        let layout = crate::pack::layout_of(&name, &pack.read(&entry)?)?;

        let mut variants = std::collections::HashMap::new();
        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        for (holder, part) in self.packs.parts_after(entry.id) {
            let bytes = holder.read(&part)?;
            let (target, switches, spirv) = crate::pack::variant_of(&part.name, &bytes)?;
            // A web game's pack holds WebGPU's and WebGL2's, whose switches may be the same.
            if !target.drawn_here() {
                continue;
            }
            let shader = crate::shading::variants::compiled_shader(
                spirv.to_vec(),
                format!("{path}#compiled/{}", part.part),
            );
            variants.insert(Variant::parse(switches)?, shaders.add(shader));
        }

        // Its own handle the placeholder: what a pipeline draws is always a compiled variant.
        let id = self.shaders.insert(crate::shading::PLACEHOLDER);
        self.compiled
            .get_or_insert_with(HashMap::default)
            .insert(path.to_owned(), Arc::new(CompiledVariants::new(path, variants)));

        self.layouts.insert(id, layout);
        self.paths.insert(id, path.to_owned());
        self.loaded_shaders.insert(path.to_owned(), id);
        Ok(Some(id))
    }

    /// Mounts the pack at `path` over any mounted already, so every load looks in it before the
    /// project's folder, and says how many entries it holds.
    ///
    /// # What a mounted pack changes
    ///
    /// **Its entries' identities are known**, each asset's part 0 by its path, as an index the
    /// editor gives says where each file is; see [`use_asset_index`](Self::use_asset_index). **A
    /// game's shaders are drawn from their compiled variants**, as a built game's are: a pack holds
    /// no WGSL. And what it holds is found by path - an image, a model's meshes, a material, a
    /// shader - read from it in place of the folder.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPack`] for a file that is not a pack this build reads.
    pub fn mount_pack(&mut self, world: &mut World, path: &std::path::Path) -> AbyssResult<usize> {
        let pack = Pack::open(path)?;
        let entries = pack.entries().len();

        // Each asset's identity, by its path: not what a model carries, named by a label, nor the
        // build's settings, which are no asset and carry the identity of none, nor its catalog. A
        // sound, a data asset, a clip or a prefab an importer made is named by its label too, under
        // an identity of its own, which a slot or a key names it by.
        for entry in pack.entries() {
            if entry.part == 0
                && (!entry.name.contains('#')
                    || matches!(
                        entry.kind,
                        EntryKind::Audio
                            | EntryKind::DataAsset
                            | EntryKind::AnimationClip
                            | EntryKind::Prefab
                    ))
                && !matches!(entry.kind, EntryKind::Settings | EntryKind::Catalog)
            {
                self.index.insert(entry.id, &entry.name);
            }
        }

        // A font imported from a file of a kind a package's importer reads, read by that kind's
        // extension (`crate::ui::imported_fonts`).
        #[cfg(feature = "ui")]
        let font_kinds: Vec<String> = pack
            .entries()
            .iter()
            .filter(|entry| entry.kind == EntryKind::Font)
            .filter_map(|entry| {
                entry.name.rsplit_once('.').map(|(_, extension)| extension.to_owned())
            })
            .collect();

        self.packs.mount(pack);
        if let Some(shared) = world.get_resource::<crate::pack::reader::SharedPacks>() {
            shared.set(&self.packs);
        }
        #[cfg(feature = "ui")]
        for extension in font_kinds {
            crate::ui::imported_fonts::read_as_font(world, &extension);
        }
        self.use_compiled_shaders(world, true)?;
        Ok(entries)
    }

    /// Takes away the pack mounted from `path`, and says whether one was: what a game does with a
    /// pack it no longer needs, a level it has left. What was loaded from it stays loaded; what is
    /// loaded after is found in the packs left, and the folder. The identities it gave stay known,
    /// so one loaded by its identity after is looked for by its path, and not found if nothing else
    /// has it.
    pub fn unmount_pack(&mut self, path: &std::path::Path) -> bool {
        self.packs.unmount(path).is_some()
    }

    /// The packs mounted, the first mounted first; see [`mount_pack`](Self::mount_pack).
    pub fn packs(&self) -> &Packs {
        &self.packs
    }

    /// Reads a shader file again, if it has been read, and says whether it had.
    ///
    /// The shader is replaced in place, so everything running it is drawn with what the file says
    /// now - Bevy compiles it again when its asset changes. Every material running it keeps each
    /// value whose name, kind and size are the same; see [`ShaderMaterial::carried`].
    ///
    /// # Errors
    ///
    /// As [`load_shader`](Self::load_shader). **A file whose values cannot be read leaves the
    /// shader as it was**: a half-typed struct is a moment in somebody's editing, not a reason for
    /// every material running it to lose its values.
    pub fn reload_shader(&mut self, world: &mut World, path: &str) -> AbyssResult<bool> {
        let Some(&id) = self.loaded_shaders.get(path) else {
            return Ok(false);
        };

        let source = crate::shading::read(&self.roots, path)?;
        let now = crate::shading::layout::read(&source)?;
        let handle = self.shaders.handle(id)?;

        let read = crate::shading::game_shader(source, path);
        let imports = read.imports.clone();
        if let Some(mut shaders) = world.get_resource_mut::<Assets<Shader>>()
            && let Some(mut shader) = shaders.get_mut(&handle)
        {
            *shader = read;
        }
        let imports = self.fetch_imports(world, &imports)?;
        self.shader_imports.insert(id, imports);

        let was = self.layouts.insert(id, now.clone()).unwrap_or_default();

        if let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() {
            for (&material, _) in self.runs.iter().filter(|&(_, &shader)| shader == id) {
                if let Ok(handle) = self.shaded.handle(material)
                    && let Some(mut running) = materials.get_mut(&handle)
                {
                    let carried = running.carried(&was, &now);
                    *running = carried;
                }
            }
        }

        Ok(true)
    }

    /// What a material running the shader `shader` draws its variants with now: where they are
    /// written down, and, while compiled ones are used, the shader's compiled variants - none yet,
    /// for a shader nobody has given any, so that it draws magenta as a built game would.
    pub(super) fn variants_of(&mut self, shader: u64) -> ShaderVariants {
        let Some(path) = self.paths.get(&shader).cloned() else {
            return ShaderVariants::default();
        };

        let drawn = self.drawn.entry(path.clone()).or_default().clone();
        let compiled = self.compiled.as_mut().map(|compiled| {
            compiled
                .entry(path.clone())
                .or_insert_with(|| Arc::new(CompiledVariants::new(&path, Default::default())))
                .clone()
        });

        ShaderVariants::new(Some(drawn), compiled)
    }

    /// Every variant drawing has asked a shader for since the caller last read them, a line each:
    /// the shader's path, a tab, and the variant as [`Variant`] writes it. What the editor
    /// compiles.
    ///
    /// They stay until [`drawn_variants_read`](Self::drawn_variants_read) says they were read, so a
    /// caller that asks how long they are first loses none.
    pub fn drawn_variants(&mut self) -> &str {
        let mut paths: Vec<&String> = self.drawn.keys().collect();
        paths.sort();

        for path in paths {
            for variant in self.drawn[path].take() {
                self.drawn_unread.push_str(&format!("{path}\t{variant}\n"));
            }
        }

        &self.drawn_unread
    }

    /// Says the variants [`drawn_variants`](Self::drawn_variants) gave were read.
    pub fn drawn_variants_read(&mut self) {
        self.drawn_unread.clear();
    }

    /// Forgets which variants of the shader at `path` drawing has asked for, so the next draw of
    /// each is written down again: what the editor does when somebody clears them.
    pub fn forget_variants(&mut self, path: &str) {
        if let Some(drawn) = self.drawn.get(path) {
            drawn.forget();
        }
    }

    /// The compiled variants the shader at `path` is drawn from, while compiled ones are used.
    pub fn compiled_variants(&self, path: &str) -> Option<&Arc<CompiledVariants>> {
        self.compiled.as_ref().and_then(|compiled| compiled.get(path))
    }

    /// Whether a game's shaders are drawn from their compiled variants.
    pub fn uses_compiled_shaders(&self) -> bool {
        self.compiled.is_some()
    }

    /// Draws every game shader from its compiled variants from now on - none, until
    /// [`use_compiled_variants`](Self::use_compiled_variants) gives a shader some, so magenta - or,
    /// with `on` false, from its text again.
    ///
    /// **As a built game draws them**, which is what it is for: a variant nobody compiled draws
    /// magenta and is said in the log. Every material running a shader is given what it draws its
    /// variants with now, so its pipelines are made again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn use_compiled_shaders(&mut self, world: &mut World, on: bool) -> AbyssResult<()> {
        if on == self.compiled.is_some() {
            return Ok(());
        }

        self.compiled = on.then(HashMap::default);
        self.rekey(world, None)
    }

    /// The compiled variants of the shader at `path`, each a SPIR-V file read now, in place of any
    /// it had: what it is drawn from while compiled ones are used. Says whether they are; while
    /// shaders are drawn from their text the files are not read, and nothing is kept.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidShader`] for a file that cannot be read, and
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn use_compiled_variants(
        &mut self,
        world: &mut World,
        path: &str,
        variants: &[(Variant, PathBuf)],
    ) -> AbyssResult<bool> {
        if self.compiled.is_none() {
            return Ok(false);
        }

        let mut shaders =
            world.get_resource_mut::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let mut compiled = std::collections::HashMap::new();

        for (at, (variant, artifact)) in variants.iter().enumerate() {
            let bytes = std::fs::read(artifact).map_err(|error| {
                AbyssError::InvalidShader(format!(
                    "`{}`, a compiled variant of {path}, cannot be read: {error}",
                    artifact.display()
                ))
            })?;

            // A path of its own, not the text's: Bevy's shader cache knows a shader by its path as
            // well as by its id, for whatever imports it by path.
            let shader =
                crate::shading::variants::compiled_shader(bytes, format!("{path}#compiled/{at}"));
            compiled.insert(variant.clone(), shaders.add(shader));
        }

        if let Some(kept) = self.compiled.as_mut() {
            kept.insert(path.to_owned(), Arc::new(CompiledVariants::new(path, compiled)));
        }

        self.rekey(world, Some(path))?;
        Ok(true)
    }

    /// Gives every material running a game shader - or, with `only`, the shader at that path -
    /// what it draws its variants with now. One given the same as it had is left alone.
    pub(super) fn rekey(&mut self, world: &mut World, only: Option<&str>) -> AbyssResult<()> {
        let running: Vec<(u64, u64)> =
            self.runs.iter().map(|(&material, &shader)| (material, shader)).collect();
        let mut given = Vec::new();

        for (material, shader) in running {
            if only.is_some_and(|only| self.paths.get(&shader).map(String::as_str) != Some(only)) {
                continue;
            }

            if let Ok(handle) = self.shaded.handle(material) {
                given.push((handle, self.variants_of(shader)));
            }
        }

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        for (handle, variants) in given {
            if let Some(mut running) = materials.get_mut(&handle)
                && running.variants != variants
            {
                running.variants = variants;
            }
        }

        Ok(())
    }

    /// A compiler of the game's shaders as their files are now, against Bevy's shader library as
    /// this world holds it, for `target`: its GPU, or WebGL2; see [`Compiler`].
    ///
    /// The library is every WGSL shader the world holds that names an import path - what a game's
    /// shader can `#import` - but the game's own, which the compiler reads from their files.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no asset collections in the world, and
    /// [`AbyssError::InvalidShader`] for a file in the `shaders` folder that cannot be read.
    pub fn shader_compiler(&self, world: &World, target: Target) -> AbyssResult<Compiler> {
        let shaders = world.get_resource::<Assets<Shader>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let game: Vec<bevy_asset::AssetId<Shader>> = self
            .loaded_shaders
            .values()
            .filter_map(|&id| self.shaders.handle(id).ok())
            .map(|handle| handle.id())
            .collect();

        let library = shaders
            .iter()
            .filter(|(id, shader)| {
                !game.contains(id)
                    && matches!(
                        shader.source,
                        bevy_shader::Source::Wesl(_) | bevy_shader::Source::Wgsl(_)
                    )
                    && matches!(shader.import_path, bevy_shader::ShaderImport::Custom(_))
            })
            .map(|(_, shader)| shader.clone());

        Compiler::new(library, Device::for_target(target), &self.roots.shader_folders())
    }

    /// What a shader takes; for a material running one, what its shader takes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no shader
    /// and no material running one.
    pub fn shader_layout(&self, id: u64) -> AbyssResult<&ShaderLayout> {
        let shader = self.shader_of_any(id)?;
        self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(id))
    }

    /// The shader an id is, or the one a material runs.
    pub(super) fn shader_of_any(&self, id: u64) -> AbyssResult<u64> {
        match AssetKind::of(id) {
            Some(AssetKind::Shader) if self.shaders.contains(id) => Ok(id),
            Some(AssetKind::Shader) => Err(self.shaders.missing(id)),
            Some(AssetKind::ShaderMaterial) => {
                self.runs.get(&id).copied().ok_or_else(|| self.shaded.missing(id))
            }
            _ => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// The shader a material runs, or `None` for one that runs Bevy's own.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn shader_of(&self, material: u64) -> AbyssResult<Option<u64>> {
        match AssetKind::of(material) {
            Some(AssetKind::ShaderMaterial) => self.shader_of_any(material).map(Some),
            Some(AssetKind::Material) => self.materials.handle(material).map(|_| None),
            _ => Err(AbyssError::AssetNotFound(material)),
        }
    }

    /// Makes a material that runs a shader, its values what the shader says they start as.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no shader,
    /// and [`AbyssError::AssetsNotEnabled`] with no asset collections in the world.
    pub fn create_shader_material(&mut self, world: &mut World, shader: u64) -> AbyssResult<u64> {
        if AssetKind::of(shader) != Some(AssetKind::Shader) {
            return Err(AbyssError::AssetNotFound(shader));
        }

        let handle = self.shaders.handle(shader)?;
        let variants = self.variants_of(shader);
        let layout = self.layouts.get(&shader).ok_or(AbyssError::AssetNotFound(shader))?;
        let mut built = ShaderMaterial::new(handle, layout);
        built.variants = variants;
        built.default_prepass = default_prepass(world);

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let id = self.shaded.insert(materials.add(built));

        self.runs.insert(id, shader);
        Ok(id)
    }

    /// Gives one of a material's values new words: one for each of its numbers.
    ///
    /// For everything drawn with the material, as a change to Bevy's own surface is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a material that does not run a shader, a name its shader
    /// does not take, or words of the wrong count; [`AbyssError::AssetNotFound`] or
    /// [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn set_value(
        &mut self,
        world: &mut World,
        material: u64,
        name: &str,
        words: &[u32],
    ) -> AbyssResult<()> {
        let value = self.material_value(material, name)?;
        let words = value.fit(words);

        if words.len() != value.count() {
            return Err(AbyssError::InvalidMaterial(format!(
                "`{name}` holds {} numbers, and {} were given",
                value.count(),
                words.len()
            )));
        }

        match &value {
            MaterialValue::Shaded { material: asset, param } => {
                let mut materials = world
                    .get_resource_mut::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let mut running =
                    materials.get_mut(*asset).ok_or(AbyssError::AssetNotFound(material))?;
                running.write(param, words);
            }
            MaterialValue::Standard { .. } => {
                let numbers: Vec<f32> = words.iter().map(|&word| f32::from_bits(word)).collect();
                if !world.contains_resource::<Assets<StandardMaterial>>() {
                    return Err(AbyssError::AssetsNotEnabled);
                }
                if !value.write(world, &numbers) {
                    return Err(AbyssError::AssetNotFound(material));
                }
            }
        }
        Ok(())
    }

    /// The words one of a material's values holds now, one for each of its numbers.
    ///
    /// # Errors
    ///
    /// As [`set_value`](Self::set_value).
    pub fn get_value(&self, world: &World, material: u64, name: &str) -> AbyssResult<Vec<u32>> {
        match self.material_value(material, name)? {
            MaterialValue::Shaded { material: asset, param } => {
                let materials = world
                    .get_resource::<Assets<ShaderMaterial>>()
                    .ok_or(AbyssError::AssetsNotEnabled)?;
                let running = materials.get(asset).ok_or(AbyssError::AssetNotFound(material))?;
                Ok(running.read(&param))
            }
            standard @ MaterialValue::Standard { .. } => {
                let numbers = standard.read(world).ok_or(AbyssError::AssetNotFound(material))?;
                Ok(numbers.into_iter().map(f32::to_bits).collect())
            }
        }
    }

    /// The value `name` of the material `material`, which code sets by its key and a tween moves:
    /// one of the shader's it runs, or one of Bevy's own surface by a [`StandardValue`]'s name.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a name the material has no value of;
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn material_value(&self, material: u64, name: &str) -> AbyssResult<MaterialValue> {
        if AssetKind::of(material) == Some(AssetKind::ShaderMaterial)
            && self.shaded.contains(material)
        {
            let (handle, param) = self.value(material, name)?;
            return Ok(MaterialValue::Shaded { material: handle.id(), param });
        }

        let handle = self.material(material)?;
        let value = StandardValue::named(name).ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "{} is Bevy's own surface, which has no value called `{name}`; it has {}",
                named(material),
                listed(StandardValue::ALL.iter().map(|value| value.name()))
            ))
        })?;
        Ok(MaterialValue::Standard { material: handle.id(), value })
    }

    /// Says how a material running a shader is drawn over what is behind it, for everything drawn
    /// with it; see [`crate::shading`]. A UI element's is blended by its pipeline whatever it says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for a material that does not run a shader;
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn set_shader_alpha(
        &mut self,
        world: &mut World,
        material: u64,
        alpha: AlphaKind,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let current = materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha;

        // Changed only where it differs, as every change of a material is a new bind group.
        if current != alpha {
            materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha = alpha;
        }

        Ok(())
    }

    /// How a material running a shader is drawn over what is behind it.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn shader_alpha(&self, world: &World, material: u64) -> AbyssResult<AlphaKind> {
        let handle = self.shaded_handle(material)?;
        let materials =
            world.get_resource::<Assets<ShaderMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.alpha)
    }

    /// Says whether a material running a shader is drawn from both sides: its back faces drawn too,
    /// in every pass, where one drawn from one side has them culled.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn set_shader_double_sided(
        &mut self,
        world: &mut World,
        material: u64,
        on: bool,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let current =
            materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided;

        // Changed only where it differs, as the alpha mode is.
        if current != on {
            materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided =
                on;
        }

        Ok(())
    }

    /// Whether a material running a shader is drawn from both sides.
    ///
    /// # Errors
    ///
    /// As [`set_shader_alpha`](Self::set_shader_alpha).
    pub fn shader_double_sided(&self, world: &World, material: u64) -> AbyssResult<bool> {
        let handle = self.shaded_handle(material)?;
        let materials =
            world.get_resource::<Assets<ShaderMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(materials.get(&handle).ok_or(AbyssError::AssetNotFound(material))?.double_sided)
    }

    /// The material's handle and the value called `name` its shader takes.
    pub(super) fn value(
        &self,
        material: u64,
        name: &str,
    ) -> AbyssResult<(Handle<ShaderMaterial>, crate::shading::ShaderParam)> {
        let handle = self.shaded_handle(material)?;
        let layout = self.shader_layout(material)?;

        let param = layout.param(name).cloned().ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "{} takes no value called `{name}`; it takes {}",
                self.shader_name(material),
                listed(layout.params.iter().map(|param| param.name.as_str()))
            ))
        })?;

        Ok((handle, param))
    }

    /// Gives a material's texture slot called `name` an image, or empties it with [`NO_ASSET`].
    ///
    /// # Errors
    ///
    /// As [`set_value`](Self::set_value) for the material and the name, and
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no image.
    pub fn set_texture(
        &mut self,
        world: &mut World,
        material: u64,
        name: &str,
        image: u64,
    ) -> AbyssResult<()> {
        let handle = self.shaded_handle(material)?;
        let layout = self.shader_layout(material)?;

        let slot = layout.texture(name).ok_or_else(|| {
            AbyssError::InvalidMaterial(format!(
                "{} takes no texture called `{name}`; it takes {}",
                self.shader_name(material),
                listed(layout.textures.iter().flatten().map(String::as_str))
            ))
        })?;

        let texture = match image {
            NO_ASSET => None,
            image => Some(self.image(image)?),
        };

        let mut materials = world
            .get_resource_mut::<Assets<ShaderMaterial>>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        let mut running = materials.get_mut(&handle).ok_or(AbyssError::AssetNotFound(material))?;

        if let Some(slot) = running.texture_mut(slot) {
            *slot = texture;
        }

        Ok(())
    }

    /// The handle a material running a shader is known by.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidMaterial`] for Bevy's own surface, and [`AbyssError::AssetNotFound`]
    /// or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn shaded_handle(&self, material: u64) -> AbyssResult<Handle<ShaderMaterial>> {
        match AssetKind::of(material) {
            Some(AssetKind::ShaderMaterial) => self.shaded.handle(material),
            Some(AssetKind::Material) => Err(AbyssError::InvalidMaterial(format!(
                "{} is Bevy's own surface, described by numbers rather than run by a shader",
                named(material)
            ))),
            _ => Err(AbyssError::AssetNotFound(material)),
        }
    }

    /// The shader file a material runs, for a message.
    pub(super) fn shader_name(&self, material: u64) -> String {
        self.shader_of_any(material)
            .ok()
            .and_then(|shader| self.paths.get(&shader))
            .map_or_else(|| named(material), |path| format!("`{path}`"))
    }

    /// The material an id names, of whichever type.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id naming no material.
    pub fn any_material(&self, id: u64) -> AbyssResult<AnyMaterial> {
        match AssetKind::of(id) {
            Some(AssetKind::Material) => self.materials.handle(id).map(AnyMaterial::Standard),
            Some(AssetKind::ShaderMaterial) => self.shaded.handle(id).map(AnyMaterial::Shaded),
            _ => Err(AbyssError::AssetNotFound(id)),
        }
    }

    /// The id a handle to a material running a shader is known by.
    pub fn shaded_id(&self, handle: &Handle<ShaderMaterial>) -> Option<u64> {
        self.shaded.id_of(handle.id())
    }

    /// The handle a shader id names.
    pub fn shader_handle(&self, id: u64) -> AbyssResult<Handle<Shader>> {
        self.shaders.handle(id)
    }
}

/// Bevy's own prepass shader, which a material running a shader draws its prepass with unless it
/// is cut out; none in a world with no renderer. See [`crate::shading::DefaultPrepass`].
pub(super) fn default_prepass(world: &World) -> Option<Handle<bevy_shader::Shader>> {
    world.get_resource::<crate::shading::DefaultPrepass>().map(|bevy| bevy.0.clone())
}
