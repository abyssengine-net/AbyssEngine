//! Where the engine has no decoder of the platform's own yet: a video is refused as it opens, and
//! says so.

use super::{Picture, Run, SoundTrack, VideoSource};

/// A decoder that opens nothing.
pub(crate) struct Decoder;

impl Decoder {
    /// Refuses every video, saying why.
    ///
    /// # Errors
    ///
    /// Always.
    pub(crate) fn open(_source: &VideoSource, _file_channels: &[u16]) -> Result<Self, String> {
        Err(format!("the engine plays no videos on {} yet", std::env::consts::OS))
    }

    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        Vec::new()
    }

    pub(crate) fn picture_size(&self) -> Option<(u32, u32)> {
        None
    }

    pub(crate) fn picture(&mut self) -> Result<Option<Picture>, String> {
        Ok(None)
    }

    pub(crate) fn sound(&mut self, _track: usize) -> Result<Option<Run>, String> {
        Ok(None)
    }

    pub(crate) fn seek(&mut self, _seconds: f64) -> Result<(), String> {
        Ok(())
    }
}
