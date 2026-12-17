//! Videos: Video Players played, held, sought and stopped by a game's code, their sound tracks
//! set, and sounds played along with them; see [`crate::video`].

use bevy_ecs::world::Mut;

use super::*;
use crate::video::{VideoFiles, VideoPlayer, VideoState, Videos};

/// Where a player's video is, as a game's code asks.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct VideoStatus {
    /// 0 stopped, 1 waiting for its video, 2 playing, 3 held, 4 at its end.
    pub state: u32,
    /// How far into it it is, in seconds.
    pub time: f64,
    /// How long it is, in seconds; 0 until its video is found.
    pub length: f64,
    /// Its picture's width, in pixels; 0 until its video is found.
    pub width: u32,
    /// Its picture's height, in pixels; 0 until its video is found.
    pub height: u32,
    /// How many sound tracks its video has; 0 until it is found.
    pub tracks: u32,
}

/// One of a player's video's sound tracks, as a game's code asks.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct VideoTrackStatus {
    /// Its name, as the file has it; empty where it has none.
    pub name: String,
    /// Its language, as the file has it: `und` where it says none.
    pub language: String,
    /// How many channels it has.
    pub channels: u16,
    /// Frames a second.
    pub rate: u32,
    /// Whether the file plays it by default.
    pub by_default: bool,
    /// How loud it is, from 0, as the game's code set it: 1 unless it did.
    pub volume: f32,
    /// Whether it is muted, as the game's code set it, or not playing by default where it did not.
    pub muted: bool,
}

impl AbyssWorld {
    /// The Video Player on `entity`.
    fn video_player(&mut self, entity: u64) -> AbyssResult<(Entity, VideoPlayer)> {
        let player = entity_of(entity)?;
        let world = self.try_bevy_world_mut()?;
        let settings = world
            .get_entity(player)
            .map_err(|_| AbyssError::EntityNotFound(entity))?
            .get::<VideoPlayer>()
            .copied()
            .ok_or_else(|| AbyssError::Video(format!("entity {entity} has no Video Player")))?;
        Ok((player, settings))
    }

    /// Does `change` to the world's videos, given the engine's audio where it has one.
    fn with_videos<T>(
        &mut self,
        change: impl FnOnce(&mut Videos, Option<&crate::audio::AudioRequests>) -> T,
    ) -> AbyssResult<T> {
        let world = self.try_bevy_world_mut()?;
        world.resource_scope(|world, mut videos: Mut<Videos>| {
            let requests = world.get_resource::<crate::audio::AudioRequests>();
            Ok(change(&mut videos, requests))
        })
    }

    /// Plays the video of the Video Player on `entity` from its start, as soon as it is found, what
    /// it played before stopped.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] for an entity with no Video Player.
    pub fn video_play(&mut self, entity: u64) -> AbyssResult<()> {
        let (player, _) = self.video_player(entity)?;
        self.with_videos(|videos, requests| videos.ask(player, requests))
    }

    /// Plays the video `file`, by its identity as a field holds it, on the Video Player on `entity`
    /// from its start, as soon as it is found: the player names it from now on, what it played
    /// before stopped. Its sound tracks as code set them for another video are forgotten.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play); and [`AbyssError::Video`] for no file.
    pub fn video_play_file(&mut self, entity: u64, file: [u64; 2]) -> AbyssResult<()> {
        if file == [0, 0] {
            return Err(AbyssError::Video("a video to play is no file".into()));
        }
        let (player, settings) = self.video_player(entity)?;
        if settings.video != file {
            let world = self.try_bevy_world_mut()?;
            if let Some(mut named) = world.get_mut::<VideoPlayer>(player) {
                named.video = file;
            }
            self.with_videos(|videos, _| videos.forget_tracks(player))?;
        }
        self.with_videos(|videos, requests| videos.ask(player, requests))
    }

    /// Refuses a track of the video `of`, where one is given, on a player that names another.
    fn video_of(settings: &VideoPlayer, of: Option<[u64; 2]>) -> AbyssResult<()> {
        match of {
            Some(video) if video != settings.video => {
                Err(AbyssError::Video("the track is one of another video than the player's".into()))
            }
            _ => Ok(()),
        }
    }

    /// Holds the video of the Video Player on `entity` where it is; nothing where it is not playing.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play).
    pub fn video_pause(&mut self, entity: u64) -> AbyssResult<()> {
        let (player, _) = self.video_player(entity)?;
        self.with_videos(|videos, requests| {
            if let Some(playback) = videos.playback_mut(player) {
                playback.pause(requests);
            }
        })
    }

    /// Plays on the video of the Video Player on `entity` from where it is held, one at its end
    /// from its start, and one that plays nothing from its start once its video is found.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play).
    pub fn video_resume(&mut self, entity: u64) -> AbyssResult<()> {
        let (player, _) = self.video_player(entity)?;
        self.with_videos(|videos, requests| match videos.playback_mut(player) {
            Some(playback) => playback.resume(requests),
            None => videos.ask(player, requests),
        })
    }

    /// Stops the video of the Video Player on `entity`; its picture stays where it was drawn.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play).
    pub fn video_stop(&mut self, entity: u64) -> AbyssResult<()> {
        let (player, _) = self.video_player(entity)?;
        self.with_videos(|videos, requests| videos.stop(player, requests))
    }

    /// Moves the video of the Video Player on `entity` to `seconds` from its start, playing or held
    /// as it was; one at its end is held there.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play).
    pub fn video_seek(&mut self, entity: u64, seconds: f64) -> AbyssResult<()> {
        let (player, _) = self.video_player(entity)?;
        self.with_videos(|videos, _| {
            if let Some(playback) = videos.playback_mut(player) {
                playback.seek(seconds);
            }
        })
    }

    /// Where the video of the Video Player on `entity` is; what its video holds, once it is found.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play).
    pub fn video_status(&mut self, entity: u64) -> AbyssResult<VideoStatus> {
        let (player, settings) = self.video_player(entity)?;
        let found = self.video_file(&settings)?;
        self.with_videos(|videos, _| {
            let mut status = VideoStatus::default();
            if let Some(found) = &found {
                status.length = found.info.duration;
                let (width, height) = found
                    .info
                    .tracks
                    .iter()
                    .find(|track| track.kind == crate::video::mp4::TrackKind::Video)
                    .map_or((0, 0), |track| track.size);
                status.width = width;
                status.height = height;
                status.tracks = found
                    .info
                    .tracks
                    .iter()
                    .filter(|track| track.kind == crate::video::mp4::TrackKind::Audio)
                    .count() as u32;
            }
            match videos.playback(player) {
                Some(playback) => {
                    status.time = playback.time;
                    status.state = match playback.state {
                        VideoState::Playing if !playback.clock().started => 1,
                        VideoState::Playing => 2,
                        VideoState::Paused => 3,
                        VideoState::Ended => 4,
                    };
                }
                None if videos.is_asked(player) => status.state = 1,
                None => {}
            }
            status
        })
    }

    /// Plays the video in `file`, a whole path anywhere, in paint texture `id` from its start, in
    /// place of what played there: one of the editor's own videos, shown wherever the texture is
    /// painted. Says what the file holds. See [`crate::video::VideoPreviews`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] for a file that cannot be read or holds no picture, and as
    /// [`crate::paint::show_image`] for the texture.
    #[cfg(feature = "editor")]
    pub fn video_preview_open(
        &mut self,
        id: u32,
        file: &std::path::Path,
    ) -> AbyssResult<crate::video::PreviewOpened> {
        let (picture, opened) =
            crate::video::VideoPreviews::open(self.try_bevy_world_mut()?, id, file)?;
        let shown =
            self.with_paint(|world, paint| crate::paint::show_image(world, paint, id, picture));
        self.invalidate();
        shown.map(|()| opened)
    }

    /// Asks the editor's video in paint texture `id` to play, be held or go elsewhere.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] where none plays there.
    #[cfg(feature = "editor")]
    pub fn video_preview_control(
        &mut self,
        id: u32,
        control: crate::video::PreviewControl,
    ) -> AbyssResult<()> {
        crate::video::VideoPreviews::control(self.try_bevy_world_mut()?, id, control)
    }

    /// Stops the editor's video in paint texture `id`, its last picture still shown there; says
    /// whether one played there.
    ///
    /// # Errors
    ///
    /// None but a world with no Bevy world.
    #[cfg(feature = "editor")]
    pub fn video_preview_close(&mut self, id: u32) -> AbyssResult<bool> {
        Ok(crate::video::VideoPreviews::close(self.try_bevy_world_mut()?, id))
    }

    /// Where the editor's video in paint texture `id` is, as a player's status says it: stopped
    /// where none plays there, waiting until its first picture comes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] saying why, for one that could not be played on.
    #[cfg(feature = "editor")]
    pub fn video_preview_status(&mut self, id: u32) -> AbyssResult<VideoStatus> {
        let Some(found) = crate::video::VideoPreviews::status(self.try_bevy_world_mut()?, id)
        else {
            return Ok(VideoStatus::default());
        };
        if let Some(why) = found.failed {
            return Err(AbyssError::Video(why));
        }
        Ok(VideoStatus {
            state: match found.state {
                VideoState::Playing if !found.shown => 1,
                VideoState::Playing => 2,
                VideoState::Paused => 3,
                VideoState::Ended => 4,
            },
            time: found.time,
            length: found.opened.length,
            width: found.opened.width,
            height: found.opened.height,
            tracks: 0,
        })
    }

    /// The sound track at `track` of the video of the Video Player on `entity`, in the file's order;
    /// none until its video is found. A track of the video `of`, where one is given, as a key
    /// carries it.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play), and [`AbyssError::Video`] for a track the video has not,
    /// or a track of another video than the player names.
    pub fn video_track(
        &mut self,
        entity: u64,
        track: u32,
        of: Option<[u64; 2]>,
    ) -> AbyssResult<Option<VideoTrackStatus>> {
        let (player, settings) = self.video_player(entity)?;
        Self::video_of(&settings, of)?;
        let Some(found) = self.video_file(&settings)? else {
            return Ok(None);
        };
        let tracks: Vec<&crate::video::mp4::Mp4Track> = found
            .info
            .tracks
            .iter()
            .filter(|kind| kind.kind == crate::video::mp4::TrackKind::Audio)
            .collect();
        let index = track as usize;
        let Some(said) = tracks.get(index) else {
            return Err(AbyssError::Video(format!(
                "the video has {} sound tracks, so none at {track}",
                tracks.len()
            )));
        };
        let none_by_default = !tracks.iter().any(|track| track.enabled);
        let by_default = said.enabled || (none_by_default && index == 0);
        let mix = self.with_videos(|videos, _| videos.mix_of(player, index))?;
        Ok(Some(VideoTrackStatus {
            name: said.name.clone(),
            language: said.language.clone(),
            channels: said.channels,
            rate: said.sample_rate,
            by_default,
            volume: mix.volume(),
            muted: mix.muted(by_default),
        }))
    }

    /// Sets the sound track at `track` of the Video Player on `entity`: how loud it is, from 0,
    /// where `volume` says, and whether it is muted, where `muted` says. Heard so at once, and kept
    /// for its video as it plays again, until code plays another. A track of the video `of`, where
    /// one is given, as a key carries it.
    ///
    /// # Errors
    ///
    /// As [`video_track`](Self::video_track).
    pub fn video_set_track(
        &mut self,
        entity: u64,
        track: u32,
        volume: Option<f32>,
        muted: Option<bool>,
        of: Option<[u64; 2]>,
    ) -> AbyssResult<()> {
        let (player, settings) = self.video_player(entity)?;
        Self::video_of(&settings, of)?;
        // A track set before its video is found is kept for it, up to as many as a video has.
        let tracks = self.video_file(&settings)?.map_or(crate::video::MOST_TRACKS, |found| {
            let audio = crate::video::mp4::TrackKind::Audio;
            found.info.tracks.iter().filter(|kind| kind.kind == audio).count()
        });
        if track as usize >= tracks {
            return Err(AbyssError::Video(format!(
                "the video has {tracks} sound tracks, so none at {track}"
            )));
        }
        self.with_videos(|videos, _| videos.set_track(player, track as usize, volume, muted))
    }

    /// The video a player names, asked for where it is not found yet; none until it is.
    fn video_file(
        &mut self,
        settings: &VideoPlayer,
    ) -> AbyssResult<Option<crate::video::VideoFile>> {
        if settings.video == [0, 0] {
            return Ok(None);
        }
        let world = self.try_bevy_world_mut()?;
        Ok(world
            .get_resource_mut::<VideoFiles>()
            .and_then(|mut files| files.get(crate::audio::file_of(settings.video))))
    }

    /// Plays the clip `clip` along with the video of the Video Player on `entity`, from `place` as
    /// `options` say, its clip starting `start` seconds into the video: the number of the sound, to
    /// take it away by. See `crate::video`'s notes on sounds played along.
    ///
    /// # Errors
    ///
    /// As [`video_play`](Self::video_play), and [`AbyssError::AssetNotFound`] for an id that names
    /// no clip.
    #[cfg(feature = "audio")]
    pub fn video_add_sound(
        &mut self,
        entity: u64,
        clip: u64,
        place: crate::audio::Place,
        options: crate::audio::PlayOptions,
        start: f64,
    ) -> AbyssResult<u64> {
        let (player, _) = self.video_player(entity)?;
        let handle = self.asset_registry.audio(clip)?;
        let world = self.try_bevy_world_mut()?;
        let mut followers = world
            .get_resource_mut::<crate::video::Followers>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(followers.add(player, crate::audio::ClipRef::Handle(handle), place, options, start))
    }

    /// Takes away the sound numbered `number` played along with a video, stopping it: whether there
    /// was one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    #[cfg(feature = "audio")]
    pub fn video_remove_sound(&mut self, number: u64) -> AbyssResult<bool> {
        let world = self.try_bevy_world_mut()?;
        world.resource_scope(|world, mut followers: Mut<crate::video::Followers>| {
            let requests = world
                .get_resource::<crate::audio::AudioRequests>()
                .ok_or(AbyssError::AssetsNotEnabled)?;
            Ok(followers.remove(number, requests))
        })
    }
}
