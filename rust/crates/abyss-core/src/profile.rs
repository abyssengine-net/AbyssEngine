//! What each frame's time went to, for the Profiler: how long each of Bevy's main schedules took,
//! how much of that the host's frame and fixed steps (its C#) took, how long the render thread
//! took over the frame it drew, in parts, and with the `profiler` feature each of Bevy's systems by
//! name (see `systems`) and, where the host asks, the GPU's time by camera and by pass (see `gpu`).
//!
//! A mark is placed between each two main schedules ([`MainScheduleOrder`]), and around them: a
//! one-system schedule, on the single-threaded executor, that records the time. The render thread
//! has its own marks between the parts of its `Render` schedule, the window's wait for the display
//! among them. The marks exist from the start, since the main schedules' order cannot change while
//! they run, which is when the host asks; while nothing records, each returns at once. Only a
//! library built with the `profiler` feature has them: the editor's, and a game's executable whose
//! build profile asks for the Profiler.
//!
//! What is recorded is told as a stream of records (see `stream`), the same whether the editor
//! reads its own engine's or a built game's: a frame's record once the next frame starts, the
//! render thread's once it finishes drawing, a frame or two later, and the host's own records of
//! its side of each frame, which it writes and the engine passes on as they are. Records wait until
//! the host takes them, the oldest let go past [`stream::KEPT`].

#[cfg(feature = "profiler")]
mod gpu;
mod stream;
#[cfg(feature = "profiler")]
pub(crate) mod systems;
#[cfg(test)]
mod tests;

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, MutexGuard};

use bevy_app::{App, MainScheduleOrder};
use bevy_diagnostic::FrameCount;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::{InternedScheduleLabel, ScheduleLabel, SingleThreadedExecutor};
use bevy_platform::time::Instant;

use stream::{Body, Stream};
pub use stream::{Taken, kind};

/// How many of Bevy's main schedules are timed apart; any after them are timed as the last.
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

/// What the main thread's systems that run between one frame's schedules and the next's are told
/// under: Bevy's extraction of what the render world draws.
pub const EXTRACT: &str = "Extract";

/// The engine's profile, shared by the main world and the render world.
#[derive(Resource, Clone, Default)]
pub struct Profile(Arc<Shared>);

#[derive(Default)]
struct Shared {
    recording: AtomicBool,
    /// Whether the host asks for the GPU's time while recording.
    gpu_wanted: AtomicBool,
    /// Whether the device the world draws with can tell the GPU's time.
    #[cfg(feature = "profiler")]
    gpu_able: AtomicBool,
    state: Mutex<State>,
}

#[derive(Default)]
struct State {
    /// When recording started: what every time is from.
    epoch: Option<Instant>,
    /// How many times recording started, which the host's records are told against.
    session: u32,
    /// The frame being timed.
    frame: Option<TimedFrame>,
    /// The drawing being timed.
    render: Option<TimedRender>,
    /// The main schedules' names, as the marks are between them.
    stages: Vec<String>,
    stream: Stream,
    /// Bevy's systems timed and not yet told, and which are the render world's.
    #[cfg(feature = "profiler")]
    systems: systems::Pending,
    /// What the GPU's records are told from.
    #[cfg(feature = "profiler")]
    gpu: gpu::Pending,
}

/// A frame of the main thread's being timed: when it started and its last mark was, the host's
/// calls counted into it, and each main schedule's time and the spans it ran in.
struct TimedFrame {
    frame: u64,
    started: Instant,
    last: Instant,
    host_ns: u64,
    fixed_host_ns: u64,
    fixed_steps: u32,
    stages_ns: [u64; MAX_STAGES],
    stage_count: usize,
    /// Each main schedule's run: its place in `stages_ns`, and from when to when.
    spans: Vec<(usize, Instant, Instant)>,
}

/// The render thread's drawing of a frame being timed, as [`TimedFrame`] for its parts.
struct TimedRender {
    frame: u64,
    started: Instant,
    last: Instant,
    parts_ns: [u64; RENDER_PART_COUNT],
    spans: Vec<(usize, Instant, Instant)>,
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
            if let Some(done) = state.frame.take() {
                finish_frame(&mut state, epoch, done, now);
            }

            let stage_count = state.stages.len().min(MAX_STAGES);
            state.frame = Some(TimedFrame {
                frame,
                started: now,
                last: now,
                host_ns: 0,
                fixed_host_ns: 0,
                fixed_steps: 0,
                stages_ns: [0; MAX_STAGES],
                stage_count,
                spans: Vec::with_capacity(MAX_STAGES),
            });
        } else if let Some(timed) = state.frame.as_mut() {
            let at = (index - 1).min(MAX_STAGES - 1);
            timed.stages_ns[at] += nanos(now.duration_since(timed.last));
            timed.spans.push((at, timed.last, now));
            timed.last = now;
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
            state.render = Some(TimedRender {
                frame,
                started: now,
                last: now,
                parts_ns: [0; RENDER_PART_COUNT],
                spans: Vec::with_capacity(RENDER_PART_COUNT),
            });
            return;
        }

        if let Some(timed) = state.render.as_mut() {
            let at = index - 1;
            timed.parts_ns[at] += nanos(now.duration_since(timed.last));
            timed.spans.push((at, timed.last, now));
            timed.last = now;
        }

        if index == RENDER_PART_COUNT
            && let Some(done) = state.render.take()
        {
            finish_render(&mut state, epoch, done, now);
        }
    }

    /// Counts `took` of the host's into the frame being timed: its frame, or one of its fixed
    /// steps.
    fn host(&self, took: std::time::Duration, fixed: bool) {
        if !self.recording() {
            return;
        }

        let mut state = self.state();
        if let Some(timed) = state.frame.as_mut() {
            if fixed {
                timed.fixed_host_ns += nanos(took);
                timed.fixed_steps += 1;
            } else {
                timed.host_ns += nanos(took);
            }
        }
    }
}

/// Tells a frame's record, finished at `end`: its schedules, and the systems of Bevy's that ran in
/// it.
fn finish_frame(state: &mut State, epoch: Instant, done: TimedFrame, end: Instant) {
    let mut body = Body::default();
    body.u64(done.frame);
    body.u64(since(epoch, done.started));
    body.u64(nanos(end.duration_since(done.started)));
    body.u64(done.host_ns);
    body.u64(done.fixed_host_ns);
    body.u32(done.fixed_steps);

    let stage_names: Vec<u32> = (0..done.stage_count)
        .map(|at| state.stream.name(state.stages.get(at).map_or("", String::as_str)))
        .collect();
    body.u16(done.stage_count as u16);
    for (at, name) in stage_names.iter().enumerate() {
        body.u32(*name);
        body.u64(done.stages_ns[at]);
    }

    #[cfg(feature = "profiler")]
    {
        let extract = state.stream.name(EXTRACT);
        let ran = state.systems.frame(&done.spans, done.started, end, state.render.as_ref());
        let stream = &mut state.stream;
        body.u32(ran.len() as u32);
        for system in ran {
            let group = system.at.and_then(|at| stage_names.get(at).copied()).unwrap_or(extract);
            body.u32(stream.name(&system.name));
            body.u32(group);
            body.u64(system.ns);
            body.u64(system.own_ns);
            body.u32(system.calls);
        }
    }
    #[cfg(not(feature = "profiler"))]
    body.u32(0);

    state.stream.push(kind::FRAME, &body);
}

/// Tells a drawing's record, finished at `end`: its parts, and the render world's systems that ran
/// in them.
fn finish_render(state: &mut State, epoch: Instant, done: TimedRender, end: Instant) {
    let stream = &mut state.stream;
    let mut body = Body::default();
    body.u64(done.frame);
    body.u64(since(epoch, done.started));
    body.u64(nanos(end.duration_since(done.started)));
    body.u8(RENDER_PART_COUNT as u8);
    for (at, part) in RENDER_PARTS.iter().enumerate() {
        body.u32(stream.name(part));
        body.u64(done.parts_ns[at]);
    }

    #[cfg(feature = "profiler")]
    {
        let ran = state.systems.render(&done.spans, done.started, end);
        let stream = &mut state.stream;
        body.u32(ran.len() as u32);
        for system in ran {
            body.u32(stream.name(&system.name));
            body.u8(system.at.unwrap_or(0) as u8);
            body.u64(system.ns);
            body.u64(system.own_ns);
            body.u32(system.calls);
        }
    }
    #[cfg(not(feature = "profiler"))]
    body.u32(0);

    state.stream.push(kind::RENDER, &body);
}

fn since(epoch: Instant, now: Instant) -> u64 {
    nanos(now.duration_since(epoch))
}

fn nanos(took: std::time::Duration) -> u64 {
    u64::try_from(took.as_nanos()).unwrap_or(u64::MAX)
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

    #[cfg(feature = "profiler")]
    gpu::install(app);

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
    #[cfg(feature = "profiler")]
    if let Some(schedules) = render.world().get_resource::<bevy_ecs::schedule::Schedules>() {
        profile.state().systems.learn(schedules);
    }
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

    // Which systems are the render world's, read from its schedules above and again as each
    // session's first extraction runs, for any added since.
    #[cfg(feature = "profiler")]
    render.add_systems(bevy_render::ExtractSchedule, systems::learn_render_systems);
}

/// Counts what a call into the host took into the frame being timed; nothing for a world with no
/// profile, or while nothing records.
pub fn host(world: &World, took: std::time::Duration, fixed: bool) {
    if let Some(profile) = world.get_resource::<Profile>() {
        profile.host(took, fixed);
    }
}

/// Starts recording, everything kept before forgotten and a new session told, or stops it; nothing
/// for a world with no profile. One world of a process records Bevy's systems at a time: the last
/// to start.
pub fn set_recording(world: &World, recording: bool) {
    let Some(profile) = world.get_resource::<Profile>() else {
        return;
    };

    if recording && !profile.recording() {
        let mut state = profile.state();
        state.epoch = None;
        state.frame = None;
        state.render = None;
        state.session = state.session.wrapping_add(1);
        let session = state.session;
        state.stream.restart(session);
        #[cfg(feature = "profiler")]
        {
            state.systems.restart();
            gpu::tell_about(&mut state);
        }
    }
    profile.0.recording.store(recording, Ordering::Relaxed);
    #[cfg(feature = "profiler")]
    systems::set_recording(recording);
}

/// Has the GPU's time recorded with the rest, by camera and by pass, or not; nothing for a world
/// with no profile, or one whose library was built without the GPU's time. While it is, each
/// camera's schedule runs on one thread; see `gpu`.
pub fn set_gpu(world: &World, wanted: bool) {
    if let Some(profile) = world.get_resource::<Profile>() {
        profile.0.gpu_wanted.store(wanted, Ordering::Relaxed);
    }
}

/// Whether the world is recording.
pub fn recording(world: &World) -> bool {
    world.get_resource::<Profile>().is_some_and(Profile::recording)
}

/// The number of the frame being timed and the session it is in, if one is.
pub fn current_frame(world: &World) -> Option<(u64, u32)> {
    let profile = world.get_resource::<Profile>()?;
    let state = profile.state();
    state.frame.as_ref().map(|timed| (timed.frame, state.session))
}

/// Passes on the host's own records of its side of the frames, as it wrote them, into the stream:
/// [`AbyssError::InvalidProfile`](crate::error::AbyssError::InvalidProfile), and none passed on,
/// where they are not whole records of the host's kinds; none passed on either where they are of
/// another session than the one recording, or nothing records.
pub fn push_host(world: &World, session: u32, records: &[u8]) -> crate::error::AbyssResult<()> {
    let records = stream::host_records(records)?;
    let Some(profile) = world.get_resource::<Profile>() else {
        return Ok(());
    };
    let mut state = profile.state();
    if profile.recording() && session == state.session {
        state.stream.push_host(records);
    }
    Ok(())
}

/// Takes the records told and not taken yet, oldest first, as many whole ones as fit in `into`.
pub fn take(world: &World, into: &mut [u8]) -> Taken {
    match world.get_resource::<Profile>() {
        Some(profile) => profile.state().stream.take(into),
        None => Taken::default(),
    }
}
