//! Sound clips: a project file, or its pack entry, read on Bevy's IO threads into the clip its id
//! names, kept as its Load Type says; see [`crate::audio`].
//!
//! # Where a clip is read from
//!
//! A mounted pack that has the path is read first, as for every asset, with the settings the clip
//! was packed with at its head; a clip packed for streaming is read in place in the pack while it
//! plays. Otherwise the project's file is read, with the settings the editor gave for it
//! ([`AssetRegistry::use_audio_settings`]) from its import settings, or none.
//!
//! # Its import in its place
//!
//! A clip the editor imported (compressed as Vorbis, ADPCM or PCM, its sample rate lowered, mixed
//! to mono; see [`crate::audio::import`]) is read from its import in the project's cache instead
//! of its file, as the editor says ([`AssetRegistry::use_imported_audio`]), and as a game played
//! from its folders says too. A clip already loaded is reread from it into the same id.
//!
//! # Found by id
//!
//! A source names its clip by its file's id ([`crate::audio::AudioSource`]), whose path the
//! engine's index of the project's or a pack's files gives; it is then loaded like one requested
//! by path. An id no file has is logged, and the sound is dropped.
//!
//! # Reread when its settings change
//!
//! A clip whose settings change while loaded is reread into the same id, so a sound played from it
//! afterwards plays it as it now is; a sound already playing continues as it began.

use std::path::PathBuf;
use std::sync::Arc;

use bevy_asset::{Assets, Handle};
use bevy_ecs::world::World;

use super::index::FileId;
use super::{AssetRegistry, AssetState, validate_path};
#[cfg(not(target_arch = "wasm32"))]
use crate::audio::AudioLoadType;
use crate::audio::{AudioClip, AudioRequests, AudioSettings};
use crate::error::{AbyssError, AbyssResult};
use crate::pack::{EntryKind, Pack, audio_of};

impl AssetRegistry {
    /// Starts loading the clip at `path` and gives the id it is known by; see the module's notes.
    /// Asked for again, it is one load more of the same id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no sound to keep it in, and
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root.
    pub fn load_audio(&mut self, world: &mut World, path: &str) -> AbyssResult<u64> {
        validate_path(path)?;

        if let Some(&found) = self.loaded_audio.get(path) {
            self.audio.hold(found);
            // Said again, as the game's stop forgets which clip each path loaded though the clip is
            // held still (`AudioRequests::forget`): a sound asked for by its path in the next play
            // would otherwise wait for a load that never comes.
            if let (Ok(handle), Some(requests)) =
                (self.audio.handle(found), world.get_resource::<AudioRequests>())
            {
                requests.loaded(path, handle.id());
            }
            return Ok(found);
        }

        let handle = world
            .get_resource::<Assets<AudioClip>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.audio.insert(handle.clone());
        self.loaded_audio.insert(path.to_owned(), id);
        self.paths.insert(id, path.to_owned());
        if let Some(requests) = world.get_resource::<AudioRequests>() {
            requests.loaded(path, handle.id());
        }

        // A localized clip is the file it is heard in now; see [`super::localized`].
        match self.localized_file(world, path)? {
            Some(file) => {
                self.localized.insert(id, file.clone());
                self.read_audio(world, id, &file);
            }
            None => self.read_audio(world, id, path),
        }
        Ok(id)
    }

    /// Starts loading the sound in `file`, a whole path anywhere, and gives a new id for it: a
    /// sound the editor plays that is no file of the project's, as one of a store's it fetched.
    /// Streamed from its file as it plays, as a long one may be; each call is a load of its own,
    /// let go of as any clip is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] with no sound to keep it in.
    #[cfg(feature = "editor")]
    pub fn load_audio_file(
        &mut self,
        world: &mut World,
        file: &std::path::Path,
    ) -> AbyssResult<u64> {
        let handle = world
            .get_resource::<Assets<AudioClip>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .reserve_handle();
        let id = self.audio.insert(handle);
        let name = file
            .file_name()
            .map_or_else(|| file.display().to_string(), |name| name.to_string_lossy().into_owned());
        let file = file.to_owned();
        let settings = AudioSettings::with_load_type(crate::audio::AudioLoadType::Streaming);
        self.start_reading_audio(world, id, move || read_file(&name, file, settings));
        Ok(id)
    }

    /// The handle a clip id names.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] for an id that names no clip.
    pub fn audio(&self, id: u64) -> AbyssResult<Handle<AudioClip>> {
        self.audio.handle(id)
    }

    /// Says what the clip at `path` is played with, as its import settings say, for a load of it
    /// from the project's folder; a clip loaded already is read again with them. The settings of a
    /// clip in a pack are the ones it was packed with.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, and
    /// [`AbyssError::InvalidAudio`] for settings the engine does not have.
    pub fn use_audio_settings(
        &mut self,
        world: &mut World,
        path: &str,
        settings: AudioSettings,
    ) -> AbyssResult<()> {
        validate_path(path)?;
        settings.load_type()?;

        let was = self.audio_settings.get(path).copied().unwrap_or_default();
        if settings == AudioSettings::DEFAULT {
            self.audio_settings.remove(path);
        } else {
            self.audio_settings.insert(path.to_owned(), settings);
        }

        if was != settings {
            self.read_audio_again(world, path);
        }
        Ok(())
    }

    /// Says the clip at `path` is read from its import at `artifact`, in place of its file, or,
    /// for none, from its file again; a clip loaded already is read again. See the module's notes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root.
    pub fn use_imported_audio(
        &mut self,
        world: &mut World,
        path: &str,
        artifact: Option<&std::path::Path>,
    ) -> AbyssResult<()> {
        validate_path(path)?;

        let was = match artifact {
            Some(artifact) => self.audio_imports.insert(path.to_owned(), artifact.to_owned()),
            None => self.audio_imports.remove(path),
        };

        if was.as_deref() != artifact {
            self.read_audio_again(world, path);
        }
        Ok(())
    }

    /// Reads the clip at `path` again, where it is loaded, and each localized clip heard in it.
    fn read_audio_again(&mut self, world: &mut World, path: &str) {
        let mut again: Vec<u64> = self
            .localized
            .iter()
            .filter(|(id, file)| {
                file.as_str() == path && super::AssetKind::of(**id) == Some(super::AssetKind::Audio)
            })
            .map(|(&id, _)| id)
            .collect();
        again.extend(self.loaded_audio.get(path).copied());
        for id in again {
            self.read_audio(world, id, path);
        }
    }

    /// Sets off a read of the clip `id` names from `path`: on Bevy's IO threads where there are
    /// some, and at once where there are none.
    pub(super) fn read_audio(&mut self, world: &mut World, id: u64, path: &str) {
        let packed = self
            .packs
            .named(path)
            .filter(|(_, entry)| entry.kind == EntryKind::Audio)
            .map(|(pack, entry)| (pack.clone(), entry.clone()));
        // A path naming a package the project does not have is read as it is, and fails as a
        // file that is not there.
        let file = self.audio_imports.get(path).cloned().unwrap_or_else(|| {
            self.roots.asset_file(path).unwrap_or_else(|_| std::path::PathBuf::from(path))
        });
        let settings = self.audio_settings.get(path).copied().unwrap_or_default();
        let name = path.to_owned();

        self.start_reading_audio(world, id, move || match packed {
            Some((pack, entry)) => read_packed(&name, &pack, &entry),
            None => read_file(&name, file, settings),
        });
    }

    /// Sets off `read` of the clip `id` names: on Bevy's IO threads where there are some, and at
    /// once where there are none.
    fn start_reading_audio(
        &mut self,
        world: &mut World,
        id: u64,
        read: impl FnOnce() -> AbyssResult<AudioClip> + Send + 'static,
    ) {
        self.failed_audio.remove(&id);
        match bevy_tasks::IoTaskPool::try_get() {
            Some(pool) => {
                self.reading_audio.insert(id, pool.spawn(async move { read() }));
            }
            None => {
                self.reading_audio.remove(&id);
                self.land_audio(world, id, read());
            }
        }
    }

    /// Lands each clip read: its asset filled in, or, for one that could not be, said in the log
    /// and made a clip of nothing, so the sounds waiting for it give up. Then loads each clip a
    /// sound was asked for by its path or its file's identity, and forgets the path of each let go
    /// of. Called at each tick.
    pub(super) fn settle_audio(&mut self, world: &mut World) {
        let mut read = Vec::new();
        for (&id, task) in &mut self.reading_audio {
            if let Some(done) = bevy_tasks::futures::check_ready(task) {
                read.push((id, done));
            }
        }
        for (id, done) in read {
            self.reading_audio.remove(&id);
            self.land_audio(world, id, done);
        }

        let Some(requests) = world.get_resource::<AudioRequests>() else {
            return;
        };
        for path in std::mem::take(&mut self.retired_audio) {
            requests.unload(&path);
        }
        for path in requests.take_unloaded() {
            if let Err(why) = self.load_audio(world, &path) {
                bevy_log::warn!("A sound was asked for that cannot be played: {why}");
            }
        }

        let wanted = world.get_resource::<AudioRequests>().map(AudioRequests::take_wanted);
        for file in wanted.unwrap_or_default() {
            let path = self.index.path_of(FileId(file)).map(str::to_owned);
            let found = path
                .as_deref()
                .map(|path| self.load_audio(world, path).and_then(|id| self.audio.handle(id)));
            let Some(requests) = world.get_resource::<AudioRequests>() else {
                return;
            };
            match found {
                Some(Ok(handle)) => requests.loaded_file(file, handle.id()),
                Some(Err(why)) => {
                    bevy_log::warn!("A source names a sound clip that cannot be played: {why}");
                    requests.unknown_file(file);
                }
                None => {
                    bevy_log::warn!(
                        "A source names a sound clip no file is, {}, so it plays nothing",
                        FileId(file).text()
                    );
                    requests.unknown_file(file);
                }
            }
        }
    }

    fn land_audio(&mut self, world: &mut World, id: u64, read: AbyssResult<AudioClip>) {
        let Ok(handle) = self.audio.handle(id) else {
            return;
        };
        let clip = match read {
            Ok(clip) => clip,
            Err(why) => {
                bevy_log::warn!("{why}");
                self.failed_audio.insert(id);
                AudioClip::missing()
            }
        };
        if let Some(mut clips) = world.get_resource_mut::<Assets<AudioClip>>() {
            // An id reserved by `reserve_handle` takes its asset the first time, and an asset
            // already there is replaced.
            let _ = clips.insert(handle.id(), clip);
        }
    }

    /// How far along a clip's load is: on its way until it is read, failed where it could not be.
    pub(super) fn audio_state(&self, id: u64) -> AbyssResult<AssetState> {
        self.audio.handle(id)?;
        Ok(if self.failed_audio.contains(&id) {
            AssetState::Failed
        } else if self.reading_audio.contains_key(&id) {
            AssetState::Loading
        } else {
            AssetState::Loaded
        })
    }
}

/// A clip from the project's folder, or its import in the cache, kept as `settings` say.
fn read_file(name: &str, file: PathBuf, settings: AudioSettings) -> AbyssResult<AudioClip> {
    let load_type = settings.load_type()?;
    if !file.is_file() {
        return Err(AbyssError::InvalidAudio(format!("{name} is not there: {}", file.display())));
    }
    #[cfg(not(target_arch = "wasm32"))]
    if load_type == AudioLoadType::Streaming {
        return AudioClip::streamed(file);
    }
    let bytes = std::fs::read(&file)
        .map_err(|error| AbyssError::InvalidAudio(format!("{name} could not be read: {error}")))?;
    AudioClip::from_bytes(name, bytes, load_type)
}

/// A clip from its entry in a pack, kept as the settings at its head say: one to be streamed read
/// from where it is, the others read whole. In a browser every one is read whole; see
/// [`crate::audio`].
fn read_packed(name: &str, pack: &Arc<Pack>, entry: &crate::pack::Entry) -> AbyssResult<AudioClip> {
    #[cfg(not(target_arch = "wasm32"))]
    if let Some((offset, stored)) = pack.audio_window(entry) {
        let mut head = [0; crate::pack::AUDIO_SETTINGS];
        pack.read_stored(entry.offset, &mut head).map_err(|error| {
            AbyssError::InvalidPack(format!("the clip {name} in a pack could not be read: {error}"))
        })?;
        let (settings, _) = audio_of(name, &head)?;
        if settings.load_type()? == AudioLoadType::Streaming {
            return AudioClip::packed(name, pack.clone(), offset, stored);
        }
    }

    let bytes = pack.read(entry)?;
    let (settings, sound) = audio_of(name, &bytes)?;
    AudioClip::from_bytes(name, sound.to_vec(), settings.load_type()?)
}
