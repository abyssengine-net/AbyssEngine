//! The Video Player: the component that plays a video into a render texture, and what plays it.
//!
//! # The clock
//!
//! A video's time runs with the game's: its frames' time, at its speed, held while the game is
//! held. It starts with its first picture, so a video that takes a moment to open is not shown
//! from part way in. Each frame the picture shown is the last one due by then; a decoder that falls
//! behind has its late pictures passed over rather than the video slowed.
//!
//! # Its picture
//!
//! The picture shown goes to the render world with the render texture it is drawn into, which
//! draws it there before the cameras draw that frame (`super::picture`).

use std::collections::{HashMap, HashSet, VecDeque};
use std::sync::Arc;

use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_time::{Time, Virtual};

use super::feed::{Decoded, Feed, PICTURES_AHEAD, Told};
use super::mp4::{Mp4Info, TrackKind};
use super::{Picture, SoundTrack, VideoPlayer, VideoSource};
use crate::game::{GameMode, GamePlay};
use crate::render_texture::TargetTextures;

/// A video file as a player reads it: where it is and what it holds.
#[derive(Clone, Debug)]
pub struct VideoFile {
    /// Where its bytes are, to decode it from.
    pub source: VideoSource,
    /// What it holds.
    pub info: Arc<Mp4Info>,
}

impl VideoFile {
    /// Each sound track's channels, in the file's order.
    fn channels(&self) -> Vec<u16> {
        self.info
            .tracks
            .iter()
            .filter(|track| track.kind == TrackKind::Audio)
            .map(|track| track.channels)
            .collect()
    }
}

/// The videos the players name, by their files' identities: those asked for and not found yet,
/// which the asset registry finds at its next tick; those found; and those no file is, or that
/// cannot be read.
#[derive(Resource, Default)]
pub struct VideoFiles {
    wanted: HashSet<[u8; 16]>,
    found: HashMap<[u8; 16], VideoFile>,
    unknown: HashSet<[u8; 16]>,
}

impl VideoFiles {
    /// The files asked for since the last tick, taken.
    pub(crate) fn take_wanted(&mut self) -> Vec<[u8; 16]> {
        self.wanted.drain().collect()
    }

    /// Says `file` is the video `found`.
    pub(crate) fn found(&mut self, file: [u8; 16], found: VideoFile) {
        self.unknown.remove(&file);
        self.found.insert(file, found);
    }

    /// Says `file` is no video that can be read, so it is not asked for again.
    pub(crate) fn unknown(&mut self, file: [u8; 16]) {
        self.unknown.insert(file);
    }

    /// Whether `file` names no video that can be read.
    pub(crate) fn is_unknown(&self, file: [u8; 16]) -> bool {
        self.unknown.contains(&file)
    }

    /// The video `file` names, asking for it where it is not known yet; none until it is found, or
    /// where it cannot be.
    pub(crate) fn get(&mut self, file: [u8; 16]) -> Option<VideoFile> {
        if let Some(found) = self.found.get(&file) {
            return Some(found.clone());
        }
        if !self.unknown.contains(&file) {
            self.wanted.insert(file);
        }
        None
    }
}

/// Where a video is, for what plays along with it: the seek and lap it is at, how far into the
/// lap, whether its clock has started, whether it plays, and how fast.
#[derive(Clone, Copy, Debug)]
#[cfg_attr(
    not(feature = "audio"),
    allow(dead_code, reason = "what plays along with a video is heard")
)]
pub(crate) struct Clock {
    pub(crate) seek: u32,
    pub(crate) lap: u32,
    pub(crate) time: f64,
    pub(crate) started: bool,
    pub(crate) state: VideoState,
    pub(crate) speed: f64,
}

/// Whether a video is playing, held where it is, or over.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum VideoState {
    /// Playing, its picture and its sound moving on.
    Playing,
    /// Held where it is, its picture shown.
    Paused,
    /// At its end, not looping, or stopped; it shows its last picture until it is played again.
    Ended,
}

/// How many seconds of each heard sound track its ring holds: what its decoder reads ahead.
#[cfg(feature = "audio")]
const RING_SECONDS: f64 = 1.0;

/// A video's sound as its player keeps it: the sound in the engine's audio, the player's side of
/// it, and how its clock is read.
#[cfg(feature = "audio")]
struct Heard {
    sound: crate::audio::Sound,
    handle: super::sound::VideoSoundHandle,
    /// Its sound tracks as the platform decodes them, in the file's order.
    tracks: Vec<Option<SoundTrack>>,
    /// The track its clock follows: the first heard, and its frames a second.
    clock: usize,
    rate: f64,
    /// How many of the clock track's frames each lap played since the last seek held.
    laps: Vec<u64>,
}

/// What a player's sound is played as: its volume, its speed, where it is heard from and on what.
fn options_of(settings: &VideoPlayer) -> crate::audio::PlayOptions {
    crate::audio::PlayOptions {
        volume: if settings.mute { 0.0 } else { settings.volume },
        pitch: settings.playback_speed.max(0.0),
        pan: 0.0,
        looped: false,
        fade_in: 0.0,
        spatial_blend: settings.spatial_blend,
        min_distance: settings.min_distance,
        max_distance: settings.max_distance,
        rolloff: settings.volume_rolloff,
        start: 0.0,
        bus: settings.output,
    }
}

/// A ring for each decoded track, to write it into and to read it from: none for one not decoded.
#[cfg(feature = "audio")]
#[allow(clippy::type_complexity, reason = "the two ends of each ring, once")]
fn rings_for(
    tracks: &[Option<SoundTrack>],
) -> (Vec<Option<super::feed::Ring>>, Vec<Option<(super::sound::Reading, u16, u32)>>) {
    tracks
        .iter()
        .map(|track| match track {
            Some(track) => {
                let room =
                    (f64::from(track.rate) * f64::from(track.channels) * RING_SECONDS) as usize;
                let (writing, reading) = rtrb::RingBuffer::new(room.max(1024));
                (Some(writing), Some((reading, track.channels, track.rate)))
            }
            None => (None, None),
        })
        .unzip()
}

/// Where a video's sound is heard, where the engine plays sound: the requests it is played through,
/// where it is played from, and as what.
#[derive(Clone, Copy)]
#[cfg_attr(not(feature = "audio"), allow(dead_code, reason = "what a video's sound is heard as"))]
pub(crate) struct Hearing<'a> {
    pub(crate) requests: &'a crate::audio::AudioRequests,
    pub(crate) place: crate::audio::Place,
    pub(crate) options: crate::audio::PlayOptions,
}

/// What a picture drawn into a render texture is drawn by: a Video Player, by its entity, or one
/// of the editor's own videos, by the paint texture it is shown in (`super::preview`).
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub(crate) enum PictureOf {
    Player(Entity),
    #[cfg_attr(not(feature = "editor"), allow(dead_code, reason = "the editor's own videos"))]
    Preview(u32),
}

/// A video playing, or held, on a player.
pub(crate) struct Playback {
    file: VideoFile,
    feed: Feed,
    pub(crate) state: VideoState,
    looping: bool,
    speed: f64,
    /// The seek it is at, the lap of it, and how far into the lap it is, in seconds; and where
    /// the seek landed, where its first lap starts.
    seek: u32,
    lap: u32,
    pub(crate) time: f64,
    base: f64,
    /// Whether its clock runs: from its first picture on.
    started: bool,
    /// Pictures that came and are not due yet.
    queue: VecDeque<Decoded>,
    /// What it shows, numbered so a new one is told from the last.
    pub(crate) shown: Option<Arc<Picture>>,
    pub(crate) shown_number: u64,
    /// Its sound tracks, once it is open, as the platform decodes them.
    pub(crate) tracks: Option<Vec<Option<SoundTrack>>>,
    /// Whether each of its sound tracks plays by default, and how loud each is heard, in the
    /// file's order.
    pub(crate) defaults: Vec<bool>,
    pub(crate) volumes: Vec<f32>,
    #[cfg(feature = "audio")]
    heard: Option<Heard>,
    /// The seek and lap its decoder ended after, where it did.
    ended_at: Option<(u32, u32)>,
    /// Why it failed, where it did; it shows nothing more.
    pub(crate) failed: Option<String>,
}

impl Playback {
    pub(crate) fn start(file: VideoFile, looping: bool, speed: f32, mix: &[TrackMix]) -> Self {
        let channels = file.channels();
        let rings = channels.iter().map(|_| None).collect();
        let feed = Feed::start(file.source.clone(), channels, rings, None, looping);
        let defaults = plays_by_default(&file.info);
        let volumes = heard(&defaults, mix);
        Self {
            file,
            feed,
            state: VideoState::Playing,
            looping,
            speed: f64::from(speed.max(0.0)),
            seek: 0,
            lap: 0,
            time: 0.0,
            base: 0.0,
            started: false,
            queue: VecDeque::new(),
            shown: None,
            shown_number: 0,
            tracks: None,
            defaults,
            volumes,
            #[cfg(feature = "audio")]
            heard: None,
            ended_at: None,
            failed: None,
        }
    }

    /// Where it is, for what plays along with it.
    pub(crate) fn clock(&self) -> Clock {
        Clock {
            seek: self.seek,
            lap: self.lap,
            time: self.time,
            started: self.started,
            state: self.state,
            speed: self.speed,
        }
    }

    /// How long a lap lasts: the video's own length.
    pub(crate) fn length(&self) -> f64 {
        self.file.info.duration
    }

    /// Goes to `seconds` from the start, keeping on as it was: playing or held, and one that had
    /// ended held there.
    pub(crate) fn seek(&mut self, seconds: f64) {
        let to = seconds.clamp(0.0, self.length().max(0.0));
        self.seek = self.seek.wrapping_add(1);
        self.lap = 0;
        self.time = to;
        self.base = to;
        self.queue.clear();
        self.ended_at = None;
        self.started = false;
        if self.state == VideoState::Ended {
            self.state = VideoState::Paused;
        }
        #[cfg(feature = "audio")]
        if let Some(heard) = &mut self.heard {
            let (writing, reading) = rings_for(&heard.tracks);
            heard.handle.swap(self.seek, reading);
            heard.laps.clear();
            self.feed.seek(to, self.seek, writing, Some(heard.clock));
            return;
        }
        let rings = self.file.channels().iter().map(|_| None).collect();
        self.feed.seek(to, self.seek, rings, None);
    }

    pub(crate) fn set_looping(&mut self, looping: bool) {
        if looping != self.looping {
            self.looping = looping;
            self.feed.set_looping(looping);
        }
    }

    /// Hears its sound tracks as `mix` sets them.
    fn mix(&mut self, mix: &[TrackMix]) {
        self.volumes = heard(&self.defaults, mix);
        #[cfg(feature = "audio")]
        if let Some(heard) = &self.heard {
            for (track, &volume) in self.volumes.iter().enumerate() {
                heard.handle.shared.set_volume(track, volume);
            }
        }
    }

    /// Starts hearing its sound once it knows its tracks, where the engine plays sound: a ring for
    /// each decoded track, given to its decoder from where it is now, and its sound played as
    /// `hearing` says.
    #[cfg(feature = "audio")]
    fn hear(&mut self, hearing: Hearing<'_>, tracks: &[Option<SoundTrack>]) {
        let requests = hearing.requests;
        let Some(clock) = tracks.iter().position(Option::is_some) else {
            return;
        };
        let rate = f64::from(tracks[clock].map_or(48_000, |track| track.rate));
        let (writing, reading) = rings_for(tracks);
        self.seek = self.seek.wrapping_add(1);
        self.lap = 0;
        self.base = self.time;
        self.queue.clear();
        self.ended_at = None;
        self.feed.seek(self.time, self.seek, writing, Some(clock));
        let silent = (0..tracks.len()).map(|_| None).collect();
        let (data, mut handle) = super::sound::VideoSoundData::new(silent, &self.volumes);
        handle.swap(self.seek, reading);
        let sound = requests.play_video(data, hearing.place, hearing.options);
        if self.state == VideoState::Paused {
            requests.control(sound, crate::audio::Control::Pause(0.0));
        }
        self.heard =
            Some(Heard { sound, handle, tracks: tracks.to_vec(), clock, rate, laps: Vec::new() });
    }

    /// Stops its sound, where it has one.
    pub(crate) fn stop_sound(&mut self, requests: Option<&crate::audio::AudioRequests>) {
        #[cfg(feature = "audio")]
        if let (Some(heard), Some(requests)) = (self.heard.take(), requests) {
            requests.control(heard.sound, crate::audio::Control::Stop(0.0));
        }
        #[cfg(not(feature = "audio"))]
        let _ = requests;
    }

    /// Holds it where it is, its sound with it.
    pub(crate) fn pause(&mut self, requests: Option<&crate::audio::AudioRequests>) {
        if self.state == VideoState::Playing {
            self.state = VideoState::Paused;
            self.control(requests, crate::audio::Control::Pause(0.0));
        }
    }

    /// Plays it on from where it is held; one at its end from its start.
    pub(crate) fn resume(&mut self, requests: Option<&crate::audio::AudioRequests>) {
        match self.state {
            VideoState::Playing => {}
            VideoState::Paused => {
                self.state = VideoState::Playing;
                self.control(requests, crate::audio::Control::Resume(0.0));
            }
            VideoState::Ended => {
                self.seek(0.0);
                self.state = VideoState::Playing;
                self.control(requests, crate::audio::Control::Resume(0.0));
            }
        }
    }

    fn control(
        &self,
        requests: Option<&crate::audio::AudioRequests>,
        control: crate::audio::Control,
    ) {
        #[cfg(feature = "audio")]
        if let (Some(heard), Some(requests)) = (&self.heard, requests) {
            requests.control(heard.sound, control);
        }
        #[cfg(not(feature = "audio"))]
        let _ = (requests, control);
    }

    /// Moves it on by `seconds` of the game's time: what it was told, the pictures that came, its
    /// clock, and the picture it shows.
    pub(crate) fn advance(&mut self, seconds: f64, hearing: Option<Hearing<'_>>) {
        while let Some(told) = self.feed.next_told() {
            match told {
                Told::Opened { tracks, .. } => {
                    #[cfg(feature = "audio")]
                    if let Some(hearing) = hearing {
                        self.hear(hearing, &tracks);
                    }
                    self.tracks = Some(tracks);
                }
                Told::Failed(why) => {
                    bevy_log::warn!("A Video Player stopped: {why}");
                    self.failed = Some(why);
                    self.state = VideoState::Ended;
                }
                Told::Ended { seek, lap } => self.ended_at = Some((seek, lap)),
                #[cfg(feature = "audio")]
                Told::Lapped { seek, frames, .. } => {
                    if let Some(heard) = &mut self.heard
                        && seek == self.seek
                    {
                        heard.laps.push(frames);
                    }
                }
                #[cfg(not(feature = "audio"))]
                Told::Lapped { .. } => {}
            }
        }
        #[cfg(not(feature = "audio"))]
        let _ = hearing;

        // The decoder tells it ended only once every picture is on its way, so with that told and
        // none left on the way, none is to come.
        let mut drained = false;
        while self.queue.len() <= PICTURES_AHEAD {
            match self.feed.next_picture() {
                Ok(decoded) if decoded.seek == self.seek => self.queue.push_back(decoded),
                // From before a seek.
                Ok(_) => {}
                Err(_) => {
                    drained = true;
                    break;
                }
            }
        }

        // The clock starts with the first picture: at the start, or where a seek landed, which
        // the first picture after it is at or before. It follows the sound where it is heard, until
        // the sound is over, and the game's time otherwise.
        self.started |= !self.queue.is_empty();
        let heard_to_end = self.follow_sound();
        if self.state == VideoState::Playing && self.started && heard_to_end {
            self.time += seconds * self.speed;
            let length = self.length();
            if self.looping && length > 0.0 {
                while self.time >= length {
                    self.time -= length;
                    self.lap += 1;
                }
            }
        }

        // The last picture due by now.
        let mut due = None;
        while self
            .queue
            .front()
            .is_some_and(|next| (next.lap, next.picture.time) <= (self.lap, self.time + 1e-6))
        {
            due = self.queue.pop_front();
        }
        if let Some(decoded) = due {
            self.shown = Some(Arc::new(decoded.picture));
            self.shown_number += 1;
        }

        // Over: a video that does not loop, decoded to its end, every picture shown, its time out.
        if self.state == VideoState::Playing
            && !self.looping
            && self.ended_at == Some((self.seek, self.lap))
            && self.queue.is_empty()
            && drained
            && heard_to_end
            && self.time >= self.length() - 1e-3
        {
            self.state = VideoState::Ended;
            self.time = self.length();
            self.stop_sound(hearing.map(|hearing| hearing.requests));
        }
    }

    /// Sets the clock where its sound has played to, where it is heard: whether its sound is over,
    /// or it has none, so the game's time moves it on.
    fn follow_sound(&mut self) -> bool {
        #[cfg(feature = "audio")]
        if let Some(heard) = &self.heard {
            if heard.handle.shared.finished() {
                return true;
            }
            let (swap, played) = heard.handle.shared.played();
            // Until the sound has the rings of the last seek, it is held where the seek landed.
            if swap == self.seek {
                let mut frames = played;
                let mut lap = 0u32;
                for &length in &heard.laps {
                    if frames < length as f64 {
                        break;
                    }
                    frames -= length as f64;
                    lap += 1;
                }
                self.lap = lap;
                self.time = if lap == 0 { self.base } else { 0.0 } + frames / heard.rate;
            }
            return false;
        }
        true
    }
}

/// Whether each sound track of `info` plays by default: those the file plays, or the first where it
/// plays none.
fn plays_by_default(info: &Mp4Info) -> Vec<bool> {
    let enabled: Vec<bool> = info
        .tracks
        .iter()
        .filter(|track| track.kind == TrackKind::Audio)
        .map(|track| track.enabled)
        .collect();
    let none = !enabled.iter().any(|&on| on);
    enabled.iter().enumerate().map(|(index, &on)| on || (none && index == 0)).collect()
}

/// How a game's code set one of a player's sound tracks: how loud, and whether muted; what it did
/// not set is as the file says.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub(crate) struct TrackMix {
    pub(crate) volume: Option<f32>,
    pub(crate) muted: Option<bool>,
}

impl TrackMix {
    /// How loud the track is: whole unless code said otherwise.
    pub(crate) fn volume(self) -> f32 {
        self.volume.unwrap_or(1.0)
    }

    /// Whether the track is muted, where it plays by default unless `default` is false.
    pub(crate) fn muted(self, default: bool) -> bool {
        self.muted.unwrap_or(!default)
    }

    /// How loud the track is heard.
    fn heard(self, default: bool) -> f32 {
        if self.muted(default) { 0.0 } else { self.volume() }
    }
}

/// Every player's video playing or held, by its entity.
#[derive(Resource, Default)]
pub struct Videos {
    pub(crate) playing: HashMap<Entity, Playback>,
    /// The players started on awake this play, or asked to play by code, so each starts once.
    awake: HashSet<Entity>,
    /// The players a game's code asked to play, waiting for their videos to be found.
    asked: HashSet<Entity>,
    /// Each player's sound tracks as code set them, by their place in the file, kept whether its
    /// video plays or not.
    mixes: HashMap<Entity, Vec<TrackMix>>,
    mode: Option<GameMode>,
}

impl Videos {
    /// Plays the video `file` on `player` from its start, as the player says, stopping what it
    /// played before.
    pub(crate) fn play(
        &mut self,
        player: Entity,
        file: VideoFile,
        settings: &VideoPlayer,
        requests: Option<&crate::audio::AudioRequests>,
    ) {
        self.stop(player, requests);
        let mix = self.mixes.get(&player).cloned().unwrap_or_default();
        let playback = Playback::start(file, settings.looping, settings.playback_speed, &mix);
        self.playing.insert(player, playback);
    }

    /// Asks `player` to play its video from its start, as soon as it is found; what it played
    /// before stopped.
    pub(crate) fn ask(&mut self, player: Entity, requests: Option<&crate::audio::AudioRequests>) {
        self.stop(player, requests);
        self.asked.insert(player);
        self.awake.insert(player);
    }

    /// Stops `player`'s video, its decoder and its sound let go of; its picture stays where it was
    /// drawn.
    pub(crate) fn stop(&mut self, player: Entity, requests: Option<&crate::audio::AudioRequests>) {
        self.asked.remove(&player);
        if let Some(mut playback) = self.playing.remove(&player) {
            playback.stop_sound(requests);
        }
    }

    /// The video `player` plays or holds, if any.
    pub(crate) fn playback(&self, player: Entity) -> Option<&Playback> {
        self.playing.get(&player)
    }

    /// The video `player` plays or holds, to change, if any.
    pub(crate) fn playback_mut(&mut self, player: Entity) -> Option<&mut Playback> {
        self.playing.get_mut(&player)
    }

    /// Whether `player` was asked to play and waits for its video to be found.
    pub(crate) fn is_asked(&self, player: Entity) -> bool {
        self.asked.contains(&player)
    }

    /// Forgets how code set the sound tracks of `player`, as it is given another video.
    pub(crate) fn forget_tracks(&mut self, player: Entity) {
        self.mixes.remove(&player);
    }

    /// How code set the sound track at `track` of `player`.
    pub(crate) fn mix_of(&self, player: Entity, track: usize) -> TrackMix {
        self.mixes.get(&player).and_then(|mix| mix.get(track)).copied().unwrap_or_default()
    }

    /// Sets the sound track at `track` of `player` as code says: its volume, or whether it is
    /// muted, where it says; heard so at once where the video plays, and as it starts otherwise.
    pub(crate) fn set_track(
        &mut self,
        player: Entity,
        track: usize,
        volume: Option<f32>,
        muted: Option<bool>,
    ) {
        let mix = self.mixes.entry(player).or_default();
        if mix.len() <= track {
            mix.resize(track + 1, TrackMix::default());
        }
        let was = mix[track];
        if let Some(volume) = volume {
            mix[track].volume = Some(volume.max(0.0));
        }
        if let Some(muted) = muted {
            mix[track].muted = Some(muted);
        }
        // Games set their tracks each frame: heard again only as one changes.
        if mix[track] != was
            && let Some(playback) = self.playing.get_mut(&player)
        {
            playback.mix(mix);
        }
    }
}

/// How loud each sound track is heard, each playing by default as `defaults` says, set as `mix`
/// says.
fn heard(defaults: &[bool], mix: &[TrackMix]) -> Vec<f32> {
    defaults
        .iter()
        .enumerate()
        .map(|(track, &default)| mix.get(track).copied().unwrap_or_default().heard(default))
        .collect()
}

/// What each player with a picture draws into its render texture this frame, for the render world.
#[derive(Resource, Default)]
pub(crate) struct Drawn {
    pub(crate) pictures: Vec<DrawnPicture>,
}

/// A picture drawn into a render texture.
#[derive(Clone)]
pub(crate) struct DrawnPicture {
    pub(crate) of: PictureOf,
    pub(crate) target: bevy_asset::AssetId<Image>,
    pub(crate) picture: Arc<Picture>,
    pub(crate) number: u64,
}

/// Starts each player that plays on awake as play starts or it is spawned, once its video is
/// found; moves every video on; stops them all as play stops; and says what each draws where.
#[allow(clippy::needless_pass_by_value, reason = "a system's resources")]
#[allow(clippy::too_many_arguments, reason = "a system's resources")]
pub(crate) fn play_videos(
    mut videos: ResMut<Videos>,
    mut files: ResMut<VideoFiles>,
    mut textures: ResMut<TargetTextures>,
    mut drawn: ResMut<Drawn>,
    requests: Option<Res<crate::audio::AudioRequests>>,
    play: Option<Res<GamePlay>>,
    time: Option<Res<Time<Virtual>>>,
    players: Query<(Entity, Ref<VideoPlayer>)>,
) {
    let requests = requests.as_deref();
    let mode = play.map_or(GameMode::Playing, |play| play.mode());
    let was = videos.mode.replace(mode);
    if mode == GameMode::Editing {
        if was.is_some_and(|was| was != GameMode::Editing) {
            // The engine's audio stops every sound as play stops, the videos' among them.
            videos.playing.clear();
            videos.awake.clear();
            videos.asked.clear();
            videos.mixes.clear();
        }
        drawn.pictures.clear();
        return;
    }

    // Those code asked to play, once their videos are found; one that names none, or no video that
    // can be read, asked no more.
    let asked: Vec<Entity> = videos.asked.iter().copied().collect();
    for player in asked {
        let Ok((_, settings)) = players.get(player) else {
            videos.asked.remove(&player);
            continue;
        };
        let file = crate::audio::file_of(settings.video);
        if settings.video == [0, 0] || files.is_unknown(file) {
            videos.asked.remove(&player);
        } else if let Some(found) = files.get(file) {
            videos.asked.remove(&player);
            videos.play(player, found, &settings, requests);
        }
    }

    if mode == GameMode::Playing {
        for (player, settings) in &players {
            if !settings.play_on_awake || videos.awake.contains(&player) || settings.video == [0, 0]
            {
                continue;
            }
            if let Some(file) = files.get(crate::audio::file_of(settings.video)) {
                videos.play(player, file, &settings, requests);
                videos.awake.insert(player);
            }
        }
    }

    let seconds = time.map_or(0.0, |time| time.delta_secs_f64());
    let videos = &mut *videos;
    let gone: Vec<Entity> =
        videos.playing.keys().copied().filter(|player| !players.contains(*player)).collect();
    for player in gone {
        videos.stop(player, requests);
    }
    for (player, playback) in &mut videos.playing {
        let Ok((_, settings)) = players.get(*player) else {
            continue;
        };
        if settings.is_changed() {
            playback.set_looping(settings.looping);
            playback.speed = f64::from(settings.playback_speed.max(0.0));
            #[cfg(feature = "audio")]
            {
                let options = options_of(&settings);
                playback.control(requests, crate::audio::Control::Volume(options.volume, 0.0));
                playback.control(requests, crate::audio::Control::Pitch(options.pitch, 0.0));
            }
        }
        let hearing = requests.map(|requests| Hearing {
            requests,
            place: crate::audio::Place::On(*player),
            options: options_of(&settings),
        });
        playback.advance(if mode == GameMode::Playing { seconds } else { 0.0 }, hearing);
    }

    drawn.pictures.clear();
    for (player, settings) in &players {
        let Some(playback) = videos.playing.get(&player) else {
            continue;
        };
        let Some(picture) = &playback.shown else {
            continue;
        };
        if settings.target_texture == [0, 0] {
            continue;
        }
        let file = crate::audio::file_of(settings.target_texture);
        let Some(target) = textures.picture_named(file) else {
            continue;
        };
        drawn.pictures.push(DrawnPicture {
            of: PictureOf::Player(player),
            target: target.id(),
            picture: picture.clone(),
            number: playback.shown_number,
        });
    }
}

/// Gives a world what plays its Video Players.
pub(super) fn install(app: &mut bevy_app::App) {
    app.init_resource::<VideoFiles>().init_resource::<Videos>().init_resource::<Drawn>();
    // After where everything is is worked out, as sound is played from it; and after the render
    // textures it draws into are read and fitted to the screen.
    app.add_systems(
        bevy_app::PostUpdate,
        play_videos
            .after(bevy_transform::TransformSystems::Propagate)
            .after(crate::render_texture::Paced),
    );
    #[cfg(feature = "audio")]
    {
        app.init_resource::<super::follow::Followers>();
        app.add_systems(
            bevy_app::PostUpdate,
            super::follow::follow_videos
                .after(play_videos)
                .after(bevy_transform::TransformSystems::Propagate),
        );
    }
}
