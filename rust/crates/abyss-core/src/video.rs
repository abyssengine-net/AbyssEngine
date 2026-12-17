//! Videos: a Video Player plays an MP4 into a render texture, which a material, a sprite or a UI
//! image shows; what an MP4 holds; and the platform's own decoders that read it.
//!
//! # A Video Player
//!
//! The component, [`VideoPlayer`], is in every build, so a scene reads the same either way; what
//! plays it - the decoders, the clock, the drawing - is the engine's video module, which a game
//! that plays no video is built without. See `player` and `picture`.
//!
//! # What an MP4 holds
//!
//! [`mp4`] reads a file's tracks itself, so they are the same on every platform and known before
//! anything is decoded.
//!
//! # The editor's own videos
//!
//! The editor plays a video file of anywhere into a picture its panels show, as the Package
//! Manager plays a store page's, decoded and drawn as a player's video is; see `preview`.
//!
//! # Decoding
//!
//! Each platform's own decoders, never one the engine ships: Media Foundation on Windows (`mf`),
//! AVFoundation on macOS and iOS (`apple`) and MediaCodec on Android (`android`), reading a file of
//! the project's, or a built game's video from where it is in its pack. GStreamer on Linux (`gst`)
//! and a browser's WebCodecs (`web`) are handed the samples one at a time, which the engine reads
//! from the file itself (`demux`).
//! The platform has paid for the codecs and decodes on its hardware where it can. A decoder gives
//! pictures as NV12 - a plane of brightness and a plane of color at half the size each way, what
//! H.264 holds and every platform's decoders give - which the GPU turns into colors as it draws
//! them, and each sound track as floats, every run with its time.

pub mod mp4;

#[cfg(all(target_os = "android", feature = "video"))]
mod android;
#[cfg(all(any(target_os = "macos", target_os = "ios"), feature = "video"))]
mod apple;
#[cfg(all(any(target_arch = "wasm32", target_os = "linux", test), feature = "video"))]
#[cfg_attr(
    not(any(target_arch = "wasm32", target_os = "linux")),
    allow(dead_code, reason = "tested everywhere, used where the engine reads the samples itself")
)]
mod demux;
#[cfg(feature = "video")]
mod feed;
#[cfg(all(feature = "video", feature = "audio"))]
mod follow;
#[cfg(all(target_os = "linux", feature = "video"))]
mod gst;
#[cfg(all(windows, feature = "video"))]
mod mf;
#[cfg(all(
    not(any(
        windows,
        target_os = "macos",
        target_os = "ios",
        target_os = "android",
        target_os = "linux",
        target_arch = "wasm32"
    )),
    feature = "video"
))]
mod none;
#[cfg(feature = "video")]
mod picture;
#[cfg(feature = "video")]
mod player;
#[cfg(all(feature = "video", feature = "editor"))]
mod preview;
#[cfg(all(feature = "video", feature = "audio"))]
mod sound;
#[cfg(all(test, any(windows, target_os = "macos"), feature = "editor"))]
mod testing;
#[cfg(all(target_arch = "wasm32", feature = "video"))]
mod web;

#[cfg(all(target_os = "android", feature = "video"))]
use android::Decoder;
#[cfg(all(any(target_os = "macos", target_os = "ios"), feature = "video"))]
use apple::Decoder;
#[cfg(all(feature = "video", feature = "audio"))]
pub use follow::Followers;
#[cfg(all(target_os = "linux", feature = "video"))]
use gst::Decoder;
#[cfg(all(windows, feature = "video"))]
use mf::Decoder;
#[cfg(all(
    not(any(
        windows,
        target_os = "macos",
        target_os = "ios",
        target_os = "android",
        target_os = "linux",
        target_arch = "wasm32"
    )),
    feature = "video"
))]
use none::Decoder;
#[cfg(feature = "video")]
pub use player::{VideoFile, VideoFiles, VideoState, Videos};
#[cfg(all(feature = "video", feature = "editor"))]
pub use preview::{PreviewControl, PreviewOpened, PreviewStatus, VideoPreviews};
#[cfg(all(feature = "video", feature = "audio"))]
pub(crate) use sound::{VideoControl, VideoSoundCell, VideoSoundData};
#[cfg(all(target_arch = "wasm32", feature = "video"))]
use web::Decoder;

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;

use crate::audio::{Rolloff, bus};
use crate::hint::{AssetRef, AudioBusRef, Range, Tooltip};

/// A player of a video on an entity: the video, the render texture it draws it into, and how it
/// plays, as a Video Player says it. See the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct VideoPlayer {
    /// The video, by its file's identity: its first eight bytes and its last, as C#'s `PrefabRef`
    /// holds one. Both zero for none.
    #[reflect(@AssetRef("video"))]
    #[reflect(@Tooltip("The video it plays."))]
    pub video: [u64; 2],
    /// The render texture it draws the video into, by its file's identity; both zero for none.
    #[reflect(@AssetRef("rendertexture"))]
    #[reflect(@Tooltip("The render texture it draws the video into. Show it on a material, a sprite or a UI image."))]
    pub target_texture: [u64; 2],
    /// Whether it plays as play starts, or as it is spawned while the game plays.
    #[reflect(@Tooltip("Plays as play starts, or as it is spawned while the game plays."))]
    pub play_on_awake: bool,
    /// Whether it plays again from the start each time it ends, until it is stopped.
    #[reflect(@Tooltip("Plays again from the start each time it ends, until it is stopped."))]
    pub looping: bool,
    /// How fast it plays: one is the video as it is.
    #[reflect(@Range(0.1, 4.0))]
    pub playback_speed: f32,
    /// The bus its sound plays on, by its identity: Master's, zero, to begin with.
    #[reflect(@AudioBusRef)]
    #[reflect(@Tooltip("The bus of the mix its sound plays on."))]
    pub output: u64,
    /// Whether its sound is silent, the video going on all the same.
    #[reflect(@Tooltip("Plays its sound silently, going on all the same."))]
    pub mute: bool,
    /// How loud its sound is, from zero, silent, to one, as the video has it.
    #[reflect(@Range(0.0, 1.0))]
    pub volume: f32,
    /// How much of a 3D sound its sound is, as an Audio Source's.
    #[reflect(@Range(0.0, 1.0))]
    #[reflect(@Tooltip("0 is a 2D sound, heard the same anywhere; 1 pans and falls off with distance."))]
    pub spatial_blend: f32,
    /// How its sound's volume falls between its minimum and maximum distances.
    pub volume_rolloff: Rolloff,
    /// How near its sound is heard at its whole volume.
    #[reflect(@Tooltip("Within this distance its sound is heard at its whole volume."))]
    pub min_distance: f32,
    /// How far its sound's volume falls to what it ends at.
    #[reflect(@Tooltip("Past this distance its sound falls off no further."))]
    pub max_distance: f32,
}

impl Default for VideoPlayer {
    /// A new player's: no video and no texture, playing on awake, once, at its own speed, its
    /// sound whole and a 2D sound, falling off as an Audio Source's would if it is made 3D.
    fn default() -> Self {
        Self {
            video: [0; 2],
            target_texture: [0; 2],
            play_on_awake: true,
            looping: false,
            playback_speed: 1.0,
            output: bus::MASTER,
            mute: false,
            volume: 1.0,
            spatial_blend: 0.0,
            volume_rolloff: Rolloff::Logarithmic,
            min_distance: 1.0,
            max_distance: 500.0,
        }
    }
}

/// Gives a world the Video Player: its component in every build, and with the video module what
/// plays it.
pub(crate) fn install(app: &mut App) {
    app.register_type::<VideoPlayer>();
    #[cfg(feature = "video")]
    player::install(app);
    #[cfg(all(feature = "video", feature = "editor"))]
    preview::install(app);
}

/// Gives a world with a renderer what draws a video's picture into its render texture.
pub(crate) fn install_rendering(app: &mut App) {
    #[cfg(feature = "video")]
    picture::install(app);
    #[cfg(not(feature = "video"))]
    let _ = app;
}

/// A picture as a decoder gives it, NV12 with no padding: `luma` a byte a pixel, `width` x
/// `height`; `chroma` a blue and a red byte for each two by two pixels, rounded up each way.
#[cfg(feature = "video")]
#[derive(Clone, Debug)]
pub(crate) struct Picture {
    /// When it is shown, in seconds from the video's start.
    pub(crate) time: f64,
    pub(crate) width: u32,
    pub(crate) height: u32,
    pub(crate) luma: Vec<u8>,
    pub(crate) chroma: Vec<u8>,
}

#[cfg(feature = "video")]
impl Picture {
    /// Its chroma plane's width and height, in pairs of bytes.
    pub(crate) fn chroma_size(&self) -> (u32, u32) {
        (self.width.div_ceil(2), self.height.div_ceil(2))
    }
}

/// A run of a sound track as a decoder gives it: its channels' samples interleaved, floats between
/// -1 and 1.
#[cfg(feature = "video")]
#[derive(Clone, Debug)]
pub(crate) struct Run {
    /// When its first frame is heard, in seconds from the video's start.
    pub(crate) time: f64,
    pub(crate) samples: Vec<f32>,
}

/// Where a video's bytes are: a file of its own, as the editor plays one from the project's folder,
/// or its entry in a pack, kept as it is and read from where it is, as a built game plays one.
#[cfg(feature = "video")]
#[derive(Clone, Debug)]
pub enum VideoSource {
    /// A file, by its path.
    File(std::path::PathBuf),
    /// A pack's entry, read in place.
    Packed(crate::pack::PackWindow),
}

#[cfg(feature = "video")]
impl VideoSource {
    /// Reads what the MP4 holds from its header; nothing is decoded.
    ///
    /// # Errors
    ///
    /// Where it cannot be opened, or holds no MP4.
    pub fn info(&self) -> Result<mp4::Mp4Info, String> {
        match self {
            Self::File(path) => {
                let mut opened = std::fs::File::open(path)
                    .map_err(|why| format!("it could not be opened: {why}"))?;
                mp4::read(&mut opened).map_err(|why| why.to_string())
            }
            Self::Packed(window) => {
                mp4::read(&mut window.from_start()).map_err(|why| why.to_string())
            }
        }
    }
}

/// A sound track a decoder reads.
#[cfg(feature = "video")]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) struct SoundTrack {
    pub(crate) channels: u16,
    /// Frames a second.
    pub(crate) rate: u32,
}

/// The most sound tracks a player's tracks are set for before its video is found: far more than
/// any video has, so a track number past them is a mistake.
#[cfg(feature = "video")]
pub(crate) const MOST_TRACKS: usize = 256;
