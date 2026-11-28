//! What each frame's time went to on the engine's side, for the editor's Profiler: how long each of
//! Bevy's main schedules took, how much of that the host's frame and fixed steps were - its C# -
//! and how long the render thread took over the frame it drew, in parts.
//!
//! A mark is put between each two of the main schedules ([`MainScheduleOrder`]), and around them:
//! a schedule of one system, on the single-threaded executor, which notes the time. The render
//! thread has marks of its own between the parts of its `Render` schedule, the window's wait for
//! the display one of them. The marks are there from the start, as the order of the main schedules
//! cannot be changed while they run, which is when the host asks; while nothing records, each
//! returns at once. Only the editor's library has them (the `editor` feature): a game's executable
//! is built without.
//!
//! Records are kept until the host reads them, the most recent [`KEPT`] of each kind; a frame's is
//! finished as the next one starts, and the render thread's as it finishes drawing it, a frame or
//! two later.

use std::collections::VecDeque;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::Instant;

use bevy_app::{App, MainScheduleOrder};
use bevy_diagnostic::FrameCount;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::{InternedScheduleLabel, ScheduleLabel, SingleThreadedExecutor};

/// How many of Bevy's main schedules a frame's record times each of; any after them are timed as
/// the last.
pub const MAX_STAGES: usize = 16;

/// The parts the render thread's time is told in; see [`RENDER_PARTS`].
pub const RENDER_PART_COUNT: usize = 5;

/// What each part of the render thread's time is called, in order: up to the window's next image,
/// the wait for it, then the frame's draws worked out, drawn and presented, and what is put away
/// after.
pub const RENDER_PARTS: [&str; RENDER_PART_COUNT] = [
    "Assets and views",
    "Window (waits for the display)",
    "Queue, sort and prepare",
    "Draw, submit and present",
    "Cleanup",
];

/// How many records of each kind are kept before the oldest goes.
pub const KEPT: usize = 600;

/// A frame of the main thread's, as the engine timed it: its number (Bevy's [`FrameCount`] as it
/// started), when it started and how long it took, to the next one's start, and of that how long
/// each main schedule took, and how long the host's frame and fixed steps took within them. Times
/// in nanoseconds, from when recording started.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ProfiledFrame {
    /// Its number.
    pub frame: u64,
    /// When it started.
    pub started_ns: u64,
    /// How long it took.
    pub total_ns: u64,
    /// How long the host's frame took.
    pub host_ns: u64,
    /// How long the host's fixed steps took, together.
    pub fixed_host_ns: u64,
    /// How many fixed steps it took.
    pub fixed_steps: u32,
    /// How many of `stages_ns` are its schedules'.
    pub stage_count: u32,
    /// How long each main schedule took, in [`stage_names`]'s order.
    pub stages_ns: [u64; MAX_STAGES],
}

/// The render thread's drawing of a frame, as the engine timed it: the frame it draws, when it
/// started and how long it took, and how long each of [`RENDER_PARTS`] took.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ProfiledRender {
    /// The frame it draws.
    pub frame: u64,
    /// When it started.
    pub started_ns: u64,
    /// How long it took.
    pub total_ns: u64,
    /// How long each part took.
    pub parts_ns: [u64; RENDER_PART_COUNT],
}

/// The engine's profile, shared by the main world and the render world.
#[derive(Resource, Clone, Default)]
pub struct Profile(Arc<Shared>);

#[derive(Default)]
struct Shared {
    recording: AtomicBool,
    state: Mutex<State>,
}

#[derive(Default)]
struct State {
    /// When recording started: what every time is from.
    epoch: Option<Instant>,
    /// The frame being timed, and when its last mark was.
    frame: Option<(ProfiledFrame, Instant)>,
    frames: VecDeque<ProfiledFrame>,
    /// The drawing being timed, and when its last mark was.
    render: Option<(ProfiledRender, Instant)>,
    renders: VecDeque<ProfiledRender>,
    /// The main schedules' names, as the marks are between them.
    stages: Vec<String>,
}

impl Profile {
    fn state(&self) -> MutexGuard<'_, State> {
        // A mark that panicked holding the lock left nothing half written that matters: times.
        self.0.state.lock().unwrap_or_else(std::sync::PoisonError::into_inner)
    }

    fn recording(&self) -> bool {
        self.0.recording.load(Ordering::Relaxed)
    }

    /// The main thread's mark `index`: the frame's start at zero, the end of the schedule before it
    /// after that.
    fn mark(&self, index: usize, frame: u64) {
        if !self.recording() {
            return;
        }

        let now = Instant::now();
        let mut state = self.state();
        let epoch = *state.epoch.get_or_insert(now);
        if index == 0 {
            if let Some((mut done, _)) = state.frame.take() {
                done.total_ns = since(epoch, now).saturating_sub(done.started_ns);
                keep(&mut state.frames, done);
            }

            let stage_count = state.stages.len().min(MAX_STAGES) as u32;
            let started = ProfiledFrame {
                frame,
                started_ns: since(epoch, now),
                stage_count,
                ..ProfiledFrame::default()
            };
            state.frame = Some((started, now));
        } else if let Some((timed, last)) = state.frame.as_mut() {
            let at = (index - 1).min(MAX_STAGES - 1);
            timed.stages_ns[at] += nanos(now.duration_since(*last));
            *last = now;
        }
    }

    /// The render thread's mark `index`: the drawing's start at zero, the end of each part after
    /// that, and its end after the last.
    fn render_mark(&self, index: usize, frame: u64) {
        if !self.recording() {
            return;
        }

        let now = Instant::now();
        let mut state = self.state();
        let epoch = *state.epoch.get_or_insert(now);
        if index == 0 {
            let started = ProfiledRender {
                frame,
                started_ns: since(epoch, now),
                ..ProfiledRender::default()
            };
            state.render = Some((started, now));
            return;
        }

        let finished = index == RENDER_PART_COUNT;
        if let Some((timed, last)) = state.render.as_mut() {
            timed.parts_ns[index - 1] += nanos(now.duration_since(*last));
            *last = now;
        }

        if finished && let Some((mut done, _)) = state.render.take() {
            done.total_ns = since(epoch, now).saturating_sub(done.started_ns);
            keep(&mut state.renders, done);
        }
    }

    /// Counts `took` of the host's into the frame being timed: its frame, or one of its fixed steps.
    fn host(&self, took: std::time::Duration, fixed: bool) {
        if !self.recording() {
            return;
        }

        let mut state = self.state();
        if let Some((timed, _)) = state.frame.as_mut() {
            if fixed {
                timed.fixed_host_ns += nanos(took);
                timed.fixed_steps += 1;
            } else {
                timed.host_ns += nanos(took);
            }
        }
    }
}

fn since(epoch: Instant, now: Instant) -> u64 {
    nanos(now.duration_since(epoch))
}

fn nanos(took: std::time::Duration) -> u64 {
    u64::try_from(took.as_nanos()).unwrap_or(u64::MAX)
}

fn keep<T>(kept: &mut VecDeque<T>, record: T) {
    if kept.len() == KEPT {
        kept.pop_front();
    }
    kept.push_back(record);
}

/// A mark between two of the main schedules: the number of those before it.
#[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
struct Mark(usize);

/// What a main schedule is called in the profile: its label, the game's own Rust schedules said so.
fn stage_name(label: InternedScheduleLabel) -> String {
    let name = format!("{label:?}");
    match name.strip_prefix("GameStep(").and_then(|inner| inner.strip_suffix(')')) {
        Some(inner) => format!("{inner} (the game's Rust)"),
        None => name,
    }
}

/// Puts the profile's marks into an app about to run: between and around its main schedules, and
/// in its render thread's `Render` schedule where it draws. Called once every plugin is in, as the
/// order of the main schedules is then what it will be.
pub fn install(app: &mut App) {
    let profile = Profile::default();
    app.insert_resource(profile.clone());

    let Some(labels) =
        app.world().get_resource::<MainScheduleOrder>().map(|order| order.labels.clone())
    else {
        return;
    };

    // A mark before each schedule and one after the last, the last schedules past MAX_STAGES timed
    // as one.
    let mut marked = Vec::with_capacity(labels.len() * 2 + 1);
    for (index, label) in labels.iter().enumerate() {
        if index < MAX_STAGES {
            marked.push(Mark(index).intern());
        }
        marked.push(*label);
    }
    let last = labels.len().min(MAX_STAGES);
    marked.push(Mark(last).intern());

    let mut stages: Vec<String> =
        labels.iter().take(MAX_STAGES).map(|label| stage_name(*label)).collect();
    if labels.len() > MAX_STAGES
        && let Some(final_stage) = stages.last_mut()
    {
        final_stage.push_str(" and after");
    }
    profile.state().stages = stages;

    for index in 0..=last {
        app.add_systems(
            Mark(index),
            move |profile: Res<Profile>, count: Option<Res<FrameCount>>| {
                profile.mark(index, count.map_or(0, |count| u64::from(count.0)));
            },
        );
        app.edit_schedule(Mark(index), |schedule| {
            schedule.set_executor(SingleThreadedExecutor::new());
        });
    }

    if let Some(mut order) = app.world_mut().get_resource_mut::<MainScheduleOrder>() {
        order.labels = marked;
    }

    install_render(app, profile);
}

fn install_render(app: &mut App, profile: Profile) {
    use bevy_render::renderer::render_system;
    use bevy_render::view::prepare_windows;
    use bevy_render::{Render, RenderApp, RenderSystems};

    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.insert_resource(profile);

    let mark = |index: usize| {
        move |profile: Res<Profile>, count: Option<Res<FrameCount>>| {
            profile.render_mark(index, count.map_or(0, |count| u64::from(count.0)));
        }
    };
    render.add_systems(
        Render,
        (
            mark(0).before(RenderSystems::ExtractCommands),
            mark(1).in_set(RenderSystems::PrepareViews).before(prepare_windows),
            mark(2).in_set(RenderSystems::PrepareViews).after(prepare_windows),
            mark(3).in_set(RenderSystems::Render).before(render_system),
            mark(4).in_set(RenderSystems::Render).after(render_system),
            mark(5).after(RenderSystems::PostCleanup),
        ),
    );
}

/// Counts what a call into the host took into the frame being timed; nothing for a world with no
/// profile, or while nothing records.
pub fn host(world: &World, took: std::time::Duration, fixed: bool) {
    if let Some(profile) = world.get_resource::<Profile>() {
        profile.host(took, fixed);
    }
}

/// Starts recording, everything kept before forgotten, or stops it; nothing for a world with no
/// profile.
pub fn set_recording(world: &World, recording: bool) {
    let Some(profile) = world.get_resource::<Profile>() else {
        return;
    };

    if recording && !profile.recording() {
        let mut state = profile.state();
        state.epoch = None;
        state.frame = None;
        state.frames.clear();
        state.render = None;
        state.renders.clear();
    }
    profile.0.recording.store(recording, Ordering::Relaxed);
}

/// Whether the world is recording.
pub fn recording(world: &World) -> bool {
    world.get_resource::<Profile>().is_some_and(Profile::recording)
}

/// The number of the frame being timed, if one is.
pub fn current_frame(world: &World) -> Option<u64> {
    let profile = world.get_resource::<Profile>()?;
    profile.state().frame.as_ref().map(|(timed, _)| timed.frame)
}

/// Takes up to `most` of the frames timed and not taken yet, oldest first.
pub fn take_frames(world: &World, most: usize) -> Vec<ProfiledFrame> {
    let Some(profile) = world.get_resource::<Profile>() else {
        return Vec::new();
    };
    let mut state = profile.state();
    let count = most.min(state.frames.len());
    state.frames.drain(..count).collect()
}

/// Takes up to `most` of the render thread's drawings timed and not taken yet, oldest first.
pub fn take_renders(world: &World, most: usize) -> Vec<ProfiledRender> {
    let Some(profile) = world.get_resource::<Profile>() else {
        return Vec::new();
    };
    let mut state = profile.state();
    let count = most.min(state.renders.len());
    state.renders.drain(..count).collect()
}

/// What each of a frame's `stages_ns` is: its main schedule's name, in order.
pub fn stage_names(world: &World) -> Vec<String> {
    world
        .get_resource::<Profile>()
        .map(|profile| profile.state().stages.clone())
        .unwrap_or_default()
}

#[cfg(test)]
mod tests {
    use super::*;
    use bevy_app::{First, Last, Update};
    use std::time::Duration;

    /// An app of Bevy's main schedules with the profile's marks, and a frame count Last moves on.
    fn profiled() -> App {
        let mut app = App::new();
        app.add_plugins(bevy_diagnostic::FrameCountPlugin);
        install(&mut app);
        app
    }

    /// Nothing is kept while nothing records; once it does, each frame finished is kept, numbered,
    /// its schedules timed under their names, and how long it took counted to the next one's start.
    #[test]
    fn a_frame_is_timed_schedule_by_schedule_once_recording_starts() {
        let mut app = profiled();
        app.add_systems(Update, || std::thread::sleep(Duration::from_millis(3)));

        app.update();
        assert!(take_frames(app.world(), 10).is_empty(), "nothing while not recording");
        assert_eq!(current_frame(app.world()), None);

        set_recording(app.world(), true);
        for _ in 0..3 {
            app.update();
        }

        let names = stage_names(app.world());
        assert!(names.iter().any(|name| name == "First"), "{names:?}");
        let update = names.iter().position(|name| name == "Update").expect("Update is timed");
        let last = names.iter().position(|name| name == "Last").expect("Last is timed");
        assert!(update < last, "in the order they run: {names:?}");

        let frames = take_frames(app.world(), 10);
        assert_eq!(frames.len(), 2, "the third is still being timed");
        assert_eq!(frames[1].frame, frames[0].frame + 1);
        assert_eq!(frames[0].stage_count as usize, names.len());
        assert!(frames[0].stages_ns[update] >= 3_000_000, "Update slept 3 ms: {:?}", frames[0]);
        let schedules: u64 = frames[0].stages_ns.iter().sum();
        assert!(frames[0].total_ns >= schedules, "the frame is at least its schedules");
        assert_eq!(frames[1].started_ns, frames[0].started_ns + frames[0].total_ns);
        assert!(take_frames(app.world(), 10).is_empty(), "taken once");
        assert!(current_frame(app.world()).is_some());

        set_recording(app.world(), false);
        app.update();
        assert!(take_frames(app.world(), 10).is_empty(), "nothing once it stops");
    }

    /// What the host's calls take is counted into the frame they are in, its fixed steps apart,
    /// and only while recording.
    #[test]
    fn the_hosts_calls_are_counted_into_their_frame() {
        let mut app = profiled();
        app.add_systems(First, |world: &mut World| host(world, Duration::from_micros(400), true));
        app.add_systems(Update, |world: &mut World| host(world, Duration::from_micros(900), false));
        app.add_systems(Last, |world: &mut World| host(world, Duration::from_micros(200), true));

        app.update();
        set_recording(app.world(), true);
        app.update();
        app.update();

        let frames = take_frames(app.world(), 10);
        assert_eq!(frames.len(), 1);
        assert_eq!(frames[0].host_ns, 900_000);
        assert_eq!(frames[0].fixed_host_ns, 600_000);
        assert_eq!(frames[0].fixed_steps, 2);
    }

    /// Starting to record again forgets what was kept; only the most recent KEPT frames are kept.
    #[test]
    fn what_is_kept_is_bounded_and_forgotten_as_recording_starts_again() {
        let mut app = profiled();
        set_recording(app.world(), true);
        for _ in 0..(KEPT + 5) {
            app.update();
        }

        let frames = take_frames(app.world(), KEPT * 2);
        assert_eq!(frames.len(), KEPT);
        assert_eq!(frames[1].frame, frames[0].frame + 1, "the most recent, in order");

        app.update();
        app.update();
        set_recording(app.world(), false);
        set_recording(app.world(), true);
        assert!(take_frames(app.world(), 10).is_empty(), "forgotten");
    }

    /// The render thread's marks time its parts and finish its record at the last; a mark out of
    /// order, before its start, counts nothing.
    #[test]
    fn a_drawing_is_timed_part_by_part() {
        let profile = Profile::default();
        profile.0.recording.store(true, Ordering::Relaxed);

        profile.render_mark(3, 7);
        assert!(profile.state().render.is_none(), "no drawing started");
        for index in 0..=RENDER_PART_COUNT {
            profile.render_mark(index, 41);
            std::thread::sleep(Duration::from_millis(1));
        }

        let renders: Vec<ProfiledRender> = profile.state().renders.drain(..).collect();
        assert_eq!(renders.len(), 1);
        assert_eq!(renders[0].frame, 41);
        assert!(renders[0].parts_ns.iter().all(|&part| part >= 1_000_000), "{:?}", renders[0]);
        // Each part measured on its own: the whole within a microsecond of them.
        let parts: u64 = renders[0].parts_ns.iter().sum();
        assert!(renders[0].total_ns.abs_diff(parts) < 1_000, "{:?}", renders[0]);
    }
}
