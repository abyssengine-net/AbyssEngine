//! Sound: the clips a game plays from code, where each is heard from, and the listener.
//!
//! # Kira plays it
//!
//! The engine plays sound through Kira, which mixes sounds on tracks and sends the result to the
//! platform's output through cpal. A world made with sound ([`install`]) opens the output device.
//! One made without, or on a machine with no device, plays to Kira's mock backend, which the
//! engine advances by each frame's time: everything works the same and nothing is heard, which is
//! how tests play sound. In the editor the output is played through a stream of the editor's own
//! ([`output`]), so a video recorded at a steady rate can take the sound one game frame at a time,
//! and the game track's output is copied for the video as it is made ([`tap`]); see
//! `crate::record`.
//!
//! # A clip
//!
//! An [`AudioClip`] is a project file (WAV, OGG Vorbis, MP3 or FLAC) or its pack entry, kept as
//! its Load Type says ([`AudioLoadType`]): decoded whole on load, kept as the file's bytes and
//! decoded while playing, or streamed from the file or pack while playing. It is loaded and held
//! like any other asset; see [`crate::asset`].
//!
//! In a browser every clip is decoded whole, whatever its Load Type: Kira streams on a thread of
//! its own and has no streaming on the web, where a game has one thread (kira 0.12.5,
//! `src/sound.rs:23-24`, `streaming` declared only off `wasm32`).
//!
//! # A sound
//!
//! A sound is requested through [`AudioRequests`]: from C# through the engine's API, from a game's
//! Rust systems through [`GameAudio`]. It gets its [`Sound`] at once, which names it from then on:
//! to stop, pause, resume or fade it, change its volume and pitch, or ask whether it still plays.
//! It starts on the first frame its clip has loaded by, so one requested while its clip loads
//! starts once it has.
//!
//! Played on its own it is a 2D sound, heard the same wherever the listener is. Played at a point
//! in the world, or on an entity (following it as it moves, stopping if it is despawned), it is a
//! 3D sound: it pans by which side of the listener it is on, and its volume falls with distance
//! by its rolloff ([`Rolloff`]), at full volume within its minimum distance. Its spatial blend
//! says how much of that applies, from none (2D) to all. Kira's own falloff fades in decibels
//! along a curve, so the engine computes the rolloff itself each frame and gives Kira only the
//! panning.
//!
//! # The listener
//!
//! Sound is heard from the first entity with an [`AudioListener`], or, where a game has none, from
//! its first camera that draws the screen, not into a render texture: what is to its right is
//! heard on the right.
//!
//! # An Audio Source
//!
//! An entity with an [`AudioSource`] plays its clip from where it is: when play starts, or when it
//! is spawned during play, if Play On Awake is set, and whenever asked
//! ([`AudioRequests::play_source`]). Its clip is named by its file's id, which a scene keeps
//! however the file moves, and loaded when first played. Its settings are reread when they
//! change, so a playing sound becomes louder, higher, looped or panned at once. A source with no
//! clip plays nothing.
//!
//! # Mute
//!
//! Every sound a game plays can be muted together ([`AudioRequests::set_muted`]), and is heard
//! again from where it now is when the mute is lifted: the editor's Mute Audio.
//!
//! # Play, pause and stop
//!
//! In the editor, a game's sounds pause and resume with its play, and all of them stop when play
//! stops, as everything else it changed is restored.

#[cfg(feature = "audio")]
use std::io::Cursor;
#[cfg(not(target_arch = "wasm32"))]
use std::path::PathBuf;
#[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
use std::sync::Arc;
use std::sync::{Mutex, MutexGuard, PoisonError};
#[cfg(feature = "audio")]
use std::time::Duration;

use bevy_app::{App, PostUpdate};
#[cfg(feature = "audio")]
use bevy_asset::Assets;
use bevy_asset::{Asset, AssetApp, AssetId, Handle};
#[cfg(feature = "audio")]
use bevy_camera::Camera;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
#[cfg(feature = "audio")]
use bevy_math::Quat;
use bevy_math::Vec3;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::prelude::ReflectDefault;
use bevy_reflect::{Reflect, TypePath};
#[cfg(feature = "audio")]
use bevy_time::{Real, Time, Virtual};
#[cfg(feature = "audio")]
use bevy_transform::TransformSystems;
#[cfg(feature = "audio")]
use bevy_transform::components::GlobalTransform;
#[cfg(all(feature = "audio", not(all(feature = "editor", not(target_arch = "wasm32")))))]
use kira::backend::cpal::CpalBackend;
#[cfg(feature = "audio")]
use kira::backend::mock::{MockBackend, MockBackendSettings};
#[cfg(feature = "audio")]
use kira::listener::{ListenerHandle, ListenerId};
#[cfg(feature = "audio")]
use kira::sound::static_sound::{StaticSoundData, StaticSoundHandle};
#[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
use kira::sound::streaming::{StreamingSoundData, StreamingSoundHandle};
#[cfg(feature = "audio")]
use kira::sound::{FromFileError, PlaybackState};
#[cfg(feature = "audio")]
use kira::track::{SpatialTrackBuilder, SpatialTrackHandle, TrackBuilder, TrackHandle};
#[cfg(feature = "audio")]
use kira::{
    AudioManager, AudioManagerSettings, Capacities, Decibels, Panning, PlaybackRate, Tween,
};

#[cfg(feature = "audio")]
use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};
#[cfg(feature = "audio")]
use crate::game::{GameMode, GamePlay};
use crate::hint::{AssetRef, AudioBusRef, EntitySlot, Range, Tooltip};
#[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
use crate::pack::{Pack, PackWindow};

pub mod bus;
pub mod effect;
#[cfg(feature = "audio")]
pub mod import;
#[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
mod output;
#[cfg(all(feature = "audio", feature = "video"))]
mod tap;

#[cfg(test)]
mod tests;

/// What the platform's output is played to: in the editor on a desktop, its own, which a video it
/// records can step ([`output`]); in a game, and in a browser, Kira's cpal backend.
#[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
type DeviceBackend = output::DeviceOutput;
#[cfg(all(feature = "audio", not(all(feature = "editor", not(target_arch = "wasm32")))))]
type DeviceBackend = CpalBackend;

/// How a clip is kept once it is loaded: what its import settings call its Load Type.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum AudioLoadType {
    /// Decoded whole as it loads, so it plays at once and as often as asked, at the most memory.
    #[default]
    DecompressOnLoad = 0,
    /// Kept as the file's bytes and decoded as each sound of it plays: less memory, more work.
    CompressedInMemory = 1,
    /// Read from its file or its pack as each sound of it plays, and kept nowhere: for music and
    /// what else is long.
    Streaming = 2,
}

impl AudioLoadType {
    /// The load type the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::DecompressOnLoad, Self::CompressedInMemory, Self::Streaming]
            .into_iter()
            .find(|&load| load as u32 == code)
    }
}

/// What a clip's import settings say of it as it is played. `#[repr(C)]`, 16 bytes, mirrored in
/// C# and written at the head of a clip's entry in a pack.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct AudioSettings {
    /// How it is kept once loaded: an [`AudioLoadType`].
    pub load_type: u32,
    /// Nothing; written as zero, for what more a clip's settings say.
    pub reserved: [u32; 3],
}

impl AudioSettings {
    /// The settings of a clip nothing says anything of: decoded whole as it loads.
    pub const DEFAULT: Self = Self { load_type: 0, reserved: [0; 3] };

    /// The settings with this load type.
    pub fn with_load_type(load_type: AudioLoadType) -> Self {
        Self { load_type: load_type as u32, ..Self::DEFAULT }
    }

    /// How the clip is kept once loaded.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for a load type the engine does not have.
    pub fn load_type(&self) -> AbyssResult<AudioLoadType> {
        AudioLoadType::from_code(self.load_type)
            .ok_or_else(|| AbyssError::InvalidAudio(format!("{} is no load type", self.load_type)))
    }
}

/// A sound clip, as a game plays it: kept as its Load Type says, or nothing where it could not be
/// read. See the module's notes.
#[derive(Asset, TypePath, Clone)]
pub struct AudioClip {
    data: ClipData,
    duration: f64,
}

#[derive(Clone)]
enum ClipData {
    /// Decoded whole.
    #[cfg(feature = "audio")]
    Decoded(Box<StaticSoundData>),
    /// The file's bytes, decoded as it plays.
    #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
    Encoded(Arc<[u8]>),
    /// Read from its file as it plays.
    #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
    File(PathBuf),
    /// Read from its entry in a pack as it plays.
    #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
    Packed(PackWindow),
    /// Nothing: the clip could not be read, which was said when it was tried.
    Missing,
}

impl std::fmt::Debug for AudioClip {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        let kept = match &self.data {
            #[cfg(feature = "audio")]
            ClipData::Decoded(_) => "decoded",
            #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
            ClipData::Encoded(_) => "encoded",
            #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
            ClipData::File(_) => "a file",
            #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
            ClipData::Packed(_) => "a pack",
            ClipData::Missing => "missing",
        };
        f.debug_struct("AudioClip").field("kept", &kept).field("duration", &self.duration).finish()
    }
}

impl AudioClip {
    /// A clip of a file's bytes, kept as `load_type` says: decoded whole, or kept as they are.
    /// Streaming keeps them as they are too, for a file read whole already. In a browser, decoded
    /// whole; see the module's notes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for bytes Kira cannot decode, naming `name`.
    #[cfg(feature = "audio")]
    pub fn from_bytes(name: &str, bytes: Vec<u8>, load_type: AudioLoadType) -> AbyssResult<Self> {
        #[cfg(target_arch = "wasm32")]
        let load_type = {
            let _ = load_type;
            AudioLoadType::DecompressOnLoad
        };
        match load_type {
            AudioLoadType::DecompressOnLoad => {
                let stated = import::stated_frames(&bytes);
                let mut data = StaticSoundData::from_cursor(Cursor::new(bytes))
                    .map_err(|error| unreadable(name, &error))?;
                // A WAV whose last block runs past its end, cut where it says it ends; see
                // `import`'s notes.
                if let Some(stated) = stated
                    && stated < data.num_frames()
                {
                    data = data.slice(
                        kira::sound::PlaybackPosition::Samples(0)
                            ..kira::sound::PlaybackPosition::Samples(stated),
                    );
                }
                Ok(Self {
                    duration: data.duration().as_secs_f64(),
                    data: ClipData::Decoded(Box::new(data)),
                })
            }
            #[cfg(not(target_arch = "wasm32"))]
            AudioLoadType::CompressedInMemory | AudioLoadType::Streaming => {
                let bytes: Arc<[u8]> = bytes.into();
                let probe = StreamingSoundData::from_cursor(Cursor::new(bytes.clone()))
                    .map_err(|error| unreadable(name, &error))?;
                Ok(Self {
                    duration: probe.duration().as_secs_f64(),
                    data: ClipData::Encoded(bytes),
                })
            }
            #[cfg(target_arch = "wasm32")]
            AudioLoadType::CompressedInMemory | AudioLoadType::Streaming => {
                unreachable!("every clip is decoded whole in a browser")
            }
        }
    }

    /// A clip read from `path` as each sound of it plays.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for a file that cannot be opened or decoded.
    #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
    pub fn streamed(path: PathBuf) -> AbyssResult<Self> {
        let probe = StreamingSoundData::from_file(&path)
            .map_err(|error| unreadable(&path.display().to_string(), &error))?;
        Ok(Self { duration: probe.duration().as_secs_f64(), data: ClipData::File(path) })
    }

    /// A clip read from `stored` bytes of `pack` from `offset` on as each sound of it plays.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for bytes Kira cannot decode, naming `name`.
    #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
    pub(crate) fn packed(
        name: &str,
        pack: Arc<Pack>,
        offset: u64,
        stored: u64,
    ) -> AbyssResult<Self> {
        let window = PackWindow::new(pack, offset, stored);
        let probe = StreamingSoundData::from_media_source(window.clone())
            .map_err(|error| unreadable(name, &error))?;
        Ok(Self { duration: probe.duration().as_secs_f64(), data: ClipData::Packed(window) })
    }

    /// A clip of a file's bytes, in a game built without sound: nothing, as nothing plays it.
    ///
    /// # Errors
    ///
    /// None: it has the signature of the one that decodes, for what loads a clip either way.
    #[cfg(not(feature = "audio"))]
    #[allow(clippy::unnecessary_wraps, reason = "the signature of the build with sound")]
    pub fn from_bytes(
        _name: &str,
        _bytes: Vec<u8>,
        _load_type: AudioLoadType,
    ) -> AbyssResult<Self> {
        Ok(Self::missing())
    }

    /// A clip of a file, in a game built without sound: nothing, as nothing plays it.
    ///
    /// # Errors
    ///
    /// None, as [`AudioClip::from_bytes`] in such a game.
    #[cfg(all(not(feature = "audio"), not(target_arch = "wasm32")))]
    #[allow(clippy::unnecessary_wraps, reason = "the signature of the build with sound")]
    pub fn streamed(_path: PathBuf) -> AbyssResult<Self> {
        Ok(Self::missing())
    }

    /// A clip of a pack's entry, in a game built without sound: nothing, as nothing plays it.
    ///
    /// # Errors
    ///
    /// None, as [`AudioClip::from_bytes`] in such a game.
    #[cfg(all(not(feature = "audio"), not(target_arch = "wasm32")))]
    #[allow(clippy::unnecessary_wraps, reason = "the signature of the build with sound")]
    pub(crate) fn packed(
        _name: &str,
        _pack: std::sync::Arc<crate::pack::Pack>,
        _offset: u64,
        _stored: u64,
    ) -> AbyssResult<Self> {
        Ok(Self::missing())
    }

    /// The clip of a file that could not be read: a sound of it plays nothing.
    pub(crate) fn missing() -> Self {
        Self { data: ClipData::Missing, duration: 0.0 }
    }

    /// How long it plays, in seconds, at its own pitch.
    pub fn duration(&self) -> f64 {
        self.duration
    }

    /// Whether it could be read.
    pub fn is_missing(&self) -> bool {
        matches!(self.data, ClipData::Missing)
    }

    /// How it is kept, as a load type.
    pub fn kept(&self) -> Option<AudioLoadType> {
        match self.data {
            #[cfg(feature = "audio")]
            ClipData::Decoded(_) => Some(AudioLoadType::DecompressOnLoad),
            #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
            ClipData::Encoded(_) => Some(AudioLoadType::CompressedInMemory),
            #[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
            ClipData::File(_) | ClipData::Packed(_) => Some(AudioLoadType::Streaming),
            ClipData::Missing => None,
        }
    }
}

#[cfg(feature = "audio")]
fn unreadable(name: &str, error: &FromFileError) -> AbyssError {
    AbyssError::InvalidAudio(format!("{name} could not be read as sound: {error}"))
}

/// A clip's bytes in a pack, read where they are: what Symphonia streams a packed clip from.
#[cfg(all(feature = "audio", not(target_arch = "wasm32")))]
impl symphonia::core::io::MediaSource for PackWindow {
    fn is_seekable(&self) -> bool {
        true
    }

    fn byte_len(&self) -> Option<u64> {
        Some(self.len())
    }
}

/// A sound a game asked for, by the number it was given; zero is none.
#[repr(transparent)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default, PartialOrd, Ord)]
pub struct Sound(pub u64);

/// How a 3D sound's volume falls with its distance from the listener.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Reflect)]
#[reflect(Default, Clone)]
pub enum Rolloff {
    /// The minimum distance over the distance: loud near and falling fast, then slowly, to what it
    /// is at the maximum distance, where it stays.
    #[default]
    Logarithmic = 0,
    /// Straight from the whole of it at the minimum distance to nothing at the maximum.
    Linear = 1,
}

impl Rolloff {
    /// The rolloff the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::Logarithmic, Self::Linear].into_iter().find(|&rolloff| rolloff as u32 == code)
    }

    /// How much of a sound is heard `distance` from it, from zero to one, with its minimum and
    /// maximum distances.
    pub fn gain(self, distance: f32, min: f32, max: f32) -> f32 {
        let min = min.max(1e-6);
        let max = max.max(min);
        match self {
            Self::Logarithmic => min / distance.clamp(min, max),
            Self::Linear if max <= min => f32::from(distance <= min),
            Self::Linear => (1.0 - (distance - min) / (max - min)).clamp(0.0, 1.0),
        }
    }
}

/// How a sound is played: how loud and how high, whether it loops and fades in, and, played in the
/// world, how it falls off.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct PlayOptions {
    /// How loud, from zero, silent, to one, the clip as it is.
    pub volume: f32,
    /// How fast, and so how high: one is the clip as it is, two an octave up and twice as fast.
    pub pitch: f32,
    /// Where between the speakers, from -1, the left, to 1, the right.
    pub pan: f32,
    /// Whether it plays again from the start each time it ends, until it is stopped.
    pub looped: bool,
    /// How many seconds it takes to come up from silence.
    pub fade_in: f32,
    /// Played in the world, how much of a 3D sound it is: zero heard as a 2D sound is, one
    /// panned and fallen off by where it is.
    pub spatial_blend: f32,
    /// Played in the world, how near it is heard at its whole volume.
    pub min_distance: f32,
    /// Played in the world, how far its volume falls to what it ends at.
    pub max_distance: f32,
    /// Played in the world, how its volume falls between the two.
    pub rolloff: Rolloff,
    /// How many seconds into its clip it starts: what the inspector's waveform plays from.
    pub start: f32,
    /// The bus it plays on, by its identity: Master's, zero, to begin with; see [`bus`].
    pub bus: u64,
}

impl Default for PlayOptions {
    fn default() -> Self {
        Self {
            volume: 1.0,
            pitch: 1.0,
            pan: 0.0,
            looped: false,
            fade_in: 0.0,
            spatial_blend: 1.0,
            min_distance: 1.0,
            max_distance: 500.0,
            rolloff: Rolloff::Logarithmic,
            start: 0.0,
            bus: bus::MASTER,
        }
    }
}

/// Where a sound is played from.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Place {
    /// Nowhere: a 2D sound.
    Nowhere,
    /// At a point in the world.
    At(Vec3),
    /// On an entity, following it.
    On(Entity),
}

impl Place {
    /// At a point, as its three numbers.
    pub fn at(position: [f32; 3]) -> Self {
        Self::At(Vec3::from_array(position))
    }

    /// On the entity `bits` packs.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn on(bits: u64) -> AbyssResult<Self> {
        crate::world::entity_of(bits).map(Self::On)
    }
}

/// Which clip a sound plays.
#[derive(Debug, Clone)]
pub enum ClipRef {
    /// A clip loaded already, by its handle.
    Handle(Handle<AudioClip>),
    /// A clip by its path, loaded if it is not.
    Path(String),
    /// A clip by its file's identity, as an [`AudioSource`] names it, loaded if it is not.
    File([u8; 16]),
}

/// Where the clip a sound plays is, as far as is known.
#[cfg(feature = "audio")]
enum Found {
    /// Asked for, and known as this asset, which is there once it has landed.
    Asked(AssetId<AudioClip>),
    /// Not known yet.
    Waiting,
    /// Named by an identity no file has.
    Gone,
}

/// A source of sound on an entity: the clip it plays from where the entity is, how, and when, as
/// an Audio Source says it. See the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct AudioSource {
    /// The clip it plays, by its file's identity: its first eight bytes and its last, as C#'s
    /// `PrefabRef` holds one. Both zero for none.
    #[reflect(@AssetRef("audio"))]
    #[reflect(@Tooltip("The sound clip it plays."))]
    pub clip: [u64; 2],
    /// The bus it plays on, by its identity: Master's, zero, to begin with; see [`bus`].
    #[reflect(@AudioBusRef)]
    #[reflect(@Tooltip("The bus of the mix it plays on."))]
    pub output: u64,
    /// Whether it plays silently, going on where it is all the same.
    #[reflect(@Tooltip("Plays silently, going on all the same."))]
    pub mute: bool,
    /// Whether it plays as play starts, or as it is spawned while the game plays.
    #[reflect(@Tooltip("Plays as play starts, or as it is spawned while the game plays."))]
    pub play_on_awake: bool,
    /// Whether it plays again from the start each time it ends, until it is stopped.
    #[reflect(@Tooltip("Plays again from the start each time it ends, until it is stopped."))]
    pub looping: bool,
    /// How loud, from zero, silent, to one, the clip as it is.
    #[reflect(@Range(0.0, 1.0))]
    pub volume: f32,
    /// How fast, and so how high: one is the clip as it is.
    #[reflect(@Range(0.05, 3.0))]
    pub pitch: f32,
    /// Where between the speakers, from -1, the left, to 1, the right.
    #[reflect(@Range(-1.0, 1.0))]
    pub stereo_pan: f32,
    /// How much of a 3D sound it is: zero heard as a 2D sound is, the same wherever the listener
    /// is, and one panned and fallen off by where it is.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("0 is a 2D sound, heard the same anywhere; 1 pans and falls off with distance."))]
    pub spatial_blend: f32,
    /// How its volume falls between its minimum and maximum distances.
    pub volume_rolloff: Rolloff,
    /// How near it is heard at its whole volume.
    #[reflect(@Tooltip("Within this distance it is heard at its whole volume."))]
    pub min_distance: f32,
    /// How far its volume falls to what it ends at.
    #[reflect(@Tooltip("Past this distance it falls off no further."))]
    pub max_distance: f32,
    /// The Video Player it plays along with, by its entity's bits; 0 for none, as it plays by
    /// itself. Along with one, it starts, holds, seeks and stops with the video, its clip heard
    /// from where the video is, less [`video_start`](Self::video_start); see `crate::video`.
    #[reflect(@EntitySlot)]
    #[reflect(@Tooltip("The Video Player it plays along with: it starts, pauses, seeks and stops with the video. Drag it here from the Hierarchy."))]
    pub video: u64,
    /// Where in the video it plays along with its clip starts, in seconds.
    #[reflect(@Tooltip("Where in the video its clip starts, in seconds."))]
    pub video_start: f32,
}

impl Default for AudioSource {
    /// A new source's: no clip, playing on awake, once, whole, at its pitch, centered, a 2D sound,
    /// falling off logarithmically from 1 to 500 if it is made 3D.
    fn default() -> Self {
        Self {
            clip: [0; 2],
            output: bus::MASTER,
            mute: false,
            play_on_awake: true,
            looping: false,
            volume: 1.0,
            pitch: 1.0,
            stereo_pan: 0.0,
            spatial_blend: 0.0,
            volume_rolloff: Rolloff::Logarithmic,
            min_distance: 1.0,
            max_distance: 500.0,
            video: 0,
            video_start: 0.0,
        }
    }
}

/// How a source plays what it plays: its volume, zero where it is muted, and the rest of it.
pub fn options_of(source: &AudioSource) -> PlayOptions {
    PlayOptions {
        volume: if source.mute { 0.0 } else { source.volume },
        pitch: source.pitch,
        pan: source.stereo_pan,
        looped: source.looping,
        fade_in: 0.0,
        spatial_blend: source.spatial_blend,
        min_distance: source.min_distance,
        max_distance: source.max_distance,
        rolloff: source.volume_rolloff,
        start: 0.0,
        bus: source.output,
    }
}

/// A file's identity as the engine keeps it, from the two numbers a field naming it holds: C#'s
/// layout of a `Guid`, its first three parts little-endian, the way round its text has them.
pub fn file_of(clip: [u64; 2]) -> [u8; 16] {
    let mut held = [0; 16];
    held[..8].copy_from_slice(&clip[0].to_le_bytes());
    held[8..].copy_from_slice(&clip[1].to_le_bytes());
    let mut file = held;
    file[..4].copy_from_slice(&[held[3], held[2], held[1], held[0]]);
    file[4..6].copy_from_slice(&[held[5], held[4]]);
    file[6..8].copy_from_slice(&[held[7], held[6]]);
    file
}

/// How far along a sound is, as a game asks.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum SoundState {
    /// Over, stopped, or never asked for.
    #[default]
    Stopped = 0,
    /// Asked for, and waiting for its clip to land.
    Waiting = 1,
    /// Playing, or coming up from a pause.
    Playing = 2,
    /// Paused, or going quiet to be.
    Paused = 3,
}

/// What a sound already asked for is asked to do.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Control {
    /// Stop, fading out over so many seconds.
    Stop(f32),
    /// Pause, fading out over so many seconds.
    Pause(f32),
    /// Resume, fading in over so many seconds.
    Resume(f32),
    /// Be this loud, from zero to one, getting there over so many seconds.
    Volume(f32, f32),
    /// Be this fast and high, getting there over so many seconds.
    Pitch(f32, f32),
    /// Loop from now on, or end where its clip does.
    Loop(bool),
}

#[derive(Debug, Clone)]
#[cfg_attr(
    not(feature = "audio"),
    allow(dead_code, reason = "what is asked is let go of unread in a game built without sound")
)]
enum Request {
    Play {
        sound: Sound,
        clip: ClipRef,
        place: Place,
        options: PlayOptions,
    },
    /// A video's sound, which its Video Player made and keeps the clock of; see `crate::video`.
    #[cfg(all(feature = "audio", feature = "video"))]
    PlayVideo {
        sound: Sound,
        data: crate::video::VideoSoundCell,
        place: Place,
        options: PlayOptions,
    },
    Control {
        sound: Sound,
        control: Control,
    },
    PlaySource {
        sound: Sound,
        entity: Entity,
    },
    Bus {
        bus: u64,
        change: bus::BusChange,
    },
}

/// What has been asked of sound since the engine last played what was asked, and what each sound
/// asked for is doing, for a game to ask. Shared between threads: C# asks from its systems, Rust
/// from its, and the engine plays what was asked once a frame.
#[derive(Resource, Default)]
pub struct AudioRequests {
    inner: Mutex<Requested>,
}

#[derive(Default)]
struct Requested {
    next: u64,
    asked: Vec<Request>,
    states: HashMap<Sound, SoundState>,
    /// How many seconds into its clip each sound watched is, as the last frame left it: those played
    /// along with a video, kept in step with it (`crate::video`).
    watched: HashMap<Sound, f64>,
    /// Each clip loaded, by its path, for a sound asked for by its path.
    by_path: HashMap<String, AssetId<AudioClip>>,
    /// Paths asked for that are not loaded yet, for the world to load.
    unloaded: HashSet<String>,
    /// Each clip loaded, by its file's identity, for a source naming it.
    by_file: HashMap<[u8; 16], AssetId<AudioClip>>,
    /// Identities asked for that are not loaded yet, for the world to find and load.
    wanted: HashSet<[u8; 16]>,
    /// Identities no file has.
    unknown: HashSet<[u8; 16]>,
    /// The sound each source plays, or played last.
    sources: HashMap<Entity, Sound>,
    /// Whether every sound is muted.
    muted: bool,
    /// The project's mix, as it was last said, which a bus is named in.
    mix: bus::BusLayout,
    /// The mix to play from the next frame, once it is said.
    new_mix: Option<bus::BusLayout>,
}

impl AudioRequests {
    fn lock(&self) -> MutexGuard<'_, Requested> {
        self.inner.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// Asks for `clip` to be played from `place`, and says the sound it will be.
    pub fn play(&self, clip: ClipRef, place: Place, options: PlayOptions) -> Sound {
        let mut requested = self.lock();
        requested.next += 1;
        let sound = Sound(requested.next);
        if let ClipRef::Path(path) = &clip
            && !requested.by_path.contains_key(path)
        {
            requested.unloaded.insert(path.clone());
        }
        requested.states.insert(sound, SoundState::Waiting);
        requested.asked.push(Request::Play { sound, clip, place, options });
        sound
    }

    /// Asks for a video's sound, `data`, to be played from `place`, and says the sound it will be:
    /// controlled as any other sound is, its clock kept by the Video Player that made it.
    #[cfg(all(feature = "audio", feature = "video"))]
    pub(crate) fn play_video(
        &self,
        data: crate::video::VideoSoundData,
        place: Place,
        options: PlayOptions,
    ) -> Sound {
        let mut requested = self.lock();
        requested.next += 1;
        let sound = Sound(requested.next);
        requested.states.insert(sound, SoundState::Waiting);
        requested.asked.push(Request::PlayVideo {
            sound,
            data: crate::video::VideoSoundCell::new(data),
            place,
            options,
        });
        sound
    }

    /// Asks for the source on `entity` to play, what it was playing stopped, and says the sound it
    /// will be: as its Play On Awake plays it, or a game's code asks it to.
    pub fn play_source(&self, entity: Entity) -> Sound {
        let mut requested = self.lock();
        requested.next += 1;
        let sound = Sound(requested.next);
        requested.states.insert(sound, SoundState::Waiting);
        requested.asked.push(Request::PlaySource { sound, entity });
        sound
    }

    /// The sound the source on `entity` plays, or played last; none for one that has played none.
    pub fn sound_of(&self, entity: Entity) -> Sound {
        self.lock().sources.get(&entity).copied().unwrap_or_default()
    }

    /// Plays the project's mix `layout` from the next frame; see [`bus`].
    pub fn use_mix(&self, layout: bus::BusLayout) {
        let mut requested = self.lock();
        requested.mix = layout.clone();
        requested.new_mix = Some(layout);
    }

    /// The bus called `name` in the project's mix, if there is one.
    pub fn bus_named(&self, name: &str) -> Option<u64> {
        self.lock().mix.named(name)
    }

    /// Asks a bus to change, until play ends.
    pub fn change_bus(&self, bus: u64, change: bus::BusChange) {
        self.lock().asked.push(Request::Bus { bus, change });
    }

    /// The mix said since the last frame, taken.
    #[cfg(feature = "audio")]
    fn take_mix(&self) -> Option<bus::BusLayout> {
        self.lock().new_mix.take()
    }

    /// Mutes every sound, or lifts the mute.
    pub fn set_muted(&self, muted: bool) {
        self.lock().muted = muted;
    }

    /// Whether every sound is muted.
    pub fn muted(&self) -> bool {
        self.lock().muted
    }

    /// Says the clip whose file is `file` is loaded as `id`, for a source naming it.
    pub(crate) fn loaded_file(&self, file: [u8; 16], id: AssetId<AudioClip>) {
        let mut requested = self.lock();
        requested.wanted.remove(&file);
        requested.by_file.insert(file, id);
    }

    /// Says no file is `file`, so a sound of it gives up.
    pub(crate) fn unknown_file(&self, file: [u8; 16]) {
        let mut requested = self.lock();
        requested.wanted.remove(&file);
        requested.unknown.insert(file);
    }

    /// The identities sounds were asked for by that are not loaded yet, taken: for the world to
    /// find and load.
    pub(crate) fn take_wanted(&self) -> Vec<[u8; 16]> {
        self.lock().wanted.drain().collect()
    }

    /// Asks a sound to stop, pause, resume or change. A sound that is over is asked nothing.
    pub fn control(&self, sound: Sound, control: Control) {
        let mut requested = self.lock();
        if requested.states.contains_key(&sound) {
            requested.asked.push(Request::Control { sound, control });
        }
    }

    /// Watches `sound`: how many seconds into its clip it is is kept each frame, for
    /// [`position`](Self::position), until it is over.
    #[cfg(all(feature = "audio", feature = "video"))]
    pub(crate) fn watch(&self, sound: Sound) {
        self.lock().watched.insert(sound, 0.0);
    }

    /// How many seconds into its clip a sound [`watch`](Self::watch)ed is, as the last frame left it;
    /// none for one not watched, or over.
    #[cfg(all(feature = "audio", feature = "video"))]
    pub(crate) fn position(&self, sound: Sound) -> Option<f64> {
        self.lock().watched.get(&sound).copied()
    }

    /// Keeps where each watched sound is, as `heard` says; one it says nothing of - over, or not
    /// played yet - waits while it is waiting and is let go of otherwise.
    #[cfg_attr(not(feature = "audio"), allow(dead_code, reason = "no sound plays"))]
    fn keep_watched(&self, heard: impl Fn(Sound) -> Option<f64>) {
        let mut requested = self.lock();
        let Requested { watched, states, .. } = &mut *requested;
        watched.retain(|&sound, at| match heard(sound) {
            Some(now) => {
                *at = now;
                true
            }
            None => states.get(&sound) == Some(&SoundState::Waiting),
        });
    }

    /// How far along a sound is.
    pub fn state(&self, sound: Sound) -> SoundState {
        self.lock().states.get(&sound).copied().unwrap_or_default()
    }

    /// Says the clip at `path` is loaded as `id`, for a sound asked for by its path.
    pub(crate) fn loaded(&self, path: &str, id: AssetId<AudioClip>) {
        let mut requested = self.lock();
        requested.unloaded.remove(path);
        requested.by_path.insert(path.to_owned(), id);
    }

    /// Says the clip at `path` has gone, so a sound asked for by its path loads it again.
    pub(crate) fn unload(&self, path: &str) {
        self.lock().by_path.remove(path);
    }

    /// Loads the clip at `path` now, so a sound of it asked for by its path later starts at once.
    pub fn preload(&self, path: &str) {
        let mut requested = self.lock();
        if !requested.by_path.contains_key(path) {
            requested.unloaded.insert(path.to_owned());
        }
    }

    /// The paths sounds were asked for by that are not loaded yet, taken: for the world to load.
    pub(crate) fn take_unloaded(&self) -> Vec<String> {
        self.lock().unloaded.drain().collect()
    }

    fn take(&self) -> Vec<Request> {
        std::mem::take(&mut self.lock().asked)
    }

    /// What sounds already asked for were asked to do since, taken with all else asked: for the
    /// engine's own tests of what asks.
    #[cfg(test)]
    pub(crate) fn take_controls(&self) -> Vec<(Sound, Control)> {
        self.take()
            .into_iter()
            .filter_map(|request| match request {
                Request::Control { sound, control } => Some((sound, control)),
                _ => None,
            })
            .collect()
    }

    #[cfg(feature = "audio")]
    fn put_back(&self, waiting: Vec<Request>) {
        let mut requested = self.lock();
        let later = std::mem::take(&mut requested.asked);
        requested.asked = waiting;
        requested.asked.extend(later);
    }

    fn set(&self, sound: Sound, state: SoundState) {
        let mut requested = self.lock();
        if state == SoundState::Stopped {
            requested.states.remove(&sound);
        } else {
            requested.states.insert(sound, state);
        }
    }

    /// The clip a sound plays, where it is asked for; a path or an identity that is not is asked
    /// for again.
    #[cfg(feature = "audio")]
    fn clip(&self, clip: &ClipRef) -> Found {
        match clip {
            ClipRef::Handle(handle) => Found::Asked(handle.id()),
            ClipRef::Path(path) => {
                let mut requested = self.lock();
                match requested.by_path.get(path).copied() {
                    Some(id) => Found::Asked(id),
                    None => {
                        requested.unloaded.insert(path.clone());
                        Found::Waiting
                    }
                }
            }
            ClipRef::File(file) => {
                let mut requested = self.lock();
                if requested.unknown.contains(file) {
                    return Found::Gone;
                }
                match requested.by_file.get(file).copied() {
                    Some(id) => Found::Asked(id),
                    None => {
                        requested.wanted.insert(*file);
                        Found::Waiting
                    }
                }
            }
        }
    }

    /// Says the source on `entity` plays `sound` now.
    #[cfg(feature = "audio")]
    fn set_source(&self, entity: Entity, sound: Sound) {
        self.lock().sources.insert(entity, sound);
    }

    /// Forgets every sound asked for and every clip asked for by its path: play stopped.
    #[cfg(feature = "audio")]
    fn forget(&self) {
        let mut requested = self.lock();
        requested.asked.clear();
        requested.states.clear();
        requested.by_path.clear();
        requested.unloaded.clear();
        requested.by_file.clear();
        requested.wanted.clear();
        requested.unknown.clear();
        requested.sources.clear();
    }
}

/// The entity sound is heard from: the first with one, and where none has, the game's first
/// camera. A marker, saved in a scene by its name.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct AudioListener;

/// Where sound goes: the platform's output, or Kira's mock backend, which plays nothing.
#[cfg(feature = "audio")]
enum Output {
    Device(Box<AudioManager<DeviceBackend>>),
    Silent(Box<AudioManager<MockBackend>>),
}

/// How many frames a pass of Kira's renderer makes; Kira's default.
#[cfg(feature = "audio")]
const BUFFER_FRAMES: usize = 128;

/// The rate the mock backend plays at.
#[cfg(feature = "audio")]
const SILENT_RATE: u32 = 48_000;

#[cfg(feature = "audio")]
macro_rules! with_manager {
    ($output:expr, $manager:ident => $body:expr) => {
        match $output {
            Output::Device($manager) => $body,
            Output::Silent($manager) => $body,
        }
    };
}

/// A sound playing, or paused.
#[cfg(feature = "audio")]
struct Playing {
    handle: Played,
    place: Place,
    /// The track a sound in the world plays on, which pans it and which its rolloff turns down.
    track: Option<SpatialTrackHandle>,
    options: PlayOptions,
    /// Whether the game paused it, rather than its play's being paused.
    paused: bool,
    /// Whether a time scale of zero holds it: it follows the time scale, and the game's time
    /// stands still.
    held_by_time: bool,
    /// The share of it its track lets through: one for a 2D sound, and for a 3D one what its
    /// rolloff and spatial blend made it at the last frame.
    gain: f32,
}

#[cfg(feature = "audio")]
enum Played {
    Decoded(StaticSoundHandle),
    #[cfg(not(target_arch = "wasm32"))]
    Streamed(StreamingSoundHandle<FromFileError>),
    /// A video's sound, which its player seeks and loops itself.
    #[cfg(feature = "video")]
    Video(crate::video::VideoControl),
}

#[cfg(feature = "audio")]
impl Played {
    fn state(&self) -> PlaybackState {
        match self {
            Self::Decoded(handle) => handle.state(),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.state(),
            #[cfg(feature = "video")]
            Self::Video(control) => {
                if control.is_stopped() {
                    PlaybackState::Stopped
                } else if control.is_paused() {
                    PlaybackState::Paused
                } else {
                    PlaybackState::Playing
                }
            }
        }
    }

    fn stop(&mut self, tween: Tween) {
        match self {
            Self::Decoded(handle) => handle.stop(tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.stop(tween),
            #[cfg(feature = "video")]
            Self::Video(control) => control.stop(),
        }
    }

    fn pause(&mut self, tween: Tween) {
        match self {
            Self::Decoded(handle) => handle.pause(tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.pause(tween),
            #[cfg(feature = "video")]
            Self::Video(control) => control.pause(),
        }
    }

    fn resume(&mut self, tween: Tween) {
        match self {
            Self::Decoded(handle) => handle.resume(tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.resume(tween),
            #[cfg(feature = "video")]
            Self::Video(control) => control.resume(),
        }
    }

    fn set_volume(&mut self, volume: f32, tween: Tween) {
        match self {
            Self::Decoded(handle) => handle.set_volume(decibels(volume), tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.set_volume(decibels(volume), tween),
            #[cfg(feature = "video")]
            Self::Video(control) => control.set_volume(volume),
        }
    }

    fn set_rate(&mut self, rate: PlaybackRate, tween: Tween) {
        match self {
            Self::Decoded(handle) => handle.set_playback_rate(rate, tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.set_playback_rate(rate, tween),
            #[cfg(feature = "video")]
            Self::Video(control) => control.set_rate(rate.0),
        }
    }

    fn set_pan(&mut self, pan: f32, tween: Tween) {
        let pan = Panning(pan.clamp(-1.0, 1.0));
        match self {
            Self::Decoded(handle) => handle.set_panning(pan, tween),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.set_panning(pan, tween),
            // A video's tracks are heard as they were made.
            #[cfg(feature = "video")]
            Self::Video(_) => {}
        }
    }

    /// How many seconds into its clip it is.
    fn position(&self) -> f64 {
        match self {
            Self::Decoded(handle) => handle.position(),
            #[cfg(not(target_arch = "wasm32"))]
            Self::Streamed(handle) => handle.position(),
            // Its player keeps its time.
            #[cfg(feature = "video")]
            Self::Video(_) => 0.0,
        }
    }

    fn set_looping(&mut self, looping: bool) {
        match (self, looping) {
            (Self::Decoded(handle), true) => handle.set_loop_region(..),
            (Self::Decoded(handle), false) => handle.set_loop_region(None),
            #[cfg(not(target_arch = "wasm32"))]
            (Self::Streamed(handle), true) => handle.set_loop_region(..),
            #[cfg(not(target_arch = "wasm32"))]
            (Self::Streamed(handle), false) => handle.set_loop_region(None),
            // Its player loops it, and its sound with it.
            #[cfg(feature = "video")]
            (Self::Video(_), _) => {}
        }
    }
}

/// A volume from zero to one as decibels, zero silence.
#[cfg(feature = "audio")]
pub fn decibels(volume: f32) -> Decibels {
    if volume <= 0.0 {
        Decibels::SILENCE
    } else {
        Decibels((20.0 * volume.log10()).max(Decibels::SILENCE.0))
    }
}

/// A tween over so many seconds, straight; none for zero or less.
/// The rate a sound of `pitch` plays at, at a time scale of `scale`: never quite zero, which a
/// sound held by its time scale is instead.
#[cfg(feature = "audio")]
fn rate(pitch: f32, scale: f64) -> PlaybackRate {
    PlaybackRate((f64::from(pitch) * scale).max(0.01))
}

#[cfg(feature = "audio")]
fn over(seconds: f32) -> Tween {
    Tween { duration: Duration::from_secs_f32(seconds.max(0.0)), ..Tween::default() }
}

/// The engine's sound: its output, the track a game's sounds play on, the listener, and every sound
/// playing. Kept on the engine's thread.
#[cfg(feature = "audio")]
pub struct AudioOutput {
    output: Output,
    /// The game's track, under which its mix plays, which Mute Audio turns down.
    game: TrackHandle,
    /// The game's buses; see [`bus`].
    mix: bus::Mix,
    listener: ListenerHandle,
    sounds: HashMap<Sound, Playing>,
    mode: Option<GameMode>,
    /// The sources whose Play On Awake has been answered since play started.
    awake: HashSet<Entity>,
    /// Whether the game's sounds are muted now.
    muted: bool,
    /// Where the listener was at the last frame.
    heard_from: Vec3,
    /// The game's time scale the sounds that follow it were last given.
    time_scale: f64,
    /// What a video being recorded hears of the game; see [`tap`].
    #[cfg(feature = "video")]
    tap: tap::Tap,
    /// Whether the engine makes the sound itself, a pass at a time, for a video at a steady rate.
    #[cfg(feature = "editor")]
    stepped: bool,
}

#[cfg(feature = "audio")]
impl AudioOutput {
    /// Opens the platform's output where `device`, and the mock backend otherwise or where there is
    /// none, saying why in the log.
    pub(crate) fn open(device: bool) -> AbyssResult<Self> {
        let capacities = Capacities { sub_track_capacity: 512, ..Capacities::default() };
        let mut output = if device {
            let settings =
                AudioManagerSettings::<DeviceBackend> { capacities, ..Default::default() };
            match AudioManager::<DeviceBackend>::new(settings) {
                Ok(manager) => Output::Device(Box::new(manager)),
                Err(error) => {
                    bevy_log::warn!(
                        "No sound is heard: the platform's output could not be opened ({error})"
                    );
                    Self::silent(capacities)?
                }
            }
        } else {
            Self::silent(capacities)?
        };

        let failed = |what: &str| AbyssError::InvalidAudio(format!("Kira had no room for {what}"));
        #[cfg_attr(not(feature = "video"), allow(unused_mut))]
        let mut track = TrackBuilder::new().sub_track_capacity(512).sound_capacity(512);
        #[cfg(feature = "video")]
        let tap = track.add_effect(tap::TapBuilder::new());
        let mut game = with_manager!(&mut output, manager => manager.add_sub_track(track))
            .map_err(|_| failed("the game's track"))?;
        let listener = with_manager!(&mut output, manager => manager
        .add_listener(mint::Vector3 { x: 0.0, y: 0.0, z: 0.0 }, mint::Quaternion {
            v: mint::Vector3 { x: 0.0, y: 0.0, z: 0.0 },
            s: 1.0,
        }))
        .map_err(|_| failed("the listener"))?;

        Ok(Self {
            output,
            mix: bus::Mix::new(&mut game, bus::BusLayout::default())?,
            game,
            listener,
            sounds: HashMap::new(),
            mode: None,
            heard_from: Vec3::ZERO,
            awake: HashSet::new(),
            muted: false,
            time_scale: 1.0,
            #[cfg(feature = "video")]
            tap,
            #[cfg(feature = "editor")]
            stepped: false,
        })
    }

    fn silent(capacities: Capacities) -> AbyssResult<Output> {
        let settings = AudioManagerSettings::<MockBackend> {
            capacities,
            backend_settings: MockBackendSettings { sample_rate: SILENT_RATE },
            ..Default::default()
        };
        let mut manager = AudioManager::<MockBackend>::new(settings)
            .map_err(|()| AbyssError::InvalidAudio("Kira's mock backend would not start".into()))?;
        manager.backend_mut().on_start_processing();
        Ok(Output::Silent(Box::new(manager)))
    }

    /// Whether what it plays is heard: whether it plays to the platform's output.
    pub fn heard(&self) -> bool {
        matches!(self.output, Output::Device(_))
    }

    /// Moves the mock backend on by `seconds`, a pass at least: what the platform's output does by
    /// itself. Nothing where the output is the platform's, nor while a video steps the sound
    /// ([`AudioOutput::set_stepped`]).
    pub fn advance(&mut self, seconds: f64) {
        #[cfg(feature = "editor")]
        if self.stepped {
            return;
        }
        if let Output::Silent(manager) = &mut self.output {
            let passes = (seconds * f64::from(SILENT_RATE) / BUFFER_FRAMES as f64).ceil();
            #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
            let passes = (passes as usize).clamp(1, 1024);
            for _ in 0..passes {
                manager.backend_mut().on_start_processing();
                manager.backend_mut().process();
            }
        }
    }

    /// How many sounds are playing or paused.
    pub fn playing(&self) -> usize {
        self.sounds.len()
    }

    /// Starts copying the game's sound for a video being recorded, from nothing, or stops; see
    /// [`tap`].
    #[cfg(feature = "video")]
    pub fn listen(&mut self, on: bool) {
        self.tap.listen(on);
    }

    /// Adds the game's sound copied since this was last asked to `out`, two channels a frame, and
    /// says how many frames it added; see [`tap`].
    #[cfg(feature = "video")]
    pub fn take_heard(&mut self, out: &mut Vec<[f32; 2]>) -> usize {
        self.tap.take(out)
    }

    /// The rate the game's sound is made at, in frames a second: the editor's output's, and
    /// Kira's as it told the tap where a game plays through Kira's own.
    #[cfg(feature = "video")]
    pub fn rate(&mut self) -> u32 {
        match &mut self.output {
            #[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
            Output::Device(manager) => manager.backend_mut().rate(),
            #[cfg(not(all(feature = "editor", not(target_arch = "wasm32"))))]
            Output::Device(_) => self.tap.rate().unwrap_or(SILENT_RATE),
            Output::Silent(_) => SILENT_RATE,
        }
    }

    /// Has the engine make the sound itself, a pass at a time ([`AudioOutput::step`]), the
    /// platform's output playing what it makes a little behind where `heard`, and silence where
    /// not; or the platform's output make it again. What a video recorded at a steady rate does, so
    /// its sound keeps the game's pace whatever the frames take.
    #[cfg(feature = "editor")]
    pub fn set_stepped(&mut self, stepped: bool, heard: bool) {
        self.stepped = stepped;
        #[cfg(not(target_arch = "wasm32"))]
        if let Output::Device(manager) = &mut self.output {
            manager.backend_mut().set_stepped(stepped, heard);
        }
        #[cfg(target_arch = "wasm32")]
        let _ = heard;
    }

    /// Makes the next pass of sound, [`BUFFER_FRAMES`] frames, as the platform's output would:
    /// what the tap hears of it, a video keeps. Says how many frames.
    #[cfg(feature = "editor")]
    pub fn step(&mut self) -> usize {
        match &mut self.output {
            #[cfg(not(target_arch = "wasm32"))]
            Output::Device(manager) => {
                let mut pass = [0.0; BUFFER_FRAMES * 2];
                manager.backend_mut().render(&mut pass);
            }
            #[cfg(target_arch = "wasm32")]
            Output::Device(_) => {}
            Output::Silent(manager) => {
                manager.backend_mut().on_start_processing();
                manager.backend_mut().process();
            }
        }
        BUFFER_FRAMES
    }

    /// The volume a 3D sound's track is at, from zero to one, as the rolloff left it last; none
    /// for a 2D sound or one not playing.
    pub fn track_volume(&self, sound: Sound) -> Option<f32> {
        let playing = self.sounds.get(&sound)?;
        playing.track.as_ref()?;
        Some(playing.gain)
    }

    /// Each bus's loudest sample of each channel since this was last asked, as it leaves its fader:
    /// what the editor's meters show.
    pub fn levels(&self) -> Vec<(u64, [f32; 2])> {
        self.mix.levels()
    }

    /// The mix as it plays now: the project's, with what the game's code changed.
    pub fn mix(&self) -> &bus::BusLayout {
        self.mix.live()
    }

    /// How many seconds into its clip a sound playing or paused is; none for one that is not.
    pub fn position(&self, sound: Sound) -> Option<f64> {
        self.sounds.get(&sound).map(|playing| playing.handle.position())
    }

    fn listener_id(&self) -> ListenerId {
        self.listener.id()
    }

    fn start(
        &mut self,
        sound: Sound,
        clip: &AudioClip,
        place: Place,
        options: PlayOptions,
        at: Option<Vec3>,
    ) -> bool {
        let volume = decibels(options.volume);
        let timed = self.time_of(options.bus);
        let rate = rate(options.pitch, timed);
        let pan = Panning(options.pan.clamp(-1.0, 1.0));
        let fade = (options.fade_in > 0.0).then(|| over(options.fade_in));
        let start = f64::from(options.start.max(0.0));
        let Some((mut track, gain)) = self.track_for(place, &options, at) else {
            return false;
        };

        let played = match &clip.data {
            ClipData::Decoded(data) => {
                let mut data = data
                    .volume(volume)
                    .playback_rate(rate)
                    .panning(pan)
                    .fade_in_tween(fade)
                    .start_position(start);
                if options.looped {
                    data = data.loop_region(..);
                }
                let played = match &mut track {
                    Some(track) => track.play(data),
                    None => self.mix.track(options.bus).play(data),
                };
                played.map(Played::Decoded).map_err(|error| format!("{error}"))
            }
            ClipData::Missing => return false,
            #[cfg(not(target_arch = "wasm32"))]
            streamed => {
                let data = match streamed {
                    ClipData::Encoded(bytes) => {
                        StreamingSoundData::from_cursor(Cursor::new(bytes.clone()))
                    }
                    ClipData::File(path) => StreamingSoundData::from_file(path),
                    ClipData::Packed(window) => {
                        StreamingSoundData::from_media_source(window.from_start())
                    }
                    ClipData::Decoded(_) | ClipData::Missing => unreachable!("matched above"),
                };
                let data = match data {
                    Ok(data) => data,
                    Err(error) => {
                        bevy_log::warn!(
                            "A sound was not played: its clip could not be read ({error})"
                        );
                        return false;
                    }
                };
                let mut data = data
                    .volume(volume)
                    .playback_rate(rate)
                    .panning(pan)
                    .fade_in_tween(fade)
                    .start_position(start);
                if options.looped {
                    data = data.loop_region(..);
                }
                let played = match &mut track {
                    Some(track) => track.play(data),
                    None => self.mix.track(options.bus).play(data),
                };
                played.map(Played::Streamed).map_err(|error| format!("{error}"))
            }
        };

        match played {
            Ok(handle) => {
                self.keep(sound, handle, place, track, options, gain, timed);
                true
            }
            Err(error) => {
                bevy_log::warn!("A sound was not played: {error}");
                false
            }
        }
    }

    /// The track a sound played from `place` plays on, and how much of it the track lets through:
    /// none for one heard nowhere in the world, which plays on its bus as it is, and a spatial
    /// sub-track of its bus for one in it, at `at`. None where it cannot be played: on an entity
    /// with no place, or with Kira out of room for another track.
    fn track_for(
        &mut self,
        place: Place,
        options: &PlayOptions,
        at: Option<Vec3>,
    ) -> Option<(Option<SpatialTrackHandle>, f32)> {
        match (place, at) {
            (Place::Nowhere, _) => Some((None, 1.0)),
            (_, Some(at)) => {
                let gain = heard(options, self.heard_from.distance(at));
                let builder = SpatialTrackBuilder::new()
                    .volume(decibels(gain))
                    .persist_until_sounds_finish(true)
                    .attenuation_function(None)
                    .spatialization_strength(options.spatial_blend.clamp(0.0, 1.0));
                let listener = self.listener_id();
                match self.mix.track(options.bus).add_spatial_sub_track(
                    listener,
                    vector(at),
                    builder,
                ) {
                    Ok(track) => Some((Some(track), gain)),
                    Err(_) => {
                        bevy_log::warn!(
                            "A sound was not played: Kira had no room for another in the world"
                        );
                        None
                    }
                }
            }
            (_, None) => None,
        }
    }

    /// Keeps a sound that started, as `handle`; one started while the game's time stands still,
    /// at `timed` zero, held from its first sample.
    #[allow(clippy::too_many_arguments, reason = "what a playing sound is made of, once")]
    fn keep(
        &mut self,
        sound: Sound,
        mut handle: Played,
        place: Place,
        track: Option<SpatialTrackHandle>,
        options: PlayOptions,
        gain: f32,
        timed: f64,
    ) {
        let held_by_time = timed == 0.0;
        if held_by_time {
            handle.pause(over(0.0));
        }
        self.sounds.insert(
            sound,
            Playing { handle, place, track, options, paused: false, held_by_time, gain },
        );
    }

    /// Starts a video's sound, `data`, from `place` as `options` say, as [`start`](Self::start)
    /// starts a clip's: on its bus, or on a track of its own in the world.
    #[cfg(feature = "video")]
    fn start_video(
        &mut self,
        sound: Sound,
        data: crate::video::VideoSoundData,
        place: Place,
        options: PlayOptions,
        at: Option<Vec3>,
    ) -> bool {
        let timed = self.time_of(options.bus);
        let Some((mut track, gain)) = self.track_for(place, &options, at) else {
            return false;
        };
        let played = match &mut track {
            Some(track) => track.play(data),
            None => self.mix.track(options.bus).play(data),
        };
        match played {
            Ok(control) => {
                control.set_volume(options.volume);
                control.set_rate(rate(options.pitch, timed).0);
                self.keep(sound, Played::Video(control), place, track, options, gain, timed);
                true
            }
            Err(error) => {
                bevy_log::warn!("A video's sound was not played: {error}");
                false
            }
        }
    }

    /// Plays what was asked since the last frame and moves every sound on: stopped, paused and
    /// resumed with the game's play, muted or not, heard from `listener`, each source that plays
    /// on awake played and each changed changing what it plays, each sound in the world where it
    /// is now and as loud as its rolloff says, and those that are over let go of. Then the mock
    /// backend is moved on by `seconds`.
    #[allow(clippy::too_many_arguments)]
    pub(crate) fn frame(
        &mut self,
        requests: &AudioRequests,
        clips: &Assets<AudioClip>,
        mode: GameMode,
        listener: Option<(Vec3, Quat)>,
        place_of: &dyn Fn(Entity) -> Option<Vec3>,
        sources: &[(Entity, AudioSource, bool)],
        seconds: f64,
        time_scale: f64,
    ) {
        self.follow_play(requests, mode);
        self.follow_mute(requests);
        let mut remixed = false;
        if let Some(layout) = requests.take_mix() {
            match self.mix.use_layout(&mut self.game, layout) {
                // Its tracks made again, every sound has gone with them.
                Ok(true) => {
                    for (sound, mut playing) in self.sounds.drain() {
                        playing.handle.stop(over(0.0));
                        requests.set(sound, SoundState::Stopped);
                    }
                }
                // Which buses follow the time scale may have changed.
                Ok(false) => remixed = true,
                Err(why) => bevy_log::warn!("{why}"),
            }
        }
        self.follow_time(time_scale, remixed);

        if let Some((position, rotation)) = listener {
            self.heard_from = position;
            self.listener.set_position(vector(position), Tween::default());
            self.listener.set_orientation(quaternion(rotation), Tween::default());
        }

        let by_entity: HashMap<Entity, &AudioSource> =
            sources.iter().map(|(entity, source, _)| (*entity, source)).collect();
        self.awake.retain(|entity| by_entity.contains_key(entity));
        if mode == GameMode::Playing {
            for (entity, source, _) in sources {
                // One playing along with a video starts with it, not on its own.
                if source.play_on_awake
                    && source.video == 0
                    && self.awake.insert(*entity)
                    && source.clip != [0; 2]
                {
                    requests.play_source(*entity);
                }
            }
        }
        self.follow_sources(requests, sources);

        let mut waiting = Vec::new();
        let mut waiting_sounds = HashSet::new();
        let mut asked: std::collections::VecDeque<Request> = requests.take().into();
        while let Some(request) = asked.pop_front() {
            match request {
                Request::PlaySource { sound, entity } => match by_entity.get(&entity) {
                    Some(source) if source.clip != [0; 2] => {
                        // What it played before stopped, or, still waiting for its clip, given up.
                        let before = requests.sound_of(entity);
                        if before != sound && before != Sound(0) {
                            if let Some(playing) = self.sounds.get_mut(&before) {
                                playing.handle.stop(over(0.0));
                            }
                            requests.set(before, SoundState::Stopped);
                        }
                        requests.set_source(entity, sound);
                        asked.push_front(Request::Play {
                            sound,
                            clip: ClipRef::File(file_of(source.clip)),
                            place: Place::On(entity),
                            options: options_of(source),
                        });
                    }
                    _ => requests.set(sound, SoundState::Stopped),
                },
                // Stopped while it waited, by a source played again before its clip landed.
                Request::Play { sound, .. } if requests.state(sound) == SoundState::Stopped => {}
                Request::Play { sound, clip, place, options } => {
                    let landed = match requests.clip(&clip) {
                        Found::Asked(id) => clips.get(id),
                        Found::Waiting => None,
                        Found::Gone => {
                            requests.set(sound, SoundState::Stopped);
                            continue;
                        }
                    };
                    let Some(landed) = landed else {
                        waiting_sounds.insert(sound);
                        waiting.push(Request::Play { sound, clip, place, options });
                        continue;
                    };
                    let at = match place {
                        Place::Nowhere => None,
                        Place::At(at) => Some(at),
                        Place::On(entity) => place_of(entity),
                    };
                    let started =
                        !landed.is_missing() && self.start(sound, landed, place, options, at);
                    requests.set(
                        sound,
                        if started { SoundState::Playing } else { SoundState::Stopped },
                    );
                }
                #[cfg(feature = "video")]
                Request::PlayVideo { sound, .. }
                    if requests.state(sound) == SoundState::Stopped => {}
                #[cfg(feature = "video")]
                Request::PlayVideo { sound, data, place, options } => {
                    let at = match place {
                        Place::Nowhere => None,
                        Place::At(at) => Some(at),
                        Place::On(entity) => place_of(entity),
                    };
                    let started = data
                        .take()
                        .is_some_and(|data| self.start_video(sound, data, place, options, at));
                    requests.set(
                        sound,
                        if started { SoundState::Playing } else { SoundState::Stopped },
                    );
                }
                Request::Control { sound, control } if waiting_sounds.contains(&sound) => {
                    if matches!(control, Control::Stop(_)) {
                        waiting.retain(
                            |asked| !matches!(asked, Request::Play { sound: of, .. } if *of == sound),
                        );
                        waiting_sounds.remove(&sound);
                        requests.set(sound, SoundState::Stopped);
                    } else {
                        waiting.push(Request::Control { sound, control });
                    }
                }
                Request::Control { sound, control } => self.control(requests, sound, control),
                Request::Bus { bus, change } => self.mix.change(bus, change),
            }
        }
        requests.put_back(waiting);

        self.place_sounds(requests, place_of);

        let over: Vec<Sound> = self
            .sounds
            .iter()
            .filter(|(_, playing)| playing.handle.state() == PlaybackState::Stopped)
            .map(|(&sound, _)| sound)
            .collect();
        for sound in over {
            self.sounds.remove(&sound);
            requests.set(sound, SoundState::Stopped);
        }
        requests
            .keep_watched(|sound| self.sounds.get(&sound).map(|playing| playing.handle.position()));

        self.advance(seconds);
    }

    /// Mutes the game's track, or lifts the mute, as was last asked.
    fn follow_mute(&mut self, requests: &AudioRequests) {
        let muted = requests.muted();
        if muted != self.muted {
            self.muted = muted;
            let volume = if muted { Decibels::SILENCE } else { Decibels::IDENTITY };
            self.game.set_volume(volume, Tween::default());
        }
    }

    /// Has each source that changed play what it plays as it says now: its volume, zero where it
    /// is muted, its pitch, its pan, whether it loops and how much of a 3D sound it is; its rolloff
    /// and distances are read as the frame places it.
    fn follow_sources(
        &mut self,
        requests: &AudioRequests,
        sources: &[(Entity, AudioSource, bool)],
    ) {
        for (entity, source, changed) in sources {
            if !changed {
                continue;
            }
            let Some(playing) = self.sounds.get_mut(&requests.sound_of(*entity)) else {
                continue;
            };
            let options = options_of(source);
            if options == playing.options {
                continue;
            }
            playing.handle.set_volume(options.volume, Tween::default());
            let scale =
                if self.mix.follows_time_scale(options.bus) { self.time_scale } else { 1.0 };
            playing.handle.set_rate(rate(options.pitch, scale), Tween::default());
            playing.handle.set_pan(options.pan, Tween::default());
            if options.looped != playing.options.looped {
                playing.handle.set_looping(options.looped);
            }
            if let Some(track) = playing.track.as_mut() {
                track.set_spatialization_strength(
                    options.spatial_blend.clamp(0.0, 1.0),
                    Tween::default(),
                );
            }
            playing.options = options;
        }
    }

    /// The time scale a sound on bus `id` plays at: the game's, where the bus or one it sends to
    /// follows it, and 1 otherwise.
    fn time_of(&self, id: u64) -> f64 {
        if self.mix.follows_time_scale(id) { self.time_scale } else { 1.0 }
    }

    /// Gives every sound that follows the game's time scale the scale it is now, where it changed
    /// or which buses follow it may have: its pitch times the scale, and at zero held, as a sound
    /// played at no speed is not silent but one sample said for ever; let go again as it runs.
    fn follow_time(&mut self, scale: f64, remixed: bool) {
        let scale = if scale.is_finite() { scale.max(0.0) } else { 1.0 };
        if scale == self.time_scale && !remixed {
            return;
        }
        self.time_scale = scale;

        let held = self.mode == Some(GameMode::Paused);
        let mix = &self.mix;
        for playing in self.sounds.values_mut() {
            let timed = if mix.follows_time_scale(playing.options.bus) { scale } else { 1.0 };
            if timed == 0.0 {
                if !playing.held_by_time {
                    playing.held_by_time = true;
                    if !playing.paused && !held {
                        playing.handle.pause(over(0.0));
                    }
                }
                continue;
            }

            playing.handle.set_rate(rate(playing.options.pitch, timed), Tween::default());
            if playing.held_by_time {
                playing.held_by_time = false;
                if !playing.paused && !held {
                    playing.handle.resume(over(0.0));
                }
            }
        }
    }

    /// Stops every sound when the game's play stops, pauses them as it is paused, and resumes them
    /// as it plays again, but for those the game paused itself.
    fn follow_play(&mut self, requests: &AudioRequests, mode: GameMode) {
        let was = self.mode.replace(mode);
        match (was, mode) {
            (Some(GameMode::Playing | GameMode::Paused), GameMode::Editing) => {
                for playing in self.sounds.values_mut() {
                    playing.handle.stop(over(0.0));
                }
                self.sounds.clear();
                self.awake.clear();
                self.mix.reset();
                requests.forget();
            }
            (Some(GameMode::Playing), GameMode::Paused) => {
                for playing in self.sounds.values_mut().filter(|playing| !playing.paused) {
                    playing.handle.pause(over(0.0));
                }
            }
            (Some(GameMode::Paused), GameMode::Playing) => {
                for playing in self
                    .sounds
                    .values_mut()
                    .filter(|playing| !playing.paused && !playing.held_by_time)
                {
                    playing.handle.resume(over(0.0));
                }
            }
            _ => {}
        }
    }

    fn control(&mut self, requests: &AudioRequests, sound: Sound, control: Control) {
        let held = self.mode == Some(GameMode::Paused);
        let scale =
            self.sounds.get(&sound).map_or(1.0, |playing| self.time_of(playing.options.bus));
        let Some(playing) = self.sounds.get_mut(&sound) else {
            return;
        };
        match control {
            Control::Stop(fade) => {
                playing.handle.stop(over(fade));
                requests.set(sound, SoundState::Stopped);
            }
            Control::Pause(fade) => {
                playing.paused = true;
                playing.handle.pause(over(fade));
                requests.set(sound, SoundState::Paused);
            }
            Control::Resume(fade) => {
                playing.paused = false;
                if !held && !playing.held_by_time {
                    playing.handle.resume(over(fade));
                }
                requests.set(sound, SoundState::Playing);
            }
            Control::Volume(volume, fade) => {
                playing.options.volume = volume;
                playing.handle.set_volume(volume, over(fade));
            }
            Control::Pitch(pitch, fade) => {
                playing.options.pitch = pitch;
                playing.handle.set_rate(rate(pitch, scale), over(fade));
            }
            Control::Loop(looped) => {
                playing.options.looped = looped;
                playing.handle.set_looping(looped);
            }
        }
    }

    /// Puts each sound in the world where it is now, the one on an entity that has gone stopped,
    /// and turns its track to what its rolloff and spatial blend make of its distance.
    fn place_sounds(
        &mut self,
        requests: &AudioRequests,
        place_of: &dyn Fn(Entity) -> Option<Vec3>,
    ) {
        let heard_from = self.heard_from;
        for (&sound, playing) in &mut self.sounds {
            let Some(track) = playing.track.as_mut() else {
                continue;
            };
            let at = match playing.place {
                Place::Nowhere => continue,
                Place::At(at) => at,
                Place::On(entity) => match place_of(entity) {
                    Some(at) => at,
                    None => {
                        playing.handle.stop(over(0.0));
                        requests.set(sound, SoundState::Stopped);
                        continue;
                    }
                },
            };
            track.set_position(vector(at), Tween::default());

            let gain = heard(&playing.options, heard_from.distance(at));
            if (gain - playing.gain).abs() > 1e-4 {
                track.set_volume(decibels(gain), Tween::default());
                playing.gain = gain;
            }
        }
    }
}

/// The share of a 3D sound heard `distance` from it: its rolloff, as much as its spatial blend
/// says, and the whole of it for the rest.
pub fn heard(options: &PlayOptions, distance: f32) -> f32 {
    let blend = options.spatial_blend.clamp(0.0, 1.0);
    let gain = options.rolloff.gain(distance, options.min_distance, options.max_distance);
    1.0 - blend + blend * gain
}

#[cfg(feature = "audio")]
fn vector(at: Vec3) -> mint::Vector3<f32> {
    mint::Vector3 { x: at.x, y: at.y, z: at.z }
}

#[cfg(feature = "audio")]
fn quaternion(rotation: Quat) -> mint::Quaternion<f32> {
    mint::Quaternion {
        v: mint::Vector3 { x: rotation.x, y: rotation.y, z: rotation.z },
        s: rotation.w,
    }
}

/// The cameras sound may be heard from where a game has no listener: the game's own, but one that
/// draws into a render texture or waits for one, which is no player's view.
#[cfg(feature = "audio")]
type HeardFrom = (
    Without<EngineOwned>,
    Without<crate::render_texture::DrawsInto>,
    Without<crate::render_texture::DrawWhen>,
);

/// Plays what was asked of sound and moves every sound on; see [`AudioOutput::frame`]. After the
/// transforms are worked out, so a sound in the world is where its entity is drawn.
#[cfg(feature = "audio")]
#[allow(clippy::needless_pass_by_value, clippy::too_many_arguments)]
fn play_sound(
    mut output: NonSendMut<AudioOutput>,
    requests: Res<AudioRequests>,
    clips: Res<Assets<AudioClip>>,
    play: Option<Res<GamePlay>>,
    time: Option<Res<Time<Real>>>,
    clock: Option<Res<Time<Virtual>>>,
    settings: Option<Res<crate::time::TimeSettings>>,
    listeners: Query<(Entity, &GlobalTransform), With<AudioListener>>,
    cameras: Query<(Entity, &GlobalTransform, &Camera), HeardFrom>,
    places: Query<&GlobalTransform>,
    sources: Query<(Entity, Ref<AudioSource>), Without<EngineOwned>>,
) {
    let mode = play.map_or(GameMode::Playing, |play| play.mode());
    let listener = listeners
        .iter()
        .min_by_key(|(entity, _)| entity.index().index())
        .map(|(_, transform)| transform)
        .or_else(|| {
            cameras
                .iter()
                .filter(|(_, _, camera)| camera.is_active)
                .min_by_key(|(entity, _, camera)| (camera.order, entity.index().index()))
                .map(|(_, transform, _)| transform)
        })
        .map(|transform| {
            let (_, rotation, position) = transform.to_scale_rotation_translation();
            (position, rotation)
        });
    let seconds = time.map_or(1.0 / 60.0, |time| f64::from(time.delta_secs()));
    let place_of = |entity: Entity| places.get(entity).ok().map(GlobalTransform::translation);

    let sources: Vec<(Entity, AudioSource, bool)> =
        sources.iter().map(|(entity, source)| (entity, *source, source.is_changed())).collect();

    // How fast the game's time runs, which the sounds of buses that follow it play at; a world
    // with no clock yet at what its settings say.
    let scale = clock
        .map(|clock| clock.relative_speed_f64())
        .or_else(|| settings.map(|said| said.scale))
        .unwrap_or(1.0);

    output.frame(&requests, &clips, mode, listener, &place_of, &sources, seconds, scale);
}

/// Gives a world sound: the clip asset, the listener, what is asked of sound and the output it is
/// played to, the platform's where `device`; see the module's notes. Called with the assets.
pub fn install(app: &mut App, device: bool) {
    app.init_asset::<AudioClip>();
    app.register_type::<AudioListener>();
    app.register_type::<AudioSource>();
    app.init_resource::<AudioRequests>();
    #[cfg(feature = "audio")]
    match AudioOutput::open(device) {
        Ok(output) => {
            app.insert_non_send(output);
            app.add_systems(PostUpdate, play_sound.after(TransformSystems::Propagate));
        }
        Err(error) => bevy_log::warn!("No sound is played: {error}"),
    }

    #[cfg(not(feature = "audio"))]
    {
        let _ = device;
        app.add_systems(PostUpdate, let_sound_go);
    }
}

/// What is asked of sound, let go of each frame in a game built without sound: each sound asked for
/// is over at once, and a clip asked for by its path is not looked for.
#[cfg(not(feature = "audio"))]
#[allow(clippy::needless_pass_by_value, reason = "a system's resource")]
fn let_sound_go(requests: Res<AudioRequests>) {
    for request in requests.take() {
        if let Request::Play { sound, .. } | Request::PlaySource { sound, .. } = request {
            requests.set(sound, SoundState::Stopped);
        }
    }

    requests.take_unloaded();
    requests.take_wanted();
}

/// Sound, for a game's Rust systems: a clip played by its path, and what it is asked to do after;
/// what C# does through the engine's API, the same way. See the module's notes.
///
/// ```ignore
/// fn on_hit(audio: GameAudio, hits: MessageReader<Hit>) {
///     for hit in hits.read() {
///         audio.play_at("audio/hit.ogg", hit.position, PlayOptions::default());
///     }
/// }
/// ```
#[derive(SystemParam)]
pub struct GameAudio<'w> {
    requests: Res<'w, AudioRequests>,
}

impl GameAudio<'_> {
    /// Plays the clip at `path` as a 2D sound, heard the same wherever the listener is.
    pub fn play(&self, path: &str, options: PlayOptions) -> Sound {
        self.requests.play(ClipRef::Path(path.to_owned()), Place::Nowhere, options)
    }

    /// Plays the clip at `path` at a point in the world.
    pub fn play_at(&self, path: &str, at: Vec3, options: PlayOptions) -> Sound {
        self.requests.play(ClipRef::Path(path.to_owned()), Place::At(at), options)
    }

    /// Plays the clip at `path` on an entity, following it as it moves and stopping if it goes.
    pub fn play_on(&self, entity: Entity, path: &str, options: PlayOptions) -> Sound {
        self.requests.play(ClipRef::Path(path.to_owned()), Place::On(entity), options)
    }

    /// Plays the source on `entity`, what it was playing stopped, as its Play On Awake does.
    pub fn play_source(&self, entity: Entity) -> Sound {
        self.requests.play_source(entity)
    }

    /// The sound the source on `entity` plays, or played last; none for one that has played none.
    pub fn sound_of(&self, entity: Entity) -> Sound {
        self.requests.sound_of(entity)
    }

    /// The bus of the mix called `name`, for a sound's [`PlayOptions::bus`]; none for a bus there
    /// is not.
    pub fn bus(&self, name: &str) -> Option<u64> {
        self.requests.bus_named(name)
    }

    /// Turns the bus called `name` to `volume` decibels, until play ends; a bus there is not is
    /// said in the log.
    pub fn set_bus_volume(&self, name: &str, volume: f32) {
        self.change_bus(name, bus::BusChange::Volume(volume));
    }

    /// Turns the bus called `name` to `linear`, a share of the whole from zero, silent, to one, its
    /// fader at zero decibels, until play ends; see [`bus::linear_to_decibels`].
    pub fn set_bus_volume_linear(&self, name: &str, linear: f32) {
        self.set_bus_volume(name, bus::linear_to_decibels(linear));
    }

    /// Mutes the bus called `name`, or lifts its mute, until play ends; a bus there is not is said
    /// in the log.
    pub fn set_bus_mute(&self, name: &str, mute: bool) {
        self.change_bus(name, bus::BusChange::Mute(mute));
    }

    /// Bypasses the effects of the bus called `name`, each turned dry, or lifts it, until play
    /// ends; a bus there is not is said in the log.
    pub fn set_bus_bypass(&self, name: &str, bypass: bool) {
        self.change_bus(name, bus::BusChange::Bypass(bypass));
    }

    /// Ticks the effect `index` of the bus called `name` on or off, the first zero, until play
    /// ends; one off is turned dry. A bus or an effect there is not is said in the log.
    pub fn set_bus_effect_enabled(&self, name: &str, index: usize, on: bool) {
        self.change_bus(name, bus::BusChange::EffectOn { index, on });
    }

    /// Turns the setting `value` of the effect `index` of the bus called `name` to `amount`, in the
    /// setting's own unit and kept to its range, over `fade` seconds, until play ends: a Low Pass's
    /// cutoff lowered as the camera goes under water. A bus or an effect there is not, a setting
    /// its kind has not, and a delay's time, which Kira takes as the track is made, are said in the
    /// log.
    pub fn set_bus_effect(
        &self,
        name: &str,
        index: usize,
        value: effect::EffectValue,
        amount: f32,
        fade: f32,
    ) {
        self.change_bus(name, bus::BusChange::Effect { index, value, amount, fade });
    }

    fn change_bus(&self, name: &str, change: bus::BusChange) {
        match self.requests.bus_named(name) {
            Some(bus) => self.requests.change_bus(bus, change),
            None => bevy_log::warn!("The mix has no bus called {name}, so nothing changed"),
        }
    }

    /// Loads the clip at `path` now, so a sound of it asked for later starts at once.
    pub fn preload(&self, path: &str) {
        self.requests.preload(path);
    }

    /// Stops a sound, fading it out over `fade_out` seconds.
    pub fn stop(&self, sound: Sound, fade_out: f32) {
        self.requests.control(sound, Control::Stop(fade_out));
    }

    /// Pauses a sound, fading it out over `fade_out` seconds.
    pub fn pause(&self, sound: Sound, fade_out: f32) {
        self.requests.control(sound, Control::Pause(fade_out));
    }

    /// Resumes a paused sound, fading it in over `fade_in` seconds.
    pub fn resume(&self, sound: Sound, fade_in: f32) {
        self.requests.control(sound, Control::Resume(fade_in));
    }

    /// Makes a sound this loud, from zero to one, over `fade` seconds.
    pub fn set_volume(&self, sound: Sound, volume: f32, fade: f32) {
        self.requests.control(sound, Control::Volume(volume, fade));
    }

    /// Makes a sound this fast and high, one as its clip is, over `fade` seconds.
    pub fn set_pitch(&self, sound: Sound, pitch: f32, fade: f32) {
        self.requests.control(sound, Control::Pitch(pitch, fade));
    }

    /// How far along a sound is.
    pub fn state(&self, sound: Sound) -> SoundState {
        self.requests.state(sound)
    }

    /// Whether a sound is playing, or waiting for its clip to start.
    pub fn is_playing(&self, sound: Sound) -> bool {
        matches!(self.state(sound), SoundState::Playing | SoundState::Waiting)
    }
}
