//! Videos of the game the editor records: what the Game view draws, frame by frame, and the game's
//! sound, written by the platform's own encoders.
//!
//! # What is written
//!
//! An MP4 holding H.264 pictures and AAC sound, which every player, browser and site takes, each
//! encoded by the platform's own encoder ([`VideoWriter`]), H.264's patents licensed with the
//! platform. On Windows, Media Foundation's, on the GPU where it has one; its functions are loaded
//! as a video is made rather than imported, so an engine on a Windows without them - its N
//! editions, short of the Media Feature Pack - still loads, and says so when a video is asked for.
//! On macOS, AVFoundation's asset writer's. On Linux, GStreamer's, loaded the same way: an MP4
//! where the system has an H.264 and an AAC encoder, and otherwise a WebM of VP9 pictures and Opus
//! sound, which every browser, VLC and most sites take, its patents none; see `gst`.
//!
//! # Pictures as video keeps them
//!
//! What a camera draws is RGB, and H.264 keeps brightness at every pixel and color at every other
//! pixel each way (4:2:0), black at 16 and white at 235 ([`nv12`]). In whose numbers is a choice
//! of the video's size ([`VideoSpec::matrix`]). Windows' encoders do not write it into the file,
//! whatever their streams' types or their codec settings say: on the processor a stream says
//! nothing of its signal at any size, and on an NVIDIA GPU, BT.709's from 720 rows up alone. So a
//! player takes them from the size - BT.709's, HD video's, from 720 rows up, and BT.601's below, as
//! Windows' own decoder took a small video to be - and the colors are kept in whichever it will
//! take. macOS's encoder writes what it is told, and is told the same, so a video is the same made
//! on either. A side of an odd length cannot be halved, so a video is always an even
//! number of pixels each way; Windows' encoder on the processor refused 48 by 30 and took 64 by 46,
//! where its GPU's took 40 by 30.
//!
//! # Its sound
//!
//! Two channels at 44.1 or 48 kHz, sixteen bits a sample, which is what the platform's AAC encoder
//! takes ([`SOUND_RATES`]); each picture and each run of sound is given its time by how many came
//! before it, so the two stay together however unevenly they arrive.

#[cfg(target_os = "macos")]
mod avfoundation;
#[cfg(target_os = "linux")]
mod gst;
#[cfg(windows)]
mod mf;
#[cfg(windows)]
mod mp4;
mod session;
mod yuv;

#[cfg(test)]
mod tests;

#[cfg(target_os = "macos")]
pub use avfoundation::VideoWriter;
#[cfg(target_os = "linux")]
pub use gst::VideoWriter;
#[cfg(windows)]
pub use mp4::VideoWriter;
pub use session::{
    Finished, Recordings, Request, State, install_rendering, next_finished, start, state, stop,
    take_finished,
};
pub use yuv::nv12;

use crate::error::{AbyssError, AbyssResult};

/// The rates a video's sound may be at: what the platform's AAC encoder takes.
pub const SOUND_RATES: [u32; 2] = [44_100, 48_000];

/// The most pictures a second a video is made at.
pub const MOST_FPS: u32 = 240;

/// A video's pictures: how many pixels each way - even, each - how many a second, and how many
/// bits a second the encoder may spend on them.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct VideoSpec {
    /// Pixels across, even.
    pub width: u32,
    /// Pixels down, even.
    pub height: u32,
    /// Pictures a second, 1 to [`MOST_FPS`].
    pub fps: u32,
    /// Bits a second, more than none.
    pub bitrate: u32,
}

impl VideoSpec {
    /// Whether a video can be made so.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a side of no pixels or of an odd number, a rate of none
    /// or above [`MOST_FPS`], or no bits a second.
    pub fn check(&self) -> AbyssResult<()> {
        let refused = |why: String| Err(AbyssError::InvalidRecording(why));
        if self.width < 2
            || self.height < 2
            || !self.width.is_multiple_of(2)
            || !self.height.is_multiple_of(2)
        {
            return refused(format!(
                "a video is an even number of pixels each way, not {} by {}",
                self.width, self.height
            ));
        }
        if self.fps == 0 || self.fps > MOST_FPS {
            return refused(format!(
                "a video is 1 to {MOST_FPS} pictures a second, not {}",
                self.fps
            ));
        }
        if self.bitrate == 0 {
            return refused("a video spends some bits a second on its pictures".into());
        }
        Ok(())
    }

    /// The numbers its colors are kept in: BT.709's from 720 rows up, BT.601's below, which a player
    /// takes a video that does not say to be in by its size.
    pub fn matrix(&self) -> Matrix {
        if self.height >= 720 { Matrix::Bt709 } else { Matrix::Bt601 }
    }

    /// When picture `index` is shown, and for how long, in hundreds of nanoseconds: Media
    /// Foundation's time.
    pub fn time_of(&self, index: u64) -> (i64, i64) {
        let at = |index: u64| (u128::from(index) * 10_000_000 / u128::from(self.fps)) as i64;
        (at(index), at(index + 1) - at(index))
    }
}

/// A video's sound: how many frames a second, of two channels.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct SoundSpec {
    /// Frames a second: one of [`SOUND_RATES`].
    pub rate: u32,
}

impl SoundSpec {
    /// Whether sound can be kept so.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a rate the encoder does not take.
    pub fn check(&self) -> AbyssResult<()> {
        if SOUND_RATES.contains(&self.rate) {
            Ok(())
        } else {
            Err(AbyssError::InvalidRecording(format!(
                "a video's sound is at 44100 or 48000 frames a second, not {}",
                self.rate
            )))
        }
    }
}

/// How many bits a second a video's pictures are given at a quality: so many bits for each pixel of
/// each picture - a twentieth at Low, a tenth at Medium and a fifth at High, the last over 24
/// million bits a second at 1920 by 1080 and 60 - and a million at least.
pub fn bitrate(width: u32, height: u32, fps: u32, quality: Quality) -> u32 {
    let per_pixel = match quality {
        Quality::Low => 0.05,
        Quality::Medium => 0.1,
        Quality::High => 0.2,
    };
    let bits = f64::from(width) * f64::from(height) * f64::from(fps) * per_pixel;
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss, reason = "held to u32")]
    let bits = bits.clamp(1_000_000.0, f64::from(u32::MAX)) as u32;
    bits
}

/// How good a video's pictures are, which is how many bits a second they take ([`bitrate`]).
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Quality {
    /// A twentieth of a bit a pixel.
    Low = 0,
    /// A tenth of a bit a pixel.
    #[default]
    Medium = 1,
    /// A fifth of a bit a pixel.
    High = 2,
}

/// Whose numbers a picture's colors are kept in.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Matrix {
    /// BT.709's, HD video's.
    Bt709,
    /// BT.601's, a smaller video's.
    Bt601,
}
