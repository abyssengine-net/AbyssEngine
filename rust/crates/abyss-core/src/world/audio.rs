//! Sound: clips, playing sounds, audio sources and the mix.

use super::*;

impl AbyssWorld {
    /// Starts loading the sound clip at `path` and gives the id it is known by. See
    /// [`crate::asset::AssetRegistry::load_audio`].
    pub fn load_audio(&mut self, path: &str) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_audio(world, path))
    }

    /// Starts loading the sound in `file`, a whole path anywhere, and gives a new id for it. See
    /// [`crate::asset::AssetRegistry::load_audio_file`].
    #[cfg(feature = "editor")]
    pub fn load_audio_file(&mut self, file: &std::path::Path) -> AbyssResult<u64> {
        self.with_registry(|world, registry| registry.load_audio_file(world, file))
    }

    /// Says what the project's clip at `path` is played with; see
    /// [`crate::asset::AssetRegistry::use_audio_settings`].
    pub fn use_audio_settings(
        &mut self,
        path: &str,
        settings: crate::audio::AudioSettings,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_audio_settings(world, path, settings))
    }

    /// Asks for the clip `clip` names to be played from `place`, and says the sound it will be; see
    /// [`crate::audio`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] for an id that names no clip, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn play_audio(
        &mut self,
        clip: u64,
        place: crate::audio::Place,
        options: crate::audio::PlayOptions,
    ) -> AbyssResult<crate::audio::Sound> {
        let handle = self.asset_registry.audio(clip)?;
        let world = self.try_bevy_world_mut()?;
        if let crate::audio::Place::On(entity) = place
            && world.get_entity(entity).is_err()
        {
            return Err(AbyssError::EntityNotFound(entity.to_bits()));
        }
        let requests = world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(requests.play(crate::audio::ClipRef::Handle(handle), place, options))
    }

    /// Asks a sound to stop, pause, resume or change; one that is over is asked nothing.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn control_audio(
        &mut self,
        sound: crate::audio::Sound,
        control: crate::audio::Control,
    ) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .control(sound, control);
        Ok(())
    }

    /// How long a clip plays and how it is kept, once it has landed: `None` while it is on its way,
    /// and a kept load type of `None` for one that could not be read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] for an id that names no clip.
    pub fn audio_info(
        &mut self,
        clip: u64,
    ) -> AbyssResult<Option<(f64, Option<crate::audio::AudioLoadType>)>> {
        let handle = self.asset_registry.audio(clip)?;
        let world = self.try_bevy_world_mut()?;
        Ok(world
            .get_resource::<bevy_asset::Assets<crate::audio::AudioClip>>()
            .and_then(|clips| clips.get(&handle))
            .map(|landed| (landed.duration(), landed.kept())))
    }

    /// Says the project's clip at `path` is read from its import at `artifact`, in place of its
    /// file, or from its file again for none; see
    /// [`crate::asset::AssetRegistry::use_imported_audio`].
    ///
    pub fn use_imported_audio(
        &mut self,
        path: &str,
        artifact: Option<&std::path::Path>,
    ) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_imported_audio(world, path, artifact))
    }

    /// Says the localized asset at `path` shows `file` from now on, or its default for `None`,
    /// and has what is loaded of it show it, in place; see
    /// [`crate::asset::AssetRegistry::use_localized`].
    pub fn use_localized(&mut self, path: &str, file: Option<&str>) -> AbyssResult<()> {
        self.with_registry(|world, registry| registry.use_localized(world, path, file))
    }

    /// Asks the source on `entity` to play, what it was playing stopped, and says the sound it will
    /// be; see [`crate::audio::AudioSource`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn play_source(&mut self, entity: u64) -> AbyssResult<crate::audio::Sound> {
        let target = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let requests = world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(requests.play_source(target))
    }

    /// The sound the source on `entity` plays, or played last; none for one that has played none,
    /// and in a world with no sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn sound_of(&mut self, entity: u64) -> AbyssResult<crate::audio::Sound> {
        let target = entity_of(entity)?;
        Ok(self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .map_or_else(Default::default, |requests| requests.sound_of(target)))
    }

    /// Mutes every sound a game plays, or lifts the mute: the editor's Mute Audio. Nothing in a
    /// world with no sound.
    pub fn mute_audio(&mut self, muted: bool) {
        if let Some(requests) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
        {
            requests.set_muted(muted);
        }
    }

    /// Whether every sound a game plays is muted; see [`mute_audio`](Self::mute_audio). Not in a
    /// world with no sound.
    pub fn audio_muted(&mut self) -> bool {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .is_some_and(crate::audio::AudioRequests::muted)
    }

    /// Plays the project's mix `json` says - `settings/audio.json` - from the next frame, what a
    /// game's code changed in it forgotten; see [`crate::audio::bus`]. Nothing in a world with no
    /// sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for a mix that cannot be read or used, saying why.
    pub fn use_audio_mix(&mut self, json: &str) -> AbyssResult<()> {
        let layout = crate::audio::bus::BusLayout::parse(json)?;
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(requests) = world.get_resource::<crate::audio::AudioRequests>()
        {
            requests.use_mix(layout);
        }
        Ok(())
    }

    /// The bus called `name` in the project's mix, if there is one; none in a world with no sound.
    pub fn audio_bus_named(&mut self, name: &str) -> Option<u64> {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .and_then(|requests| requests.bus_named(name))
    }

    /// Asks a bus of the mix to change until play ends: a game's code's volume or mute. Nothing in
    /// a world with no sound.
    pub fn change_audio_bus(&mut self, bus: u64, change: crate::audio::bus::BusChange) {
        if let Some(requests) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
        {
            requests.change_bus(bus, change);
        }
    }

    /// Each bus's loudest sample of each channel since this was last asked, as it leaves its fader:
    /// what the editor's meters show. None in a world with no sound.
    pub fn audio_bus_levels(&mut self) -> Vec<(u64, [f32; 2])> {
        #[cfg(not(feature = "audio"))]
        return Vec::new();
        #[cfg(feature = "audio")]
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_non_send::<crate::audio::AudioOutput>())
            .map(crate::audio::AudioOutput::levels)
            .unwrap_or_default()
    }

    /// How many seconds into its clip a sound is, playing or paused; zero for one that has not
    /// started or is over, and in a world with no sound.
    pub fn sound_position(&mut self, sound: crate::audio::Sound) -> f64 {
        // A sound stopped is kept a frame longer, where it was.
        if !matches!(
            self.sound_state(sound),
            crate::audio::SoundState::Playing | crate::audio::SoundState::Paused
        ) {
            return 0.0;
        }
        #[cfg(not(feature = "audio"))]
        return 0.0;
        #[cfg(feature = "audio")]
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_non_send::<crate::audio::AudioOutput>())
            .and_then(|output| output.position(sound))
            .unwrap_or(0.0)
    }

    /// How far along a sound is; stopped in a world with no sound.
    pub fn sound_state(&mut self, sound: crate::audio::Sound) -> crate::audio::SoundState {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .map_or_else(Default::default, |requests| requests.state(sound))
    }
}
