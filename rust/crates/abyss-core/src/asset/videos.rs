//! Videos, found for the Video Players that name them: a player names its video by the file's
//! identity, asks for the files it names that are not found yet, and at the next tick each is
//! found here, its tracks read (`crate::video::mp4`), and given to it. A file that cannot be is
//! said in the log once, and not looked for again until the project's files change.
//!
//! A video is decoded by the platform's decoder from where its bytes are - the project's file, or
//! its entry in a pack, kept there as it is - never read into memory whole.

use std::sync::Arc;

use bevy_ecs::prelude::World;

use super::AssetRegistry;
use super::index::FileId;
use crate::pack::{EntryKind, PackWindow};
use crate::video::{VideoFile, VideoFiles, VideoSource};

impl AssetRegistry {
    /// Finds each video a player asked for since the last tick. Called at each tick.
    pub(super) fn settle_videos(&mut self, world: &mut World) {
        let Some(wanted) =
            world.get_resource_mut::<VideoFiles>().map(|mut files| files.take_wanted())
        else {
            return;
        };
        for file in wanted {
            let found = match self.index.path_of(FileId(file)) {
                None => Err(format!("no file is {}", FileId(file).text())),
                Some(path) => self.read_video(path),
            };
            let Some(mut files) = world.get_resource_mut::<VideoFiles>() else {
                return;
            };
            match found {
                Ok(video) => files.found(file, video),
                Err(why) => {
                    bevy_log::warn!(
                        "A Video Player names a video that cannot be played, so it plays nothing: {why}"
                    );
                    files.unknown(file);
                }
            }
        }
    }

    /// The video at `path`: where its bytes are - in a pack, read where they are there, or in the
    /// project's folder - and what it holds.
    fn read_video(&self, path: &str) -> Result<VideoFile, String> {
        let source =
            match self.packs.named(path).filter(|(_, entry)| entry.kind == EntryKind::Video) {
                Some((pack, entry)) => {
                    let (start, length) = pack
                        .video_window(entry)
                        .ok_or_else(|| format!("the video {path} is compressed in its pack"))?;
                    VideoSource::Packed(PackWindow::new(pack.clone(), start, length))
                }
                None => {
                    VideoSource::File(self.roots.asset_file(path).map_err(|why| why.to_string())?)
                }
            };
        let info = source.info().map_err(|why| format!("{path}: {why}"))?;
        Ok(VideoFile { source, info: Arc::new(info) })
    }
}
