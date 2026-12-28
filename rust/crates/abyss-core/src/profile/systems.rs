//! Bevy's systems by name, for the Profiler: with bevy_ecs's `trace` feature every function system
//! carries a `system` span, made once as the system is (bevy_ecs 0.20.1,
//! `src/system/function_system.rs:51`) and entered for each run (`:688`). A layer of the engine's
//! subscriber times each run while a world records, in a buffer of the thread's own, and the
//! profile takes them as it finishes a frame or a drawing.
//!
//! Where a run belongs is told from when it started: a system of the render world (as its schedules
//! say) that ran while the render thread drew is that drawing's, in the part it ran in; any other
//! is the main thread's, in the main schedule it ran in, or between the schedules, where Bevy
//! extracts what the render world draws. Worker threads run both worlds' systems, so the thread
//! says nothing; the render world's names do, a system in both worlds' schedules told as the render
//! world's while a drawing runs.
//!
//! A system's own time leaves out the systems and schedules it ran on its own thread: Bevy's loop of
//! fixed steps and the render world's camera driver run whole schedules, whose systems are timed
//! themselves. The profile's own systems, its marks, are not timed, nor the two that call the host,
//! whose time the host's records tell (see `super::host`).
//!
//! The spans exist for the life of the systems whether or not anything records, so the layer is
//! interested in each from the start (a span nobody wants as it is made stays disabled, as one the
//! log's filter leaves out does: `RUST_LOG=bevy_ecs=warn` leaves the Profiler without systems);
//! while nothing records, a run costs a look at one flag on entering and one on leaving.

use std::cell::RefCell;
use std::collections::{HashMap, HashSet};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex, PoisonError};

use bevy_ecs::prelude::*;
use bevy_ecs::schedule::{Schedule, Schedules};
use bevy_log::tracing::field::{Field, Visit};
use bevy_log::tracing::span::{Attributes, Id};
use bevy_log::tracing::{Metadata, Subscriber};
use bevy_log::tracing_subscriber::filter::filter_fn;
use bevy_log::tracing_subscriber::layer::{Context, Layer};
use bevy_log::tracing_subscriber::registry::LookupSpan;
use bevy_platform::time::Instant;

use super::{Profile, TimedRender, nanos};

/// How long a run nothing claimed waits before it is let go: a frame or drawing that never
/// finished.
pub(super) const STALE: std::time::Duration = std::time::Duration::from_secs(2);

/// Whether a world records: one per process, the last to start.
static RECORDING: AtomicBool = AtomicBool::new(false);

/// Every thread's buffer of runs, as each thread first timed one.
static BUFFERS: Mutex<Vec<Arc<Mutex<Vec<Ran>>>>> = Mutex::new(Vec::new());

thread_local! {
    static BUFFER: Arc<Mutex<Vec<Ran>>> = {
        let buffer = Arc::new(Mutex::new(Vec::new()));
        BUFFERS.lock().unwrap_or_else(PoisonError::into_inner).push(Arc::clone(&buffer));
        buffer
    };

    /// The system and schedule spans this thread is in, innermost last.
    static OPEN: RefCell<Vec<Open>> = const { RefCell::new(Vec::new()) };
}

/// A span this thread is in: when it was entered, how long the spans entered inside it on this
/// thread took, and how long the untimed systems among them did.
struct Open {
    id: Id,
    entered: Instant,
    inner_ns: u64,
    hidden_ns: u64,
}

/// A system's run: its name, when it started, how long it took, the untimed systems it ran left
/// out, and of that its own time, without the systems and schedules it ran on the same thread.
pub(crate) struct Ran {
    pub(crate) name: Arc<str>,
    pub(crate) started: Instant,
    pub(crate) ns: u64,
    pub(crate) own_ns: u64,
}

/// A system's runs in a record: its name, the main schedule or render part they were in (none:
/// between the main schedules), how long they took, of that their own time, and how many.
pub(super) struct Timed {
    pub(super) name: Arc<str>,
    pub(super) at: Option<usize>,
    pub(super) ns: u64,
    pub(super) own_ns: u64,
    pub(super) calls: u32,
}

/// What the names of the systems left untimed start with: the profile's marks, made in `install`
/// and `install_render`, what learns the render world's systems, and what times the GPU; and the
/// host's frame and fixed step, the only closures `crate::app::run` makes systems of. Their time is
/// left out of the systems they run in, as Bevy's loop of fixed steps runs the host's: the host's
/// records tell it.
const UNTIMED: [&str; 4] = [
    "abyss_core::profile::install",
    "abyss_core::profile::systems::",
    "abyss_core::profile::gpu::marks::",
    "abyss_core::app::run::",
];

/// Whether `metadata` is a system's span (bevy_ecs 0.20.1, `src/system/function_system.rs:51`).
fn is_system_span(metadata: &Metadata<'_>) -> bool {
    metadata.name() == "system" && is_bevy_span(metadata)
}

/// Whether `metadata` is a system's or a schedule run's span (bevy_ecs 0.20.1,
/// `src/schedule/schedule.rs:573`).
fn is_timed_span(metadata: &Metadata<'_>) -> bool {
    matches!(metadata.name(), "system" | "schedule") && is_bevy_span(metadata)
}

fn is_bevy_span(metadata: &Metadata<'_>) -> bool {
    metadata.is_span() && metadata.target().starts_with("bevy_ecs")
}

/// The layer that times systems, which only their spans and schedules' reach.
pub(crate) fn layer<S>() -> impl Layer<S>
where
    S: Subscriber + for<'a> LookupSpan<'a>,
{
    Systems.with_filter(filter_fn(is_timed_span))
}

/// Starts timing runs, those from before let go, or stops.
pub(crate) fn set_recording(recording: bool) {
    if recording {
        drain(&mut Vec::new());
    }
    RECORDING.store(recording, Ordering::Relaxed);
}

/// Takes every thread's runs.
pub(crate) fn drain(into: &mut Vec<Ran>) {
    for buffer in BUFFERS.lock().unwrap_or_else(PoisonError::into_inner).iter() {
        into.append(&mut buffer.lock().unwrap_or_else(PoisonError::into_inner));
    }
}

struct Systems;

/// What a system's span is to the layer, kept on it as it is made: a system timed by its name, or
/// one left untimed. A schedule's span has neither.
enum SystemSpan {
    Timed(Arc<str>),
    Untimed,
}

struct NameOf(Option<String>);

impl Visit for NameOf {
    fn record_str(&mut self, field: &Field, value: &str) {
        if field.name() == "name" {
            self.0 = Some(value.to_owned());
        }
    }

    fn record_debug(&mut self, field: &Field, value: &dyn std::fmt::Debug) {
        if field.name() == "name" && self.0.is_none() {
            self.0 = Some(format!("{value:?}"));
        }
    }
}

impl<S> Layer<S> for Systems
where
    S: Subscriber + for<'a> LookupSpan<'a>,
{
    fn on_new_span(&self, attributes: &Attributes<'_>, id: &Id, context: Context<'_, S>) {
        // A schedule's span is made at each of its runs, and only counts into its system's.
        if !is_system_span(attributes.metadata()) {
            return;
        }
        let mut name = NameOf(None);
        attributes.record(&mut name);
        if let (Some(name), Some(span)) = (name.0, context.span(id)) {
            let kept = if UNTIMED.iter().any(|untimed| name.starts_with(untimed)) {
                SystemSpan::Untimed
            } else {
                SystemSpan::Timed(Arc::from(name))
            };
            span.extensions_mut().insert(kept);
        }
    }

    fn on_enter(&self, id: &Id, _: Context<'_, S>) {
        if RECORDING.load(Ordering::Relaxed) {
            let open = Open { id: id.clone(), entered: Instant::now(), inner_ns: 0, hidden_ns: 0 };
            OPEN.with(|stack| stack.borrow_mut().push(open));
        }
    }

    fn on_exit(&self, id: &Id, context: Context<'_, S>) {
        let Some(left) = OPEN.with(|stack| {
            let mut stack = stack.borrow_mut();
            // Spans entered inside it that never said they left are let go with it.
            let at = stack.iter().rposition(|open| open.id == *id)?;
            let left = stack.remove(at);
            stack.truncate(at);
            Some(left)
        }) else {
            return;
        };

        let ns = nanos(left.entered.elapsed());
        let name = context.span(id).and_then(|span| match span.extensions().get::<SystemSpan>() {
            Some(SystemSpan::Timed(name)) => Some(Some(Arc::clone(name))),
            Some(SystemSpan::Untimed) => Some(None),
            None => None,
        });
        OPEN.with(|stack| {
            let mut stack = stack.borrow_mut();
            if let Some(outer) = stack.last_mut() {
                outer.inner_ns += ns;
            }
            if matches!(name, Some(None)) {
                for outer in stack.iter_mut() {
                    outer.hidden_ns += ns;
                }
            }
        });

        if let Some(Some(name)) = name
            && RECORDING.load(Ordering::Relaxed)
        {
            let ran = Ran {
                name,
                started: left.entered,
                ns: ns.saturating_sub(left.hidden_ns),
                own_ns: ns.saturating_sub(left.inner_ns),
            };
            BUFFER.with(|buffer| buffer.lock().unwrap_or_else(PoisonError::into_inner).push(ran));
        }
    }
}

/// The runs taken and not yet told, and the names of the render world's systems.
#[derive(Default)]
pub(super) struct Pending {
    pub(super) ran: Vec<Ran>,
    pub(super) render_names: HashSet<Arc<str>>,
    /// Whether the render world's schedules were read this session, for the systems added to them
    /// after they were read as the app started.
    learned: bool,
}

impl Pending {
    /// Lets go of every run, and learns the render world's systems again.
    pub(super) fn restart(&mut self) {
        self.ran.clear();
        self.learned = false;
    }

    /// The main thread's runs in the frame from `started` to `end`, which ran in `spans` (each a
    /// main schedule's place and its run) or between them. Runs of the render world's systems in
    /// the drawing still under way wait for it; runs after `end` for the next frame.
    pub(super) fn frame(
        &mut self,
        spans: &[(usize, Instant, Instant)],
        started: Instant,
        end: Instant,
        render: Option<&TimedRender>,
    ) -> Vec<Timed> {
        drain(&mut self.ran);
        let drawing = render.map(|render| render.started);
        let mut timed = Timings::default();
        let mut kept = Vec::with_capacity(self.ran.len());
        for ran in self.ran.drain(..) {
            let renders = drawing.is_some_and(|since| ran.started >= since)
                && self.render_names.contains(&ran.name);
            if ran.started >= end || renders {
                kept.push(ran);
            } else if ran.started >= started {
                let at = spans
                    .iter()
                    .find(|(_, from, to)| *from <= ran.started && ran.started < *to)
                    .map(|(at, _, _)| *at);
                timed.add(ran, at);
            } else if started.saturating_duration_since(ran.started) < STALE {
                kept.push(ran);
            }
        }
        self.ran = kept;
        timed.finish()
    }

    /// The render world's runs in the drawing from `started` to `end`, in the part of `spans` each
    /// ran in.
    pub(super) fn render(
        &mut self,
        spans: &[(usize, Instant, Instant)],
        started: Instant,
        end: Instant,
    ) -> Vec<Timed> {
        drain(&mut self.ran);
        let mut timed = Timings::default();
        let mut kept = Vec::with_capacity(self.ran.len());
        for ran in self.ran.drain(..) {
            let inside = started <= ran.started && ran.started <= end;
            if inside && self.render_names.contains(&ran.name) {
                let at = spans
                    .iter()
                    .find(|(_, from, to)| *from <= ran.started && ran.started < *to)
                    .map_or(0, |(at, _, _)| *at);
                timed.add(ran, Some(at));
            } else {
                kept.push(ran);
            }
        }
        self.ran = kept;
        timed.finish()
    }

    /// Learns the render world's systems from its schedules.
    pub(super) fn learn(&mut self, schedules: &Schedules) {
        for (_, schedule) in schedules.iter() {
            for name in system_names(schedule) {
                self.render_names.insert(Arc::from(name));
            }
        }
        self.learned = true;
    }
}

/// Runs added up by system and where they ran.
#[derive(Default)]
struct Timings(HashMap<(Arc<str>, Option<usize>), Timed>);

impl Timings {
    fn add(&mut self, ran: Ran, at: Option<usize>) {
        let timed = self.0.entry((Arc::clone(&ran.name), at)).or_insert_with(|| Timed {
            name: ran.name,
            at,
            ns: 0,
            own_ns: 0,
            calls: 0,
        });
        timed.ns += ran.ns;
        timed.own_ns += ran.own_ns;
        timed.calls += 1;
    }

    fn finish(self) -> Vec<Timed> {
        self.0.into_values().collect()
    }
}

/// The names of a schedule's systems, as their spans give them.
fn system_names(schedule: &Schedule) -> Vec<String> {
    match schedule.systems() {
        Ok(systems) => systems.map(|(_, system)| system.name().to_string()).collect(),
        Err(_) => schedule
            .graph()
            .systems
            .iter()
            .map(|(_, system, _)| system.name().to_string())
            .collect(),
    }
}

/// Learns which systems are the render world's, once each session, from its schedules: run in its
/// extraction, while every schedule of the render world but extraction's own is in `Schedules`,
/// whose systems run on the main thread between frames and are told as the main thread's.
pub(super) fn learn_render_systems(profile: Res<Profile>, schedules: Res<Schedules>) {
    if !profile.recording() {
        return;
    }
    let mut state = profile.state();
    if !state.systems.learned {
        state.systems.learn(&schedules);
    }
}
