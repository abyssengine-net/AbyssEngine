//! Videos: Video Players played, held, sought and stopped, their sound tracks set, and sounds played
//! along with them; see `abyss_core::video`.

use super::*;

/// Where a Video Player's video is, as C# asks: see `abyss_core::world::VideoStatus`. `#[repr(C)]`,
/// 32 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct AbyssVideoStatus {
    /// 0 stopped, 1 waiting for its video, 2 playing, 3 held, 4 at its end.
    pub state: u32,
    /// Its picture's width, in pixels; 0 until its video is found.
    pub width: u32,
    /// Its picture's height, in pixels; 0 until its video is found.
    pub height: u32,
    /// How many sound tracks its video has; 0 until it is found.
    pub tracks: u32,
    /// How far into it it is, in seconds.
    pub time: f64,
    /// How long it is, in seconds; 0 until its video is found.
    pub length: f64,
}

/// One of a Video Player's video's sound tracks, as C# asks: see
/// `abyss_core::world::VideoTrackStatus`, whose name and language [`abyss_video_track_text`]
/// writes. `#[repr(C)]`, 20 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct AbyssVideoTrack {
    /// How many channels it has.
    pub channels: u32,
    /// Frames a second.
    pub rate: u32,
    /// Whether the file plays it by default: zero or one.
    pub by_default: u32,
    /// Whether it is muted: zero or one.
    pub muted: u32,
    /// How loud it is, from 0.
    pub volume: f32,
}

/// [`abyss_video_track_text`]'s `which`: a track's name.
pub const ABYSS_VIDEO_TRACK_NAME: u32 = 0;
/// [`abyss_video_track_text`]'s `which`: a track's language.
pub const ABYSS_VIDEO_TRACK_LANGUAGE: u32 = 1;

/// [`abyss_video_set_track`]'s `muted`: leave it as it is.
pub const ABYSS_VIDEO_MUTED_KEPT: u32 = 2;

/// Plays the video of the Video Player on `entity` from its start, as soon as it is found, what it
/// played before stopped.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_play(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_play(entity)
    })
}

/// Plays the video whose identity is `video_low` and `video_high`, as a field naming one holds
/// them, on the Video Player on `entity` from its start, as soon as it is found: the player names
/// it from now on, what it played before stopped, and its sound tracks as code set them for another
/// video are forgotten.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_play_file(
    world: *mut AbyssWorldHandle,
    entity: u64,
    video_low: u64,
    video_high: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_play_file(entity, [video_low, video_high])
    })
}

/// The video a track key names, by its two halves; none for both zero, a track of whatever video
/// the player names.
#[cfg(feature = "video")]
fn video_of(video_low: u64, video_high: u64) -> Option<[u64; 2]> {
    (video_low != 0 || video_high != 0).then_some([video_low, video_high])
}

/// Holds the video of the Video Player on `entity` where it is.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_pause(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_pause(entity)
    })
}

/// Plays on the video of the Video Player on `entity` from where it is held; one at its end, or one
/// not playing, from its start.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_resume(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_resume(entity)
    })
}

/// Stops the video of the Video Player on `entity`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_stop(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_stop(entity)
    })
}

/// Moves the video of the Video Player on `entity` to `seconds` from its start.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_seek(
    world: *mut AbyssWorldHandle,
    entity: u64,
    seconds: f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.video_seek(entity, seconds)
    })
}

/// Writes where the video of the Video Player on `entity` is to `out`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing an [`AbyssVideoStatus`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_status(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut AbyssVideoStatus,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let status = status_of(handle.world.video_status(entity)?);
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, status, "out") }
    })
}

/// [`abyss_video_preview_control`]'s `control`: play on from where it is held, one at its end from
/// its start.
pub const ABYSS_VIDEO_PREVIEW_PLAY: u32 = 0;
/// [`abyss_video_preview_control`]'s `control`: hold it where it is.
pub const ABYSS_VIDEO_PREVIEW_PAUSE: u32 = 1;
/// [`abyss_video_preview_control`]'s `control`: go to `seconds` from its start.
pub const ABYSS_VIDEO_PREVIEW_SEEK: u32 = 2;
/// [`abyss_video_preview_control`]'s `control`: stop it, its last picture still shown.
pub const ABYSS_VIDEO_PREVIEW_CLOSE: u32 = 3;

/// The status C# is given of what a world says of a video.
#[cfg(feature = "video")]
fn status_of(said: abyss_core::world::VideoStatus) -> AbyssVideoStatus {
    AbyssVideoStatus {
        state: said.state,
        width: said.width,
        height: said.height,
        tracks: said.tracks,
        time: said.time,
        length: said.length,
    }
}

/// Plays the video in the file at `path`, a whole path anywhere, in paint texture `id` from its
/// start, in place of what played there: one of the editor's own videos, as the Package Manager
/// plays a store page's. Writes what the file holds to `out`: its size and length, waiting for its
/// first picture. See `abyss_core::video::VideoPreviews`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `out` valid for
/// writing an [`AbyssVideoStatus`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_preview_open(
    world: *mut AbyssWorldHandle,
    id: u32,
    path: *const c_char,
    out: *mut AbyssVideoStatus,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let opened = handle.world.video_preview_open(id, std::path::Path::new(path))?;
        let status = AbyssVideoStatus {
            state: 1,
            width: opened.width,
            height: opened.height,
            tracks: 0,
            time: 0.0,
            length: opened.length,
        };
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, status, "out") }
    })
}

/// Asks the editor's video in paint texture `id` to play on, be held, go to `seconds` from its
/// start, or stop, as `control` says (`ABYSS_VIDEO_PREVIEW_PLAY` and on); stopping one that is not
/// there is nothing.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_preview_control(
    world: *mut AbyssWorldHandle,
    id: u32,
    control: u32,
    seconds: f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let asked = match control {
            ABYSS_VIDEO_PREVIEW_PLAY => abyss_core::video::PreviewControl::Play,
            ABYSS_VIDEO_PREVIEW_PAUSE => abyss_core::video::PreviewControl::Pause,
            ABYSS_VIDEO_PREVIEW_SEEK => abyss_core::video::PreviewControl::Seek(seconds),
            ABYSS_VIDEO_PREVIEW_CLOSE => return handle.world.video_preview_close(id).map(|_| ()),
            _ => return Err(AbyssError::Video(format!("{control} is nothing a video is asked"))),
        };
        handle.world.video_preview_control(id, asked)
    })
}

/// Writes where the editor's video in paint texture `id` is to `out`: state 0 where none plays
/// there, 1 until its first picture comes. Fails saying why, for one that could not be played on.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing an [`AbyssVideoStatus`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_preview_status(
    world: *mut AbyssWorldHandle,
    id: u32,
    out: *mut AbyssVideoStatus,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let status = status_of(handle.world.video_preview_status(id)?);
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, status, "out") }
    })
}

/// Writes the sound track at `track` of the video of the Video Player on `entity` to `out`, and
/// one to `out_known`; zero to `out_known`, and nothing to `out`, until its video is found. A track
/// of the video `video_low` and `video_high` name, where they are not both zero, as a key carries
/// it: refused on a player that names another.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing an [`AbyssVideoTrack`], and
/// `out_known` a `u32`.
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_track(
    world: *mut AbyssWorldHandle,
    entity: u64,
    track: u32,
    video_low: u64,
    video_high: u64,
    out: *mut AbyssVideoTrack,
    out_known: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let of = video_of(video_low, video_high);
        let Some(said) = handle.world.video_track(entity, track, of)? else {
            // SAFETY: forwarded to the caller's obligation on `out_known`.
            return unsafe { write_out(out_known, 0, "out_known") };
        };
        let written = AbyssVideoTrack {
            channels: u32::from(said.channels),
            rate: said.rate,
            by_default: u32::from(said.by_default),
            muted: u32::from(said.muted),
            volume: said.volume,
        };
        // SAFETY: forwarded to the caller's obligations on both.
        unsafe {
            write_out(out, written, "out")?;
            write_out(out_known, 1, "out_known")
        }
    })
}

/// Writes the name of the sound track at `track` of the video of the Video Player on `entity`, or
/// its language, as `which` says (`ABYSS_VIDEO_TRACK_NAME` or `ABYSS_VIDEO_TRACK_LANGUAGE`), into
/// `out`: nothing until its video is found. A track of the video `video_low` and `video_high`
/// name, as [`abyss_video_track`] takes it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be valid for writing `capacity` bytes, or null with a
/// `capacity` of zero, and `out_written` for a `u32`.
#[module("video")]
#[unsafe(no_mangle)]
#[allow(
    clippy::too_many_arguments,
    reason = "a C entry point: the track, the video and the buffer"
)]
pub unsafe extern "C" fn abyss_video_track_text(
    world: *mut AbyssWorldHandle,
    entity: u64,
    track: u32,
    video_low: u64,
    video_high: u64,
    which: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let of = video_of(video_low, video_high);
        let said = handle.world.video_track(entity, track, of)?.unwrap_or_default();
        let text = match which {
            ABYSS_VIDEO_TRACK_NAME => said.name,
            ABYSS_VIDEO_TRACK_LANGUAGE => said.language,
            _ => return Err(AbyssError::Video(format!("{which} names nothing of a track"))),
        };
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Sets the sound track at `track` of the Video Player on `entity`: how loud it is, from 0, where
/// `volume` is not below 0, and whether it is muted, where `muted` is 0 or 1 rather than
/// `ABYSS_VIDEO_MUTED_KEPT`. A track of the video `video_low` and `video_high` name, as
/// [`abyss_video_track`] takes it.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_set_track(
    world: *mut AbyssWorldHandle,
    entity: u64,
    track: u32,
    video_low: u64,
    video_high: u64,
    volume: f32,
    muted: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let volume = (volume >= 0.0).then_some(volume);
        let muted = match muted {
            0 => Some(false),
            ABYSS_VIDEO_MUTED_KEPT => None,
            _ => Some(true),
        };
        let of = video_of(video_low, video_high);
        handle.world.video_set_track(entity, track, volume, muted, of)
    })
}

/// Plays the clip `clip` along with the video of the Video Player on `entity`, its clip starting
/// `start` seconds into the video, from `place` as `options` say (as [`abyss_audio_play`] takes
/// them, at `position` or on `on`), and writes the number it is, to take it away by, to
/// `out_number`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `position` and `options` as [`abyss_audio_play`] says, and
/// `out_number` valid for writing a `u64`.
#[module("video")]
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "a sound's place and options, as C# gives them")]
pub unsafe extern "C" fn abyss_video_add_sound(
    world: *mut AbyssWorldHandle,
    entity: u64,
    clip: u64,
    start: f32,
    place: u32,
    position: *const [f32; 3],
    on: u64,
    options: *const crate::audio::AbyssPlayOptions,
    out_number: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `position` and `options`.
        let (place, options) = unsafe {
            (crate::audio::place_of(place, position, on)?, crate::audio::options_of(options)?)
        };
        #[cfg(feature = "audio")]
        {
            let number =
                handle.world.video_add_sound(entity, clip, place, options, f64::from(start))?;
            // SAFETY: forwarded to the caller's obligation on `out_number`.
            unsafe { write_out(out_number, number, "out_number") }
        }
        #[cfg(not(feature = "audio"))]
        {
            let _ = (handle, entity, clip, start, place, options, out_number);
            Err(AbyssError::LeftOutOfBuild("abyss_video_add_sound", "audio"))
        }
    })
}

/// Takes away the sound numbered `number` played along with a video, stopping it, and writes
/// whether there was one to `out_removed`: one or zero.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_removed` must be valid for writing a `u32`.
#[module("video")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_remove_sound(
    world: *mut AbyssWorldHandle,
    number: u64,
    out_removed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        #[cfg(feature = "audio")]
        {
            let removed = handle.world.video_remove_sound(number)?;
            // SAFETY: forwarded to the caller's obligation on `out_removed`.
            unsafe { write_out(out_removed, u32::from(removed), "out_removed") }
        }
        #[cfg(not(feature = "audio"))]
        {
            let _ = (handle, number, out_removed);
            Err(AbyssError::LeftOutOfBuild("abyss_video_remove_sound", "audio"))
        }
    })
}

/// Writes what the video file at `path` holds into `out`, as lines of parts between tabs: its
/// length in seconds and its picture's width and height; then a line for each of its sound tracks,
/// in the file's order, of its channels, its frames a second, 1 where it plays by default or 0, its
/// language and its name. A track plays by default where the file says, or the first where it says
/// so of none. No world; any thread.
///
/// # Safety
///
/// `path` must be a live, null-terminated UTF-8 string; `out` valid for writing `capacity` bytes, or
/// null with a `capacity` of zero; and `out_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_video_describe(
    path: *const c_char,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `path`.
        let path = unsafe { text_arg(path, "path") }?;
        let mut file = std::fs::File::open(path)
            .map_err(|why| AbyssError::Video(format!("{path} could not be opened: {why}")))?;
        let info = abyss_core::video::mp4::read(&mut file)
            .map_err(|why| AbyssError::Video(format!("{path}: {why}")))?;
        let plain = |text: &str| text.replace(['\t', '\n', '\r'], " ");
        let size = info
            .tracks
            .iter()
            .find(|track| track.kind == abyss_core::video::mp4::TrackKind::Video)
            .map_or((0, 0), |track| track.size);
        let sounds: Vec<_> = info
            .tracks
            .iter()
            .filter(|track| track.kind == abyss_core::video::mp4::TrackKind::Audio)
            .collect();
        let none_by_default = !sounds.iter().any(|track| track.enabled);
        let mut text = format!("{}\t{}\t{}\n", info.duration, size.0, size.1);
        for (index, track) in sounds.iter().enumerate() {
            let by_default = track.enabled || (none_by_default && index == 0);
            text.push_str(&format!(
                "{}\t{}\t{}\t{}\t{}\n",
                track.channels,
                track.sample_rate,
                u8::from(by_default),
                plain(&track.language),
                plain(&track.name)
            ));
        }
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The records C# reads are laid out as its own are (`VideoTests` in Abyss.Core.Tests).
    #[test]
    fn the_records_are_laid_out_as_c_sharp_reads_them() {
        assert_eq!(core::mem::size_of::<AbyssVideoStatus>(), 32);
        assert_eq!(core::mem::offset_of!(AbyssVideoStatus, time), 16);
        assert_eq!(core::mem::offset_of!(AbyssVideoStatus, length), 24);
        assert_eq!(core::mem::size_of::<AbyssVideoTrack>(), 20);
        assert_eq!(core::mem::offset_of!(AbyssVideoTrack, volume), 16);
    }
}
