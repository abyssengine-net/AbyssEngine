//! A video being recorded: what the Game view draws, or a built game's window, read back each
//! frame, the game's sound captured as it is made, and both handed to a thread that encodes them.
//!
//! # Its frames
//!
//! For each frame the video keeps, an engine entity requests a copy of the Game view's image from
//! Bevy ([`Readback`], bevy_render 0.20.1, `src/gpu_readback.rs`) and receives it a frame or two
//! later; the request is removed the next frame, so each is one copy, and each carries its frame
//! number. Bevy returns copies as each is ready, not necessarily in request order
//! (`sync_readbacks`, `:275-292`), so the thread writes them by number. A copy's rows are as long
//! as the GPU copied them, a multiple of 256 bytes, and an odd-length side is cut one pixel
//! short.
//!
//! # A built game's window
//!
//! A built game has no Game view: its cameras draw into its window's own texture, which nothing
//! can read back. So it records its primary window by Bevy's screenshot of it, one a picture: the
//! cameras draw into a texture of the screenshot's for that frame, which is copied back and then
//! drawn into the window (bevy_render 0.20.1, `src/view/window/screenshot.rs:322-415` and
//! `:647-694`). Its rows come back as long as the picture, and its colors in the window's order,
//! blue first on most platforms, which the thread turns round. The editor never records its own
//! window, only the Game view.
//!
//! # Steady, or as it plays
//!
//! **At a steady rate** the game's clock advances by one frame's time each frame (Bevy's own
//! `TimeUpdateStrategy::ManualDuration`, as tests drive it), so each frame is the next video
//! frame however long encoding makes it; frames are also held to the video's rate, so a game plays
//! at its own speed where the machine keeps up, and slower where it does not. Its sound is
//! rendered by the engine a pass at a time, as long as the frames so far
//! ([`crate::audio::AudioOutput::step`]), and the platform's output plays it slightly behind.
//!
//! **As it plays** each frame records the video frame its clock time falls in: a frame drawn
//! faster than the video's rate is skipped, and a video frame no frame fell in repeats the one
//! before. Its sound is what the game's track produced while playing.
//!
//! A built game plays its sound through Kira's own output, which the engine cannot fill a frame
//! at a time (`crate::audio`), so it records sound only as it plays: a steady video with sound is
//! refused there.
//!
//! **Paused**, a video waits: its time stands still with the game's, and nothing is kept.

#[cfg(any(windows, target_os = "macos", target_os = "ios", target_os = "linux"))]
use std::collections::BTreeMap;
use std::collections::VecDeque;
use std::path::PathBuf;
use std::sync::mpsc::{Receiver, SyncSender, sync_channel};
use std::sync::{Arc, Mutex, PoisonError};
use std::time::{Duration, Instant};

use bevy_app::App;
use bevy_asset::Handle;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::UVec2;
use bevy_render::gpu_readback::{Readback, ReadbackComplete};
use bevy_render::render_resource::TextureFormat;
use bevy_render::view::screenshot::{Screenshot, ScreenshotCaptured};
use bevy_time::TimeUpdateStrategy;
use bevy_window::{PrimaryWindow, Window};

use super::{Quality, SOUND_RATES, SoundSpec, VideoSpec, bitrate};

#[cfg(test)]
mod tests;
#[cfg(feature = "audio")]
use crate::audio::AudioOutput;
use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};
use crate::game::{GameMode, GamePlay};
use crate::render::GameView;

/// How many pictures may wait for the thread before a frame waits for it.
const QUEUED: usize = 16;

/// How long a frame may wait for a picture to be written before the video is given up.
const STUCK: Duration = Duration::from_secs(10);

/// How long a stopped video waits for copies of its last pictures before it is finished without
/// them.
const GIVEN_UP: Duration = Duration::from_secs(2);

/// The rate sound at another rate is brought to.
const SOUND_RATE: u32 = 48_000;

/// A video to record.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Request {
    /// The file it is written to, an MP4, its folder made where it is not there.
    pub path: PathBuf,
    /// Pictures a second.
    pub fps: u32,
    /// How good its pictures are.
    pub quality: Quality,
    /// Whether the game's clock is stepped a picture at a time, rather than read as it plays.
    pub steady: bool,
    /// Whether the game's sound is kept beside its pictures.
    pub sound: bool,
}

/// A video that has been written, or not.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Finished {
    /// The number [`start`] gave it.
    pub id: u32,
    /// Where it was written.
    pub path: PathBuf,
    /// How many pictures it holds.
    pub pictures: u64,
    /// Why it was not written, where it was not.
    pub failed: Option<String>,
}

/// Whether a video is being recorded.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum State {
    /// None.
    Idle = 0,
    /// Pictures being kept.
    Recording = 1,
    /// Stopped, its last pictures on their way and its file being finished.
    Finishing = 2,
}

/// What the thread is handed.
#[cfg_attr(
    not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")),
    allow(dead_code, reason = "videos are encoded on Windows, macOS, iOS and Linux alone")
)]
enum Message {
    /// Picture `index`, its rows `stride` bytes long, blue first where `bgra`.
    Picture { index: u64, bytes: Vec<u8>, stride: usize, bgra: bool },
    /// Pictures from `from` up to `to` are the one before them again.
    Repeat { from: u64, to: u64 },
    /// The next run of sound, two channels a frame.
    Sound(Vec<[f32; 2]>),
}

/// The video being recorded, if one is, and those written since they were last asked about.
#[derive(Resource, Default)]
pub struct Recordings {
    next: u32,
    now: Option<Recording>,
    finished: Arc<Mutex<VecDeque<Finished>>>,
}

/// What a video's pictures are of.
#[derive(Clone)]
enum Source {
    /// The image the Game view's cameras draw into, read back.
    View(Handle<Image>),
    /// A built game's primary window, by Bevy's screenshot of it, and its size in pixels as the
    /// video started: a picture of another size is the one before again.
    Window(Entity, UVec2),
}

/// A video being recorded.
struct Recording {
    id: u32,
    source: Source,
    /// How many rows its copies are: the picture's height, one more than the video's where that
    /// is odd.
    rows: u32,
    spec: VideoSpec,
    steady: bool,
    sound: bool,
    /// The rate the game's sound is made at.
    #[cfg_attr(not(feature = "editor"), allow(dead_code, reason = "steady sound is the editor's"))]
    rate: u32,
    /// The pictures asked for so far: the next one's number.
    asked: u64,
    /// As it plays: the clock its pictures are by, which stands still while the game is paused,
    /// and when it was last read.
    clock: Duration,
    read_at: Option<Instant>,
    /// At a steady rate: the frames of sound made so far, and when the next frame is due.
    #[cfg_attr(not(feature = "editor"), allow(dead_code, reason = "steady sound is the editor's"))]
    made: u64,
    due: Option<Instant>,
    /// The copies asked for and not yet back.
    reading: usize,
    /// When it was stopped, once it has been.
    stopped: Option<Instant>,
    heard: Vec<[f32; 2]>,
    /// How the game's clock moved before a steady video stepped it.
    clock_was: Option<TimeUpdateStrategy>,
    to_thread: Option<SyncSender<Message>>,
    failed: Arc<Mutex<Option<String>>>,
}

/// On each entity asking for a copy of the Game view: the video and the picture it is for.
#[derive(Component)]
struct Asked {
    recording: u32,
    index: u64,
}

/// Has what records videos run in an app that draws.
pub fn install_rendering(app: &mut App) {
    app.init_resource::<Recordings>();
    app.add_systems(bevy_app::PreUpdate, ask_once);
    app.add_systems(bevy_app::Last, keep);
    app.add_observer(copied);
}

/// Starts recording what the Game view draws as `request` says - in a built game, which has none,
/// its window - and gives the number [`take_finished`] will say it by.
///
/// # Errors
///
/// [`AbyssError::InvalidRecording`] where one is being recorded already, with nothing to record,
/// at a rate it cannot be made at, steady with sound in a built game, with nowhere to write it, or
/// where the platform cannot encode it.
pub fn start(world: &mut World, request: Request) -> AbyssResult<u32> {
    start_of(world, request, !cfg!(feature = "editor"))
}

/// [`start`], recording the primary window where there is no Game view when `window` is set, as
/// in a built game: the editor's window is its own, never the game's.
fn start_of(world: &mut World, request: Request, window: bool) -> AbyssResult<u32> {
    let refused = |why: String| AbyssError::InvalidRecording(why);
    if world.get_resource::<Recordings>().is_some_and(|recordings| recordings.now.is_some()) {
        return Err(refused("a video is being recorded already".into()));
    }

    let view = world.get_resource::<GameView>().and_then(GameView::shown).map(|t| t.handle.clone());
    let (source, size) = match view {
        Some(view) => {
            let size = world
                .get_resource::<bevy_asset::Assets<Image>>()
                .and_then(|images| images.get(&view))
                .map(Image::size)
                .ok_or_else(|| refused("the Game view has no picture yet".into()))?;
            (Source::View(view), size)
        }
        None if window => {
            let (entity, size) = world
                .query_filtered::<(Entity, &Window), With<PrimaryWindow>>()
                .iter(world)
                .next()
                .map(|(entity, window)| {
                    (entity, UVec2::new(window.physical_width(), window.physical_height()))
                })
                .ok_or_else(|| refused("there is no window to record".into()))?;
            (Source::Window(entity, size), size)
        }
        None => return Err(refused("there is no Game view to record".into())),
    };
    let (width, height) = (size.x & !1, size.y & !1);
    let spec = VideoSpec {
        width,
        height,
        fps: request.fps,
        bitrate: bitrate(width, height, request.fps, request.quality),
    };
    spec.check()?;

    if request.steady && request.sound && !cfg!(feature = "editor") && sound_rate(world).is_some() {
        return Err(refused(
            "a built game's sound is recorded only as it plays: record it steady without sound, or with sound as it plays".into(),
        ));
    }
    let rate = if request.sound { sound_rate(world) } else { None };
    let sound = rate.map(|rate| SoundSpec {
        rate: if SOUND_RATES.contains(&rate) { rate } else { SOUND_RATE },
    });

    if let Some(folder) = request.path.parent()
        && !folder.as_os_str().is_empty()
    {
        std::fs::create_dir_all(folder)
            .map_err(|error| refused(format!("{} could not be made: {error}", folder.display())))?;
    }

    let mut recordings = world.get_resource_or_init::<Recordings>();
    let id = recordings.next;
    recordings.next += 1;
    let finished = recordings.finished.clone();

    let failed = Arc::new(Mutex::new(None));
    let (to_thread, from_engine) = sync_channel(QUEUED);
    let (ready, opened) = sync_channel(1);
    let thread_failed = failed.clone();
    let path = request.path.clone();
    let made_at = rate.unwrap_or(SOUND_RATE);
    std::thread::Builder::new()
        .name("abyss video".into())
        .spawn(move || {
            encode(id, path, spec, sound, made_at, &from_engine, &ready, &finished, &thread_failed);
        })
        .map_err(|error| refused(format!("the video's thread could not start: {error}")))?;
    opened.recv().map_err(|_| refused("the video's thread ended before it opened".into()))??;

    let clock_was = if request.steady {
        let was = world.remove_resource::<TimeUpdateStrategy>();
        let picture = Duration::from_nanos(1_000_000_000 / u64::from(request.fps));
        world.insert_resource(TimeUpdateStrategy::ManualDuration(picture));
        was.or(Some(TimeUpdateStrategy::Automatic))
    } else {
        None
    };
    if request.sound {
        listen(world, true);
    }
    if request.steady {
        step_sound(world, true);
    }

    world.resource_mut::<Recordings>().now = Some(Recording {
        id,
        source,
        rows: size.y,
        spec,
        steady: request.steady,
        sound: request.sound,
        rate: made_at,
        asked: 0,
        clock: Duration::ZERO,
        read_at: None,
        made: 0,
        due: None,
        reading: 0,
        stopped: None,
        heard: Vec::new(),
        clock_was,
        to_thread: Some(to_thread),
        failed,
    });
    Ok(id)
}

/// Stops the video being recorded: no picture is kept from now on, and its file is finished once
/// those on their way have been written. Nothing where none is.
pub fn stop(world: &mut World) {
    let Some(mut recordings) = world.get_resource_mut::<Recordings>() else {
        return;
    };
    let Some(recording) = recordings.now.as_mut() else {
        return;
    };
    if recording.stopped.is_some() {
        return;
    }
    recording.stopped = Some(Instant::now());
    let (steady, sound, clock_was) =
        (recording.steady, recording.sound, recording.clock_was.take());

    if let Some(was) = clock_was {
        world.insert_resource(was);
    }
    if steady {
        step_sound(world, false);
    }
    if sound {
        // What it heard up to now is the video's, the rest of it nobody's.
        let mut heard = Vec::new();
        take_heard(world, &mut heard);
        listen(world, false);
        if let Some(recording) = world.resource_mut::<Recordings>().now.as_mut() {
            recording.heard.extend(heard);
        }
    }
}

/// The rate the game's sound is made at, where it has sound.
fn sound_rate(world: &mut World) -> Option<u32> {
    #[cfg(feature = "audio")]
    return world.get_non_send_mut::<AudioOutput>().map(|mut audio| audio.rate());
    #[cfg(not(feature = "audio"))]
    {
        let _ = world;
        None
    }
}

/// Starts copying the game's sound as it is made, or stops.
fn listen(world: &mut World, on: bool) {
    #[cfg(feature = "audio")]
    if let Some(mut audio) = world.get_non_send_mut::<AudioOutput>() {
        audio.listen(on);
    }
    #[cfg(not(feature = "audio"))]
    let _ = (world, on);
}

/// Adds the game's sound copied since it was last taken to `out`.
fn take_heard(world: &mut World, out: &mut Vec<[f32; 2]>) {
    #[cfg(feature = "audio")]
    if let Some(mut audio) = world.get_non_send_mut::<AudioOutput>() {
        audio.take_heard(out);
    }
    #[cfg(not(feature = "audio"))]
    let _ = (world, out);
}

/// Has the game's sound made a frame at a time, as a steady video makes it, or no longer: in the
/// editor alone, whose output the engine fills (`crate::audio`).
fn step_sound(world: &mut World, stepped: bool) {
    #[cfg(feature = "editor")]
    if let Some(mut audio) = world.get_non_send_mut::<AudioOutput>() {
        audio.set_stepped(stepped, stepped);
    }
    #[cfg(not(feature = "editor"))]
    let _ = (world, stepped);
}

/// Whether a video is being recorded, and how many seconds of it have been kept.
pub fn state(world: &World) -> (State, f64) {
    let Some(recording) = world.get_resource::<Recordings>().and_then(|r| r.now.as_ref()) else {
        return (State::Idle, 0.0);
    };
    let state = if recording.stopped.is_some() { State::Finishing } else { State::Recording };
    #[allow(clippy::cast_precision_loss, reason = "hours of pictures")]
    let seconds = recording.asked as f64 / f64::from(recording.spec.fps);
    (state, seconds)
}

/// The oldest video written since this was last asked, or `None` where none has been.
pub fn take_finished(world: &World) -> Option<Finished> {
    let recordings = world.get_resource::<Recordings>()?;
    recordings.finished.lock().unwrap_or_else(PoisonError::into_inner).pop_front()
}

/// What [`take_finished`] would take, left to be taken: the oldest is the one it takes next, as
/// the thread adds each behind the others.
pub fn next_finished(world: &World) -> Option<Finished> {
    let recordings = world.get_resource::<Recordings>()?;
    recordings.finished.lock().unwrap_or_else(PoisonError::into_inner).front().cloned()
}

/// Takes each ask for a copy of the Game view away the frame after it was made: made in `Last`, it
/// was taken into the render world as that frame ended, and Bevy copies what is asked of it as it
/// is taken there (bevy_render 0.20.1, `src/gpu_readback.rs:294-365`), so each asks for one copy.
fn ask_once(mut commands: Commands, asked: Query<Entity, (With<Asked>, With<Readback>)>) {
    for entity in &asked {
        commands.entity(entity).remove::<Readback>();
    }
}

/// A copy of the Game view is back: handed to the thread as the picture it was asked for.
fn copied(
    mut copy: On<ReadbackComplete>,
    asked: Query<&Asked>,
    mut recordings: ResMut<Recordings>,
    mut commands: Commands,
) {
    let entity = copy.event().entity;
    let Ok(ask) = asked.get(entity) else {
        return;
    };
    commands.entity(entity).despawn();
    let Some(recording) = recordings.now.as_mut().filter(|recording| recording.id == ask.recording)
    else {
        return;
    };
    recording.reading = recording.reading.saturating_sub(1);

    let bytes = std::mem::take(&mut copy.event_mut().data);
    let stride = bytes.len() / (recording.rows as usize).max(1);
    let message = if stride >= recording.spec.width as usize * 4 {
        Message::Picture { index: ask.index, bytes, stride, bgra: false }
    } else {
        // A copy of a picture of another size: the one before it again.
        Message::Repeat { from: ask.index, to: ask.index + 1 }
    };
    send(recording, message);
}

/// A screenshot of a built game's window is back: handed to the thread as the picture it was asked
/// for, or the one before again where the window has changed size since the video started or its
/// colors are in a form the encoders do not take.
fn window_copied(
    mut copy: On<ScreenshotCaptured>,
    asked: Query<&Asked>,
    mut recordings: ResMut<Recordings>,
) {
    let Ok(ask) = asked.get(copy.event().entity) else {
        return;
    };
    let Some(recording) = recordings.now.as_mut().filter(|recording| recording.id == ask.recording)
    else {
        return;
    };
    recording.reading = recording.reading.saturating_sub(1);
    let Source::Window(_, size) = recording.source else {
        return;
    };

    let image = &mut copy.event_mut().image;
    let order = match image.texture_descriptor.format {
        TextureFormat::Rgba8Unorm | TextureFormat::Rgba8UnormSrgb => Some(false),
        TextureFormat::Bgra8Unorm | TextureFormat::Bgra8UnormSrgb => Some(true),
        _ => None,
    };
    let message = match (order, image.data.take()) {
        (Some(bgra), Some(bytes)) if image.size() == size => {
            Message::Picture { index: ask.index, bytes, stride: size.x as usize * 4, bgra }
        }
        _ => Message::Repeat { from: ask.index, to: ask.index + 1 },
    };
    send(recording, message);
}

/// Hands the thread `message`, waiting while it is behind, and gives the video up where it has
/// stopped or is stuck.
fn send(recording: &mut Recording, message: Message) {
    let Some(to_thread) = &recording.to_thread else {
        return;
    };
    let started = Instant::now();
    let mut message = message;
    loop {
        match to_thread.try_send(message) {
            Ok(()) => return,
            Err(std::sync::mpsc::TrySendError::Full(back)) if started.elapsed() < STUCK => {
                message = back;
                std::thread::sleep(Duration::from_millis(1));
            }
            Err(_) => {
                recording.to_thread = None;
                let mut failed = recording.failed.lock().unwrap_or_else(PoisonError::into_inner);
                failed.get_or_insert_with(|| "the video's thread stopped taking pictures".into());
                return;
            }
        }
    }
}

/// Each frame: asks for the picture the frame is, makes or takes the sound that goes with it, and
/// holds a steady video's frame to its rate; or, stopped, finishes it once its pictures are in.
fn keep(world: &mut World) {
    let playing =
        world.get_resource::<GamePlay>().is_none_or(|play| play.mode() == GameMode::Playing);
    let Some(recordings) = world.get_resource_mut::<Recordings>() else {
        return;
    };
    let recordings = recordings.into_inner();
    let Some(recording) = recordings.now.as_mut() else {
        return;
    };

    if let Some(stopped) = recording.stopped {
        let heard = std::mem::take(&mut recording.heard);
        if !heard.is_empty() {
            send(recording, Message::Sound(heard));
        }
        // A copy Bevy never gave back is not waited for long.
        if recording.reading == 0 || stopped.elapsed() > GIVEN_UP {
            // Let go of the thread's queue, which ends it once it has written what is in it.
            recording.to_thread = None;
            recordings.now = None;
        }
        return;
    }

    let asked = picture_now(recording, playing).map(|index| {
        recording.reading += 1;
        recording.asked = index + 1;
        (recording.id, recording.source.clone(), index, recording.steady)
    });

    if let Some((id, source, index, steady)) = asked {
        let ask = (Asked { recording: id, index }, EngineOwned, Name::new("Video picture"));
        match source {
            Source::View(view) => {
                world.spawn((Readback::texture(view), ask));
            }
            Source::Window(window, _) => {
                world.spawn((Screenshot::window(window), ask)).observe(window_copied);
            }
        }
        if steady {
            make_sound(world);
            hold(world);
        }
    }
    take_sound(world, playing);
}

/// The number of the picture this frame is, if it is one: the next at a steady rate; as it plays,
/// the one its time falls in, the pictures it skipped the one before again, and none where it falls
/// in the last's. None while the game is paused, its clock standing still.
fn picture_now(recording: &mut Recording, playing: bool) -> Option<u64> {
    let now = Instant::now();
    let since = recording.read_at.map_or(Duration::ZERO, |at| now - at);
    recording.read_at = Some(now);
    if !playing {
        recording.due = None;
        return None;
    }
    if recording.steady {
        return Some(recording.asked);
    }

    recording.clock += since;
    let (index, skipped) = slot(recording.clock, recording.spec.fps, recording.asked)?;
    if let Some((from, to)) = skipped {
        send(recording, Message::Repeat { from, to });
    }
    Some(index)
}

/// As it plays: the picture a frame at `clock` is, `asked` having been asked for so far, and the
/// pictures it skipped, which are the one before them again; none where it falls in the last's.
fn slot(clock: Duration, fps: u32, asked: u64) -> Option<(u64, Option<(u64, u64)>)> {
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss, reason = "hours of pictures")]
    let index = (clock.as_secs_f64() * f64::from(fps)) as u64;
    if asked > 0 && index < asked {
        return None;
    }
    Some((index, (index > asked).then_some((asked, index))))
}

/// At a steady rate: makes as much of the game's sound as the pictures asked for so far last, in
/// the editor, whose output the engine fills.
#[cfg(not(feature = "editor"))]
fn make_sound(_world: &mut World) {}

/// At a steady rate: makes as much of the game's sound as the pictures asked for so far last, in
/// the editor, whose output the engine fills.
#[cfg(feature = "editor")]
fn make_sound(world: &mut World) {
    let Some(recording) = world.resource::<Recordings>().now.as_ref().map(|now| {
        (u64::from(now.rate) * now.asked / u64::from(now.spec.fps), now.made, now.sound)
    }) else {
        return;
    };
    let (wanted, mut made, sound) = recording;
    if !sound {
        return;
    }
    if let Some(mut audio) = world.get_non_send_mut::<AudioOutput>() {
        while made < wanted {
            made += audio.step() as u64;
        }
    }
    if let Some(now) = world.resource_mut::<Recordings>().now.as_mut() {
        now.made = made;
    }
}

/// Hands the thread the game's sound heard since the last frame; while the game is paused, lets go
/// of it, as of its pictures. Its track goes on as its sounds are paused (kira 0.12.5,
/// `src/track/sub.rs:170-173`, a track not paused itself), so what is heard then is the pause's
/// silence, which would put the sound after it ahead of its pictures by as long.
fn take_sound(world: &mut World, playing: bool) {
    let mut heard = Vec::new();
    take_heard(world, &mut heard);
    if heard.is_empty() || !playing {
        return;
    }
    if let Some(recording) = world.resource_mut::<Recordings>().now.as_mut() {
        send(recording, Message::Sound(heard));
    }
}

/// At a steady rate: holds the frame until its picture's time has passed since the last, so the
/// game plays at its own speed where the machine keeps up.
fn hold(world: &mut World) {
    let Some(recording) = world.resource_mut::<Recordings>().into_inner().now.as_mut() else {
        return;
    };
    let every = Duration::from_secs_f64(1.0 / f64::from(recording.spec.fps));
    let now = Instant::now();
    let due = recording.due.unwrap_or(now);
    if due > now {
        std::thread::sleep(due - now);
    }
    // Behind by more than a picture, it starts again from now rather than hurrying to catch up.
    recording.due = Some(if now > due + every { now + every } else { due + every });
}

/// The thread: opens the file, writes what it is handed - pictures in their order, a picture
/// repeated where it is told, sound as it comes - and finishes it once the engine lets go.
#[allow(clippy::too_many_arguments, reason = "what the thread is given, once")]
fn encode(
    id: u32,
    path: PathBuf,
    spec: VideoSpec,
    sound: Option<SoundSpec>,
    rate: u32,
    from_engine: &Receiver<Message>,
    ready: &SyncSender<AbyssResult<()>>,
    finished: &Arc<Mutex<VecDeque<Finished>>>,
    failed: &Arc<Mutex<Option<String>>>,
) {
    #[cfg(any(windows, target_os = "macos", target_os = "ios", target_os = "linux"))]
    let opened = super::VideoWriter::create(&path, spec, sound);
    #[cfg(not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")))]
    let opened: AbyssResult<()> = Err(AbyssError::InvalidRecording(
        "videos are recorded on Windows, macOS, iOS and Linux alone".into(),
    ));
    #[cfg(not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")))]
    let _ = (spec, sound, rate);

    let mut writer = match opened {
        Ok(writer) => {
            let _ = ready.send(Ok(()));
            writer
        }
        Err(error) => {
            let _ = ready.send(Err(error));
            return;
        }
    };

    #[cfg(any(windows, target_os = "macos", target_os = "ios", target_os = "linux"))]
    {
        let mut resample = sound.filter(|sound| sound.rate != rate).map(|_| Resample::new(rate));
        let mut waiting: BTreeMap<u64, Option<(Vec<u8>, usize)>> = BTreeMap::new();
        let mut last: Option<(Vec<u8>, usize)> = None;
        let mut next = 0u64;
        let mut error: Option<String> = None;
        let fail = |result: AbyssResult<()>, error: &mut Option<String>| {
            if let Err(why) = result {
                error.get_or_insert(why.to_string());
            }
        };

        for message in from_engine {
            match message {
                Message::Picture { index, mut bytes, stride, bgra } => {
                    if bgra {
                        for pixel in bytes.as_chunks_mut::<4>().0 {
                            pixel.swap(0, 2);
                        }
                    }
                    waiting.insert(index, Some((bytes, stride)));
                }
                Message::Repeat { from, to } => {
                    for index in from..to {
                        waiting.entry(index).or_insert(None);
                    }
                }
                Message::Sound(frames) => {
                    let frames = match resample.as_mut() {
                        Some(resample) => resample.run(&frames, SOUND_RATE),
                        None => frames,
                    };
                    if error.is_none() {
                        fail(writer.sound(&frames), &mut error);
                    }
                }
            }
            while let Some(picture) = waiting.remove(&next) {
                if let Some(picture) = picture {
                    last = Some(picture);
                }
                if let (Some((bytes, stride)), None) = (&last, &error) {
                    fail(writer.picture(bytes, *stride), &mut error);
                }
                next += 1;
            }
        }

        let error = error.or_else(|| failed.lock().unwrap_or_else(PoisonError::into_inner).take());
        let pictures = writer.pictures();
        // Where it was written, which a writer may name another way: a WebM's own extension.
        let path = writer.path().to_path_buf();
        let error = match (error, writer.finish()) {
            (Some(why), _) | (None, Err(AbyssError::InvalidRecording(why))) => Some(why),
            (None, Err(other)) => Some(other.to_string()),
            (None, Ok(())) => None,
        };
        if let Some(why) = &error {
            bevy_log::warn!("The video {} was not written: {why}", path.display());
        }
        finished.lock().unwrap_or_else(PoisonError::into_inner).push_back(Finished {
            id,
            path,
            pictures,
            failed: error,
        });
    }
    #[cfg(not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")))]
    let _ = (&mut writer, from_engine, finished, failed, id, path);
}

/// Sound at one rate brought to another, a run at a time, each frame between two of the source's
/// a line between them: for an output at a rate the encoder does not take, 96 kHz say.
#[cfg_attr(
    not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")),
    allow(dead_code, reason = "videos are encoded on Windows, macOS, iOS and Linux alone")
)]
struct Resample {
    from: u32,
    /// Where the next frame made falls among the source's, the last of the run before at 0.
    at: f64,
    last: [f32; 2],
}

#[cfg_attr(
    not(any(windows, target_os = "macos", target_os = "ios", target_os = "linux")),
    allow(dead_code, reason = "videos are encoded on Windows, macOS, iOS and Linux alone")
)]
impl Resample {
    fn new(from: u32) -> Self {
        Self { from, at: 1.0, last: [0.0; 2] }
    }

    fn run(&mut self, frames: &[[f32; 2]], to: u32) -> Vec<[f32; 2]> {
        let step = f64::from(self.from) / f64::from(to);
        let mut out = Vec::with_capacity((frames.len() as f64 / step) as usize + 1);
        // The run with the last frame of the one before ahead of it, at 0.
        let source = |index: usize| if index == 0 { self.last } else { frames[index - 1] };
        while self.at < frames.len() as f64 {
            let index = self.at.floor() as usize;
            let part = (self.at - index as f64) as f32;
            let (a, b) = (source(index), source(index + 1));
            out.push([a[0] + (b[0] - a[0]) * part, a[1] + (b[1] - a[1]) * part]);
            self.at += step;
        }
        self.at -= frames.len() as f64;
        if let Some(&last) = frames.last() {
            self.last = last;
        }
        out
    }
}
