//! A model's clips and skins, read from its `.abyanim` file as its meshes are read from its
//! `.abymesh`: from its import in the project's cache, or from a pack.
//!
//! # A clip has an id
//!
//! `models/fox.gltf#Walk` names the model's clip `Walk`, as `models/fox.gltf#Mesh0/Primitive0`
//! names one of its meshes, and [`AssetRegistry::load_clip`] gives it an id of the clip kind, held
//! and released like any other (see [`super::held`]). Its asset is reserved at once and filled in
//! when the model's file is read, on Bevy's IO threads, so a clip can be played as soon as it is
//! requested and moves what it plays on once it has loaded.
//!
//! # Read once per model, and again on reimport
//!
//! A model's file is read whole the first time a clip or a mesh of it is requested, and kept: its
//! skins, which every mesh drawn with one needs, and its clips, converted to Bevy's as each is
//! requested. A reimported model (another Loop ticked, say) is read again, and every loaded clip
//! of it updated in place, so whatever plays it plays it as it now is.
//!
//! # A clip relative to its first frame
//!
//! An additive layer applies a clip's motion relative to its own first frame
//! ([`crate::model::animation::Clip::relative`]): [`AssetRegistry::load_relative_clip`] gives
//! that its own clip beside the original, loaded, reread and released with it.
//!
//! # A clip file
//!
//! `sprites/coin.anim` names a clip file's one clip ([`crate::animation::clip_file`]): read when
//! requested (from a pack the game reads, else from the asset folder) and reread into the same id
//! when the editor saves it ([`AssetRegistry::reload_clip_file`]). The images its frames show are
//! loaded, held and released with it; its frames are kept for the animators that play it
//! ([`crate::animation::frames`]). A file that cannot be read fails, with a log message.
//!
//! # A skin belongs to a mesh
//!
//! The import says which meshes each skin draws ([`crate::model::animation`]). A model mesh
//! loaded after its file is read is drawn with its skin from then on, and an entity drawn with it
//! is marked [`SkinPending`] for its animator to bind ([`crate::animation`]), whichever comes
//! first, the file or the entity.

use std::path::PathBuf;
use std::sync::Arc;

use bevy_animation::AnimationClip;
use bevy_asset::{Assets, Handle};
use bevy_ecs::entity::Entity;
use bevy_ecs::world::World;
use bevy_mesh::Mesh3d;
use bevy_mesh::skinning::{SkinnedMesh, SkinnedMeshInverseBindposes};
use bevy_platform::collections::HashMap;

use super::{AssetRegistry, AssetState, validate_path};
use crate::animation::clip_file::{self, ClipFile};
use crate::animation::frames::{ClipFrames, Frame};
use crate::animation::{SkinBinding, SkinPending, still};
use crate::error::{AbyssError, AbyssResult};
use crate::model::animation::AnimationFile;
use crate::pack::EntryKind;

/// What a pack calls a model's skins and clips: the model's path and this.
pub const PACKED_LABEL: &str = "#Animation";

/// What a clip's relative version is kept by after the clip's path: what no path has.
pub(crate) const RELATIVE: &str = "\0relative";

/// A model's skins and clips: read, on their way, or neither yet.
#[derive(Debug, Default)]
pub(super) struct ModelAnimation {
    /// What was read, and each skin as it is bound.
    landed: Option<Landed>,
    /// The read on its way, if one is.
    reading: Option<bevy_tasks::Task<AbyssResult<AnimationFile>>>,
    /// Whether to read it again once the read on its way lands: the model was imported again
    /// meanwhile.
    again: bool,
}

#[derive(Debug)]
struct Landed {
    file: Arc<AnimationFile>,
    skins: Vec<Arc<SkinBinding>>,
}

/// Where a model's skins and clips are read from.
enum Source {
    Imported(PathBuf),
    Packed(String),
}

impl AssetRegistry {
    /// Starts loading the clip `path` names - `models/fox.gltf#Walk` - and gives the id it is known
    /// by; see the module's notes. Asked for again, it is one load more of the same id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no clips to keep it in, and
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root or one naming no clip.
    pub fn load_clip(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_clip_as(world, path, false)
    }

    /// Starts loading the clip `path` names relative to its first frame, as an additive layer lays
    /// it on, and gives the id it is known by: one clip of its own; see the module's notes.
    ///
    /// # Errors
    ///
    /// As [`load_clip`](Self::load_clip).
    pub fn load_relative_clip(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        self.load_clip_as(world, path, true)
    }

    /// The clip `id` names relative to its first frame, which a layer that adds plays in its place
    /// when code plays it there: loaded the first time it is asked for, and let go of with the
    /// clip.
    ///
    /// # Errors
    ///
    /// As [`load_clip`](Self::load_clip), and an id error for an id that names no clip.
    pub fn relative_clip(&mut self, world: &mut World, id: u64) -> AbyssResult<u64> {
        self.clips.handle(id)?;
        if let Some(&relative) = self.relatives.get(&id)
            && self.clips.holds_of(relative) > 0
        {
            return Ok(relative);
        }
        let path = self.asset_path(id)?.to_owned();
        let relative = self.load_relative_clip(world, &path)?;
        if let Some(before) = self.relatives.insert(id, relative) {
            let _ = self.clips.release(before);
        }
        Ok(relative)
    }

    fn load_clip_as(&mut self, world: &mut World, path: &str, relative: bool) -> AbyssResult<u64> {
        validate_path(path)?;
        if self.names_clip_file(path) {
            return self.load_clip_file(world, path, relative);
        }
        let Some((file, name)) = path.split_once('#').filter(|(_, name)| !name.is_empty()) else {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` names no clip: a clip is named after its model's path, `models/fox.gltf#Walk`, or is a clip file, `sprites/coin.anim`"
            )));
        };

        let (path, name) = if relative {
            (format!("{path}{RELATIVE}"), format!("{name}{RELATIVE}"))
        } else {
            (path.to_owned(), name.to_owned())
        };
        let (path, name) = (path.as_str(), name.as_str());
        if let Some(&found) = self.loaded_clips.get(path) {
            self.clips.hold(found);
            return Ok(found);
        }

        let handle = world
            .get_resource::<Assets<AnimationClip>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.clips.insert(handle);
        self.loaded_clips.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());

        let landed = self
            .animations
            .get(file)
            .and_then(|model| model.landed.as_ref())
            .map(|landed| landed.file.clone());
        match landed {
            Some(file) => self.land_clip(world, id, path, name, &file),
            None => {
                self.reading_clips.insert(id);
                self.want_animation(file);
            }
        }
        Ok(id)
    }

    /// Starts loading the clip file at `path`, relative to its first frame where `relative` says,
    /// and gives the id it is known by: read at once, its frames' images asked for; see the
    /// module's notes.
    fn load_clip_file(
        &mut self,
        world: &mut World,
        path: &str,
        relative: bool,
    ) -> AbyssResult<u64> {
        let kept = if relative { format!("{path}{RELATIVE}") } else { path.to_owned() };
        if let Some(&found) = self.loaded_clips.get(&kept) {
            self.clips.hold(found);
            return Ok(found);
        }

        let handle = world
            .get_resource::<Assets<AnimationClip>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.clips.insert(handle);
        self.loaded_clips.insert(kept.clone(), id);
        self.paths.insert(id, kept);
        match self.read_clip_file(path) {
            Ok(file) => self.land_clip_file(world, id, path, &file, relative),
            Err(why) => {
                bevy_log::warn!("{why}");
                self.failed_clips.insert(id);
            }
        }
        Ok(id)
    }

    /// Whether `path` names a clip file's clip rather than a model's: a `.anim`, a clip an importer
    /// made (`hero.ase#Walk`, which is named as a model's clip is), told by the editor or packed as a
    /// clip file under its path.
    fn names_clip_file(&self, path: &str) -> bool {
        clip_file::is_clip_file(path)
            || self.clip_imports.contains_key(path)
            || self
                .packs
                .named(path)
                .is_some_and(|(_, entry)| entry.kind == EntryKind::AnimationClip)
    }

    /// Says the clip an import made, loaded by `path` - `hero.ase#Walk`, or the file's own path for
    /// the first thing its import made - is kept as the clip file `file`: read from it from now on,
    /// and read again where it is loaded. The editor's, as each import lands.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root; what reading the file
    /// says, for a clip loaded already that cannot be read.
    pub fn use_imported_clip(
        &mut self,
        world: &mut World,
        path: &str,
        file: &std::path::Path,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        self.clip_imports.insert(path.to_owned(), file.to_owned());
        self.reload_clip_file(world, path)
    }

    /// What the clip file at `path` says: its pack entry where a pack the game reads has one, else
    /// its file, the one an import made it as in the editor.
    fn read_clip_file(&self, path: &str) -> AbyssResult<ClipFile> {
        if let Some(bytes) = self.packs.read(path, EntryKind::AnimationClip)? {
            return clip_file::read_packed(path, &bytes);
        }
        let file = match self.clip_imports.get(path) {
            Some(kept) => kept.clone(),
            None => self.roots.asset_file(path)?,
        };
        let text = std::fs::read_to_string(&file).map_err(|error| {
            AbyssError::InvalidAnimation(format!(
                "the clip `{path}` cannot be read from {}: {error}",
                file.display()
            ))
        })?;
        ClipFile::parse(path, &text)
    }

    /// Puts what the clip file at `path` says into the clip `id` names: the clip, and its frames,
    /// their images loaded and held in place of the ones it held.
    fn land_clip_file(
        &mut self,
        world: &mut World,
        id: u64,
        path: &str,
        file: &ClipFile,
        relative: bool,
    ) {
        let Ok(handle) = self.clips.handle(id) else {
            return;
        };
        // An imported clip is called by its label, a clip file by its file's name.
        let name = path.rsplit_once('#').map(|(_, label)| label).unwrap_or_else(|| {
            std::path::Path::new(path).file_stem().and_then(std::ffi::OsStr::to_str).unwrap_or(path)
        });
        let (clip, orientations) = file.to_clip(name);
        self.land_parts(world, id, &handle, &clip, None, relative);

        let mut placed = file.clone();
        placed.place_images(&self.index);
        let mut held = Vec::with_capacity(placed.frames.len());
        let mut frames = Vec::with_capacity(placed.frames.len());
        for frame in placed.frames {
            match self.load_image(world, &frame.image).and_then(|image| {
                held.push(image);
                self.image(image)
            }) {
                Ok(image) => frames.push(Frame {
                    time: frame.time,
                    image,
                    path: frame.image,
                    slice: frame.slice,
                }),
                Err(why) => bevy_log::warn!(
                    "`{path}` shows {} at {}s, which cannot be loaded, so it shows the frame before: {why}",
                    frame.image,
                    frame.time
                ),
            }
        }

        // The images it showed before, let go of now that what it shows is held.
        if let Some(before) = self.clip_images.insert(id, held) {
            for image in before {
                let _ = self.images.release(image);
            }
        }
        if let Some(mut shown) = world.get_resource_mut::<ClipFrames>() {
            if frames.is_empty() {
                shown.0.remove(&handle.id());
            } else {
                shown.0.insert(handle.id(), frames.into());
            }
        }
        if let Some(mut turns) =
            world.get_resource_mut::<crate::animation::rotation::ClipOrientations>()
        {
            if orientations.is_empty() {
                turns.0.remove(&handle.id());
            } else {
                turns.0.insert(handle.id(), orientations.into());
            }
        }
        self.frame_clips.insert(id, handle.id());
    }

    /// Reads the clip file at `path` again into the clips loaded of it, as the editor saves it:
    /// what plays it plays it as it is now. One nothing has loaded is left to be read when it is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root or not a clip file's, and
    /// what reading it says; the clip read before is kept.
    pub fn reload_clip_file(&mut self, world: &mut World, path: &str) -> AbyssResult<()> {
        validate_path(path)?;
        if !self.names_clip_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a clip file, `.{}`",
                clip_file::EXTENSION
            )));
        }
        let loaded: Vec<(u64, bool)> =
            [(path.to_owned(), false), (format!("{path}{RELATIVE}"), true)]
                .into_iter()
                .filter_map(|(kept, relative)| {
                    self.loaded_clips.get(&kept).map(|&id| (id, relative))
                })
                .collect();
        if loaded.is_empty() {
            return Ok(());
        }

        let file = self.read_clip_file(path)?;
        for (id, relative) in loaded {
            self.land_clip_file(world, id, path, &file, relative);
        }
        Ok(())
    }

    /// What a built game reads of the clip file at `path`: its pack entry; see
    /// [`clip_file::pack`].
    ///
    /// # Errors
    ///
    /// As [`reload_clip_file`](Self::reload_clip_file), for a path that is not a clip file's or a
    /// file that cannot be read.
    pub fn pack_clip_file(&self, path: &str) -> AbyssResult<Vec<u8>> {
        validate_path(path)?;
        if !self.names_clip_file(path) {
            return Err(AbyssError::InvalidAssetPath(format!(
                "`{path}` is not a clip file, `.{}`",
                clip_file::EXTENSION
            )));
        }
        Ok(clip_file::pack(&self.read_clip_file(path)?, &self.index))
    }

    /// Forgets the frames, orientations and tracks of the clip files let go of since the last tick.
    /// Called at each tick.
    pub(super) fn settle_frames(&mut self, world: &mut World) {
        if self.retired_frames.is_empty() {
            return;
        }
        let retired = std::mem::take(&mut self.retired_frames);
        if let Some(mut turns) =
            world.get_resource_mut::<crate::animation::rotation::ClipOrientations>()
        {
            for clip in &retired {
                turns.0.remove(clip);
            }
        }
        if let Some(mut moves) = world.get_resource_mut::<crate::animation::tracks::ClipMoves>() {
            for clip in &retired {
                moves.0.remove(clip);
            }
        }
        if let Some(mut shown) = world.get_resource_mut::<ClipFrames>() {
            for clip in retired {
                shown.0.remove(&clip);
            }
        }
    }

    /// The handle a clip id names.
    pub fn clip(&self, id: u64) -> AbyssResult<Handle<AnimationClip>> {
        self.clips.handle(id)
    }

    /// Whether a clip loops when nothing says otherwise, as its model's import says; false until it
    /// has landed.
    pub fn clip_loops(&self, id: u64) -> bool {
        self.clip_loops.get(&id).copied().unwrap_or(false)
    }

    /// The events on a clip, in the order of their times; none until it has landed.
    ///
    /// # Errors
    ///
    /// As [`clip`](Self::clip), for an id that names no clip.
    pub fn clip_events(&self, id: u64) -> AbyssResult<&[crate::model::animation::ClipEvent]> {
        self.clips.handle(id)?;
        Ok(self.clip_events.get(&id).map_or(&[], Vec::as_slice))
    }

    /// How far along a clip's load is: on its way until its model's file is read, failed where the
    /// file could not be or has no clip of its name.
    pub(super) fn clip_state(&self, id: u64) -> AbyssResult<AssetState> {
        self.clips.handle(id)?;
        Ok(if self.failed_clips.contains(&id) {
            AssetState::Failed
        } else if self.reading_clips.contains(&id) {
            AssetState::Loading
        } else {
            AssetState::Loaded
        })
    }

    /// Has a model's skins and clips read, unless they are on their way already; read again once
    /// they land, if they are.
    pub(super) fn want_animation(&mut self, file: &str) {
        let model = self.animations.entry(file.to_owned()).or_default();
        if model.reading.is_some() {
            model.again = true;
            return;
        }
        self.read_animation(file);
    }

    /// Sets off a read of a model's skins and clips, where it has any.
    fn read_animation(&mut self, file: &str) {
        let Some(source) = self.animation_source(file) else {
            return;
        };
        let Some(pool) = bevy_tasks::IoTaskPool::try_get() else {
            return;
        };

        let task = match source {
            Source::Imported(path) => pool.spawn(async move {
                let bytes = std::fs::read(&path).map_err(|error| {
                    AbyssError::InvalidAnimation(format!(
                        "`{}` could not be read: {error}",
                        path.display()
                    ))
                })?;
                crate::model::animation::read_bytes(&path.display().to_string(), &bytes)
            }),
            Source::Packed(name) => {
                let found =
                    self.packs.named(&name).map(|(pack, entry)| (pack.clone(), entry.clone()));
                pool.spawn(async move {
                    let (pack, entry) = found.ok_or_else(|| {
                        AbyssError::InvalidAnimation(format!("{name} is in no pack mounted now"))
                    })?;
                    crate::model::animation::read_bytes(&name, &pack.read(&entry)?)
                })
            }
        };

        let model = self.animations.entry(file.to_owned()).or_default();
        model.reading = Some(task);
        model.again = false;
    }

    /// Where a model's skins and clips are: beside its import, or in a pack; none for a model with
    /// neither, or not imported yet.
    fn animation_source(&self, file: &str) -> Option<Source> {
        if let Some(artifact) = self.model_imports.get(file) {
            let beside = crate::model::animation::animation_of(artifact);
            return beside.exists().then_some(Source::Imported(beside));
        }

        let name = format!("{file}{PACKED_LABEL}");
        matches!(self.packs.named(&name), Some((_, entry)) if entry.kind == EntryKind::Animation)
            .then_some(Source::Packed(name))
    }

    /// Lands what has been read of models' skins and clips: each skin made Bevy's, each clip asked
    /// for made Bevy's in the asset its id names, and each mesh of the model drawn with its skin.
    /// Called at each tick.
    pub(super) fn settle_animations(&mut self, world: &mut World) {
        let mut read: Vec<(String, AbyssResult<AnimationFile>)> = Vec::new();
        for (file, model) in &mut self.animations {
            if let Some(done) = model.reading.as_mut().and_then(bevy_tasks::futures::check_ready) {
                model.reading = None;
                read.push((file.clone(), done));
            }
        }

        for (file, result) in read {
            let clips: Vec<(u64, String)> = self
                .loaded_clips
                .iter()
                .filter_map(|(path, &id)| {
                    let name = path.strip_prefix(&file)?.strip_prefix('#')?;
                    Some((id, name.to_owned()))
                })
                .collect();

            match result {
                Ok(read) => {
                    let read = Arc::new(read);
                    let skins: Vec<Arc<SkinBinding>> = match world
                        .get_resource_mut::<Assets<SkinnedMeshInverseBindposes>>()
                    {
                        Some(mut bindposes) => read
                            .skins
                            .iter()
                            .map(|skin| {
                                let unmoved = vec![bevy_math::Mat4::IDENTITY; skin.joints.len()];
                                Arc::new(SkinBinding {
                                    joints: skin.joints.clone(),
                                    bindposes: bindposes.add(skin.inverse_bindposes()),
                                    unmoved: bindposes
                                        .add(SkinnedMeshInverseBindposes::from(unmoved)),
                                })
                            })
                            .collect(),
                        None => Vec::new(),
                    };

                    for (id, name) in clips {
                        let path = format!("{file}#{name}");
                        self.land_clip(world, id, &path, &name, &read);
                    }
                    self.animations.entry(file.clone()).or_default().landed =
                        Some(Landed { file: read, skins });
                    self.skin_meshes(world, &file);
                }
                Err(why) => {
                    bevy_log::warn!("{why}");
                    for (id, _) in clips {
                        self.reading_clips.remove(&id);
                        self.failed_clips.insert(id);
                    }
                }
            }

            if self.animations.get(&file).is_some_and(|model| model.again) {
                self.read_animation(&file);
            }
        }
    }

    /// Puts clip `name` of a model's file into the asset clip `id` names, or says it has none.
    fn land_clip(
        &mut self,
        world: &mut World,
        id: u64,
        path: &str,
        name: &str,
        file: &AnimationFile,
    ) {
        self.reading_clips.remove(&id);
        let Ok(handle) = self.clips.handle(id) else {
            return;
        };
        let (name, relative) = match name.strip_suffix(RELATIVE) {
            Some(name) => (name, true),
            None => (name, false),
        };
        let path = path.strip_suffix(RELATIVE).unwrap_or(path);

        match file.clips.iter().find(|clip| clip.name == name) {
            Some(clip) => self.land_parts(world, id, &handle, clip, file.top.as_deref(), relative),
            None => {
                let names: Vec<&str> = file.clips.iter().map(|clip| clip.name.as_str()).collect();
                bevy_log::warn!(
                    "`{path}` names a clip its model does not have; it has {}",
                    if names.is_empty() { "none".to_owned() } else { names.join(", ") }
                );
                self.failed_clips.insert(id);
            }
        }
    }

    /// Puts `clip` into the asset `handle` is, which the clip id `id` names - relative to its first
    /// frame where `relative` says - with its events, loop, sync markers, curves and tracks, and the
    /// paths it moves with `top`, the node its file folded into its root.
    fn land_parts(
        &mut self,
        world: &mut World,
        id: u64,
        handle: &Handle<AnimationClip>,
        clip: &crate::model::animation::Clip,
        top: Option<&str>,
        relative: bool,
    ) {
        self.reading_clips.remove(&id);
        if let Some(mut clips) = world.get_resource_mut::<Assets<AnimationClip>>() {
            // An id reserved by `reserve_handle` takes its asset the first time, and an asset
            // already there is replaced.
            let mut played = if relative { clip.relative().to_bevy() } else { clip.to_bevy() };
            crate::animation::add_events(&mut played, id, &clip.events);
            let _ = clips.insert(handle.id(), played);
        }
        // As its file keys them on any layer, as its curves are kept.
        if let Some(mut moves) = world.get_resource_mut::<crate::animation::tracks::ClipMoves>() {
            match crate::animation::tracks::Moves::of(clip) {
                Some(moved) => {
                    moves.0.insert(handle.id(), Arc::new(moved));
                }
                None => {
                    moves.0.remove(&handle.id());
                }
            }
        }
        self.clip_events.insert(id, clip.events.clone());
        if let Some(mut loops) = world.get_resource_mut::<crate::animation::ClipLoops>() {
            loops.0.insert(handle.id(), clip.looped);
        }
        if let Some(mut markers) = world.get_resource_mut::<crate::animation::ClipMarkers>() {
            if clip.markers.is_empty() {
                markers.0.remove(&handle.id());
            } else {
                markers.0.insert(handle.id(), clip.markers.clone().into());
            }
        }
        // Its root motion, for the base layer it plays on; a copy relative to its first frame, for
        // a layer that adds, moves nothing.
        if let Some(mut roots) = world.get_resource_mut::<crate::animation::root::ClipRoots>() {
            match &clip.root {
                Some(root) if !relative => {
                    roots.0.insert(handle.id(), std::sync::Arc::new(root.clone()));
                }
                _ => {
                    roots.0.remove(&handle.id());
                }
            }
        }
        if let Some(mut curves) = world.get_resource_mut::<crate::animation::ClipCurves>() {
            if clip.curves.is_empty() {
                curves.0.remove(&handle.id());
            } else {
                curves.0.insert(handle.id(), clip.curves.clone().into());
            }
        }
        // Its paths, to fit it to a skeleton named otherwise, fitted again as its curves are made
        // again.
        if let Some(mut paths) = world.get_resource_mut::<crate::animation::ClipPaths>() {
            let mut channels: Vec<Vec<String>> = Vec::new();
            let moved = clip.channels.iter().map(|channel| &channel.target);
            for path in moved.chain(clip.tracks.iter().map(|track| &track.path)) {
                if !channels.contains(path) {
                    channels.push(path.clone());
                }
            }
            paths.0.insert(
                handle.id(),
                std::sync::Arc::new(crate::animation::ClipChannels {
                    name: clip.name.clone(),
                    paths: channels,
                    top: top.map(ToOwned::to_owned),
                }),
            );
        }
        if let Some(mut fits) = world.get_resource_mut::<crate::animation::ClipFits>() {
            fits.0.remove(&handle.id());
        }
        self.clip_loops.insert(id, clip.looped);
        self.failed_clips.remove(&id);
    }

    /// The skin each mesh of `file` already loaded is drawn with, and every entity drawn with one
    /// marked for its animator to bind.
    fn skin_meshes(&mut self, world: &mut World, file: &str) {
        let Some(landed) = self.animations.get(file).and_then(|model| model.landed.as_ref()) else {
            return;
        };

        let prefix = format!("{file}#");
        let mut skinned: HashMap<u64, Arc<SkinBinding>> = HashMap::default();
        for (path, &id) in &self.loaded_meshes {
            let Some(label) = path.strip_prefix(&prefix) else {
                continue;
            };
            if let Some(at) = landed
                .file
                .skins
                .iter()
                .position(|skin| skin.meshes.iter().any(|mesh| mesh == label))
                && let Some(skin) = landed.skins.get(at)
            {
                skinned.insert(id, skin.clone());
            }
        }

        if skinned.is_empty() {
            return;
        }

        let handles: HashMap<bevy_asset::AssetId<bevy_mesh::Mesh>, Arc<SkinBinding>> = skinned
            .iter()
            .filter_map(|(&id, skin)| {
                self.meshes.handle(id).ok().map(|handle| (handle.id(), skin.clone()))
            })
            .collect();
        let drawn: Vec<(Entity, Arc<SkinBinding>)> = world
            .query::<(Entity, &Mesh3d)>()
            .iter(world)
            .filter_map(|(entity, mesh)| {
                handles.get(&mesh.0.id()).map(|skin| (entity, skin.clone()))
            })
            .collect();
        for (entity, skin) in drawn {
            wait_for_joints(&mut world.entity_mut(entity), skin);
        }

        self.mesh_skins.extend(skinned);
    }

    /// Has a model's skins read as one of its meshes is loaded, unless they were asked for already:
    /// what its meshes are drawn with.
    pub(super) fn want_skins(&mut self, file: &str) {
        if !self.animations.contains_key(file) {
            self.want_animation(file);
        }
    }

    /// The skin a mesh is drawn with, if its model's file has been read and says one.
    fn skin_of(&self, mesh: u64) -> Option<Arc<SkinBinding>> {
        if let Some(skin) = self.mesh_skins.get(&mesh) {
            return Some(skin.clone());
        }

        let (file, label) = self.paths.get(&mesh)?.split_once('#')?;
        let landed = self.animations.get(file)?.landed.as_ref()?;
        let at = landed
            .file
            .skins
            .iter()
            .position(|skin| skin.meshes.iter().any(|mesh| mesh == label))?;
        landed.skins.get(at).cloned()
    }

    /// The skin each entity given a mesh is drawn with, or none: an entity given a mesh with a skin
    /// is marked for its animator to bind it, and one given a mesh with none loses a skin it had.
    pub(super) fn skin_entities(&self, world: &mut World, given: &[(Entity, u64)]) {
        for &(entity, mesh) in given {
            let skin = self.skin_of(mesh);
            let Ok(mut held) = world.get_entity_mut(entity) else {
                continue;
            };
            match skin {
                Some(skin) => wait_for_joints(&mut held, skin),
                None if held.contains::<SkinnedMesh>() || held.contains::<SkinPending>() => {
                    held.remove::<(
                        SkinnedMesh,
                        SkinPending,
                        bevy_camera::visibility::DynamicSkinnedMeshBounds,
                    )>();
                }
                None => {}
            }
        }
    }
}

/// Marks an entity drawn with a skinned mesh for its animator to bind, drawn still meanwhile; see
/// [`crate::animation`].
fn wait_for_joints(held: &mut bevy_ecs::world::EntityWorldMut, skin: Arc<SkinBinding>) {
    let entity = held.id();
    held.remove::<bevy_camera::visibility::DynamicSkinnedMeshBounds>()
        .insert((still(entity, &skin), SkinPending { skin, said: false }));
}
