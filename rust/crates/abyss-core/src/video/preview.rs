//! The editor's own videos: a video file anywhere played into a picture the editor's panels show,
//! as the Package Manager plays a store page's video. Each is decoded as a Video Player's video is,
//! by the platform's decoders, and drawn into its picture as a player's is (`super::picture`); but
//! on the real clock, so it plays whether the game plays, is held or is edited, and its sound is
//! heard as a 2D sound. Each is known by the paint texture it is shown in.

#[cfg(all(test, any(windows, target_os = "macos")))]
mod tests;

use std::collections::HashMap;
use std::path::Path;
use std::sync::Arc;

use bevy_asset::{Assets, Handle, RenderAssetUsages};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat, TextureUsages};
use bevy_time::{Real, Time};

use super::mp4::TrackKind;
use super::player::{Drawn, DrawnPicture, Hearing, PictureOf, Playback};
use super::{VideoFile, VideoSource, VideoState};
use crate::error::{AbyssError, AbyssResult};

/// The longest side a preview's picture is drawn at, in pixels: a larger video is drawn smaller.
const LARGEST: u32 = 1920;

/// The editor's own videos, by the paint texture each is shown in.
#[derive(Resource, Default)]
pub struct VideoPreviews {
    shown: HashMap<u32, Preview>,
}

/// A video the editor plays, the picture it is drawn into, and what its file holds.
struct Preview {
    playback: Playback,
    picture: Handle<Image>,
    opened: PreviewOpened,
}

/// What a preview's file holds, as it is opened.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct PreviewOpened {
    /// Its picture's width, in pixels.
    pub width: u32,
    /// Its picture's height, in pixels.
    pub height: u32,
    /// How long it is, in seconds.
    pub length: f64,
}

/// Where a preview is.
#[derive(Clone, Debug, PartialEq)]
pub struct PreviewStatus {
    /// Playing, held, or at its end.
    pub state: VideoState,
    /// How far into it it is, in seconds.
    pub time: f64,
    /// What its file holds.
    pub opened: PreviewOpened,
    /// Whether its first picture has come, so it shows something.
    pub shown: bool,
    /// Why it stopped, where it could not be played on.
    pub failed: Option<String>,
}

/// What a preview is asked to do.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum PreviewControl {
    /// Plays on from where it is held; one at its end from its start.
    Play,
    /// Holds it where it is, its picture shown.
    Pause,
    /// Goes to this many seconds from its start, playing on or held as it was.
    Seek(f64),
}

impl VideoPreviews {
    /// Opens the video in `file` to play in paint texture `id` from its start, as soon as its
    /// first picture comes, in place of what played there. Gives the picture it is drawn into,
    /// for the paint texture to show, and what the file holds.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] for a file that cannot be read or holds no picture, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no images.
    pub(crate) fn open(
        world: &mut World,
        id: u32,
        file: &Path,
    ) -> AbyssResult<(Handle<Image>, PreviewOpened)> {
        let named = file
            .file_name()
            .map_or_else(|| file.display().to_string(), |name| name.to_string_lossy().into_owned());
        let source = VideoSource::File(file.to_owned());
        let info = source
            .info()
            .map_err(|why| AbyssError::Video(format!("{named} cannot be played: {why}")))?;
        let (width, height) = info
            .tracks
            .iter()
            .find(|track| track.kind == TrackKind::Video)
            .map(|track| track.size)
            .filter(|&(width, height)| width > 0 && height > 0)
            .ok_or_else(|| AbyssError::Video(format!("{named} holds no picture")))?;
        let opened = PreviewOpened { width, height, length: info.duration };
        let picture = world
            .get_resource_mut::<Assets<Image>>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .add(picture(fitted(width, height)));
        let playback = Playback::start(VideoFile { source, info: Arc::new(info) }, false, 1.0, &[]);

        Self::close(world, id);
        world
            .get_resource_or_init::<VideoPreviews>()
            .shown
            .insert(id, Preview { playback, picture: picture.clone(), opened });
        Ok((picture, opened))
    }

    /// Stops the video in paint texture `id`, its decoder and its sound let go of; its last
    /// picture stays shown. Says whether there was one.
    pub(crate) fn close(world: &mut World, id: u32) -> bool {
        let Some(mut gone) = world
            .get_resource_mut::<VideoPreviews>()
            .and_then(|mut previews| previews.shown.remove(&id))
        else {
            return false;
        };
        gone.playback.stop_sound(world.get_resource::<crate::audio::AudioRequests>());
        true
    }

    /// Asks the video in paint texture `id` to play, be held or go elsewhere.
    ///
    /// # Errors
    ///
    /// [`AbyssError::Video`] where none plays there.
    pub(crate) fn control(world: &mut World, id: u32, control: PreviewControl) -> AbyssResult<()> {
        world.resource_scope(|world, mut previews: Mut<VideoPreviews>| {
            let preview = previews
                .shown
                .get_mut(&id)
                .ok_or_else(|| AbyssError::Video(format!("no video plays in texture {id}")))?;
            let requests = world.get_resource::<crate::audio::AudioRequests>();
            match control {
                PreviewControl::Play => preview.playback.resume(requests),
                PreviewControl::Pause => preview.playback.pause(requests),
                PreviewControl::Seek(seconds) => preview.playback.seek(seconds),
            }
            Ok(())
        })
    }

    /// Where the video in paint texture `id` is; none where none plays there.
    pub(crate) fn status(world: &World, id: u32) -> Option<PreviewStatus> {
        let preview = world.get_resource::<VideoPreviews>()?.shown.get(&id)?;
        let playback = &preview.playback;
        Some(PreviewStatus {
            state: playback.state,
            time: playback.time,
            opened: preview.opened,
            shown: playback.shown.is_some(),
            failed: playback.failed.clone(),
        })
    }
}

/// A picture's size drawn at most [`LARGEST`] across or down, as it is shaped.
fn fitted(width: u32, height: u32) -> (u32, u32) {
    let longest = width.max(height);
    if longest <= LARGEST {
        return (width, height);
    }
    #[allow(
        clippy::cast_possible_truncation,
        clippy::cast_sign_loss,
        reason = "a side times a share below one, rounded, no less than a pixel"
    )]
    let scaled = |side: u32| {
        ((f64::from(side) * f64::from(LARGEST) / f64::from(longest)).round() as u32).max(1)
    };
    (scaled(width), scaled(height))
}

/// The picture a preview is drawn into: only on the GPU, as a render texture's is.
fn picture((width, height): (u32, u32)) -> Image {
    let mut image = Image::new_uninit(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.usage =
        TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING;
    image
}

/// Moves each preview on by the real time since the last frame, and says what each draws where,
/// after the players have said theirs.
#[allow(clippy::needless_pass_by_value, reason = "a system's resources")]
pub(crate) fn preview_videos(
    mut previews: ResMut<VideoPreviews>,
    mut drawn: ResMut<Drawn>,
    requests: Option<Res<crate::audio::AudioRequests>>,
    time: Option<Res<Time<Real>>>,
) {
    let requests = requests.as_deref();
    let seconds = time.map_or(0.0, |time| time.delta_secs_f64());
    for (&id, preview) in &mut previews.shown {
        let hearing = requests.map(|requests| Hearing {
            requests,
            place: crate::audio::Place::Nowhere,
            options: crate::audio::PlayOptions::default(),
        });
        preview.playback.advance(seconds, hearing);
        if let Some(shown) = &preview.playback.shown {
            drawn.pictures.push(DrawnPicture {
                of: PictureOf::Preview(id),
                target: preview.picture.id(),
                picture: shown.clone(),
                number: preview.playback.shown_number,
            });
        }
    }
}

/// Gives a world the editor's own videos, played after its players.
pub(super) fn install(app: &mut bevy_app::App) {
    app.init_resource::<VideoPreviews>();
    app.add_systems(bevy_app::PostUpdate, preview_videos.after(super::player::play_videos));
}
