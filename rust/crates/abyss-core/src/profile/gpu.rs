//! The GPU's time, by camera and by pass, for the Profiler. Bevy's render diagnostics (bevy_render
//! 0.20.1, `src/diagnostic/mod.rs`) time each pass that opens a span, with timestamp queries, and a
//! few frames later put what they measured into the main world's `DiagnosticsStore`, every
//! measurement of a frame stamped with the same time (`src/diagnostic/internal.rs:727-744`). What
//! is read there is told as a GPU record of the frame it measured.
//!
//! Which frame that was the measurements do not say, so the frame's number is measured with them:
//! written into a buffer of the engine's as the frame starts drawing, and copied out with its spans
//! (`marks::tag`).
//!
//! A span's parent is the span open on the same thread as it began (`internal.rs:364-399`). Each
//! camera's passes go under a span of the camera's own (`time_camera`), which its schedule runs
//! inside: so while the GPU is timed, the schedules the cameras run are run on one thread.
//!
//! Bevy's recorder records whenever it exists: while the GPU is not timed it is taken out of the
//! render world as the frame's passes are recorded (`marks::hide`), and put back for Bevy's systems
//! that finish the frame, which need it (`marks::show`).
//!
//! Times are read where the device writes timestamps in encoders and in passes: on Vulkan and
//! DirectX 12, and not on Metal, whose encoders Bevy writes none into though it counts them
//! (`internal.rs:753-764`), nor the web's. Triangles are counted where the device counts what a
//! pass drew (pipeline statistics): on Vulkan.

#[cfg(test)]
mod tests;

use std::collections::{BTreeMap, HashMap, VecDeque};

use bevy_app::{App, Last};
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::{InternedScheduleLabel, ScheduleLabel, SingleThreadedExecutor};
use bevy_platform::time::Instant;
use bevy_render::diagnostic::{DiagnosticsRecorder, RecordDiagnostics, RenderDiagnosticsPlugin};
use bevy_render::render_resource::{CommandEncoder, CommandEncoderDescriptor};
use bevy_render::renderer::{CurrentView, PendingCommandBuffers, RenderDevice};
use bevy_render::{GpuResourceAppExt, RenderApp};

use super::stream::{Body, Stream};
use super::{Profile, State, kind};

/// How many cameras are timed apart in a frame, in the order they draw; any after them are not.
const MAX_CAMERAS: usize = 32;

/// The span each camera's passes go under, by its place in the order the cameras draw.
const CAMERA_SPANS: [&str; MAX_CAMERAS] = [
    "camera0", "camera1", "camera2", "camera3", "camera4", "camera5", "camera6", "camera7",
    "camera8", "camera9", "camera10", "camera11", "camera12", "camera13", "camera14", "camera15",
    "camera16", "camera17", "camera18", "camera19", "camera20", "camera21", "camera22", "camera23",
    "camera24", "camera25", "camera26", "camera27", "camera28", "camera29", "camera30", "camera31",
];

/// What the frame's number is measured as (see `marks::tag`): `render/` and the name it is
/// recorded by, as Bevy makes a value's path (`internal.rs:681-687`).
const FRAME_TAG: &str = "abyss_frame";

/// How many frames' cameras are kept for their measurements, which come a few frames after.
const KEPT_FRAMES: usize = 16;

/// A span's flags in a GPU record: the span is a camera's, its passes under it.
const CAMERA: u8 = 1;
/// A span's flags in a GPU record: what the span drew was counted, its triangles told.
const TRIANGLES: u8 = 2;

/// A GPU about record's flags: the GPU's time is read.
const TIMES: u8 = 1;
/// A GPU about record's flags: what each pass drew is counted.
const COUNTS: u8 = 2;

/// What the device the world draws with can tell, as it was learned.
pub(super) struct About {
    times: bool,
    counts: bool,
    backend: String,
}

/// A camera timed in a frame, as it is told: what it is to the game, and its name.
#[derive(Debug, Clone, PartialEq)]
pub(super) struct Camera {
    pub(super) label: &'static str,
    pub(super) name: Option<String>,
}

/// What is kept for the GPU's records: what the device can tell, the measurements last read, and
/// the cameras each frame timed.
#[derive(Default)]
pub(super) struct Pending {
    about: Option<About>,
    seen: Option<Instant>,
    cameras: VecDeque<(u64, Vec<Camera>)>,
}

/// A span measured, as it is read: its path (the spans it is in, then its own name, between `/`),
/// its GPU time in milliseconds, and the triangles it drew where they were counted.
#[derive(Debug, Clone, PartialEq)]
pub(super) struct Measured<'a> {
    pub(super) path: &'a str,
    pub(super) ms: f64,
    pub(super) triangles: Option<f64>,
}

impl Profile {
    /// Whether the GPU is timed: recording, asked for, and the device able to.
    pub(super) fn gpu_timed(&self) -> bool {
        self.recording()
            && self.0.gpu_wanted.load(std::sync::atomic::Ordering::Relaxed)
            && self.0.gpu_able.load(std::sync::atomic::Ordering::Relaxed)
    }
}

/// Tells what the device can tell, once it is known, at the start of each session.
pub(super) fn tell_about(state: &mut State) {
    let Some(known) = state.gpu.about.as_ref() else {
        return;
    };
    let mut flags = 0;
    if known.times {
        flags |= TIMES;
    }
    if known.counts {
        flags |= COUNTS;
    }
    let backend = state.stream.name(&known.backend);
    let mut body = Body::default();
    body.u8(flags);
    body.u32(backend);
    state.stream.push(kind::GPU_ABOUT, &body);
}

/// The schedule each camera runs while the GPU is timed, in place of its own: one system that
/// runs its own inside the camera's span.
#[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
struct ProfiledView;

/// The cameras of the frame being drawn, as `marks::wrap_views` left them: each one's own
/// schedule and place, by its render entity; and the schedules run on one thread.
#[derive(Resource, Default)]
struct Views {
    by_entity: HashMap<Entity, (InternedScheduleLabel, usize)>,
    single: Vec<InternedScheduleLabel>,
}

/// Puts what times the GPU into an app with a renderer; see the module's notes.
pub(super) fn install(app: &mut App) {
    use bevy_render::diagnostic::{begin_diagnostics_frame, resolve_encoder};
    use bevy_render::renderer::{RenderGraph, RenderGraphSystems};
    use bevy_render::{ExtractSchedule, Render, RenderStartup, RenderSystems};

    if app.get_sub_app(RenderApp).is_none() {
        return;
    }
    if !app.is_plugin_added::<RenderDiagnosticsPlugin>() {
        app.add_plugins(RenderDiagnosticsPlugin);
    }
    app.init_resource::<bevy_diagnostic::DiagnosticsStore>();
    app.add_systems(Last, marks::read);

    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render
        .init_resource::<Views>()
        .init_resource::<marks::CameraNames>()
        .init_resource::<marks::Hidden>()
        .init_resource::<marks::Timed>()
        .init_gpu_resource::<marks::FrameTag>();
    render.add_systems(RenderStartup, marks::learn);
    render.add_systems(ExtractSchedule, marks::name_cameras);
    render.add_systems(
        Render,
        (
            marks::hide.after(begin_diagnostics_frame).before(RenderSystems::PrepareAssets),
            marks::wrap_views.in_set(RenderSystems::PrepareViews),
        ),
    );
    render.add_systems(
        RenderGraph,
        (
            marks::tag.in_set(RenderGraphSystems::Begin),
            marks::show.after(RenderGraphSystems::Render).before(resolve_encoder),
        ),
    );
    render.add_systems(ProfiledView, time_camera);
    render.edit_schedule(ProfiledView, |schedule| {
        schedule.set_executor(SingleThreadedExecutor::new());
    });
}

/// Runs the camera being drawn's own schedule inside a span of its own. Timed as Bevy's systems
/// are, as what it runs is: left untimed, the camera's time would be taken out of Bevy's camera
/// driver, which runs it.
fn time_camera(world: &mut World) {
    let Some(view) = world.get_resource::<CurrentView>().map(|view| view.0) else {
        return;
    };
    let Some(&(schedule, place)) =
        world.get_resource::<Views>().and_then(|views| views.by_entity.get(&view))
    else {
        return;
    };

    // Looked at once, so a span begun is ended: nothing the camera runs takes the recorder away.
    let timed = world.contains_resource::<DiagnosticsRecorder>();
    if timed {
        record(world, |recorder, encoder| {
            recorder.begin_time_span(encoder, CAMERA_SPANS[place].into());
        });
    }
    world.run_schedule(schedule);
    if timed {
        record(world, |recorder, encoder| recorder.end_time_span(encoder));
    }
}

/// Records into an encoder of its own, between what the systems before and after record, as
/// Bevy's camera driver records its spans (bevy_core_pipeline 0.20.1, `src/schedule.rs:155-180`).
fn record(world: &mut World, write: impl FnOnce(&DiagnosticsRecorder, &mut CommandEncoder)) {
    let device = world.resource::<RenderDevice>().clone();
    let Some(recorder) = world.get_resource::<DiagnosticsRecorder>() else {
        return;
    };
    let mut encoder = device
        .create_command_encoder(&CommandEncoderDescriptor { label: Some("abyss_profile_camera") });
    write(recorder, &mut encoder);
    world.resource_mut::<PendingCommandBuffers>().push_encoder(encoder, "abyss_profile_camera");
}

/// The spans of a frame's measurements, as a GPU record tells them: parents before what is in
/// them, each camera's span by what the camera is, from the frame's `cameras`.
pub(super) fn tell(
    stream: &mut Stream,
    frame: u64,
    measured: &[Measured<'_>],
    cameras: Option<&[Camera]>,
) -> Body {
    let mut by_path: BTreeMap<&str, &Measured<'_>> = BTreeMap::new();
    for span in measured {
        by_path.insert(span.path, span);
    }
    let count = by_path.len().min(usize::from(u16::MAX) - 1);

    let mut places: HashMap<&str, u16> = HashMap::with_capacity(count);
    let mut body = Body::default();
    body.u64(frame);
    body.u16(count as u16);
    for (place, (path, span)) in by_path.into_iter().take(count).enumerate() {
        // A path sorts before every path it begins, so a span's parent is told before it.
        let parent = path
            .rmatch_indices('/')
            .find_map(|(at, _)| places.get(&path[..at]).copied())
            .unwrap_or(u16::MAX);
        places.insert(path, place as u16);

        let own = path.rsplit('/').next().unwrap_or(path);
        let camera = (parent == u16::MAX)
            .then(|| CAMERA_SPANS.iter().position(|name| *name == own))
            .flatten();

        let mut flags = 0;
        let (name, detail) = match camera {
            Some(at) => {
                flags |= CAMERA;
                let known = cameras.and_then(|cameras| cameras.get(at));
                let label = known.map_or("Camera", |camera| camera.label);
                let detail = known.and_then(|camera| camera.name.as_deref());
                (stream.name(label), detail.map_or(u32::MAX, |name| stream.name(name)))
            }
            None => (stream.name(own), u32::MAX),
        };
        if span.triangles.is_some() {
            flags |= TRIANGLES;
        }

        body.u16(parent);
        body.u32(name);
        body.u32(detail);
        body.u8(flags);
        // Saturating, as `as` is from a float: a negative time, which a device that orders its
        // timestamps loosely can measure, is none.
        body.u64((span.ms * 1e6).round() as u64);
        body.u64(span.triangles.unwrap_or(0.0).round() as u64);
    }
    body
}

/// What the profile does that is not itself timed, as its marks are not; see
/// `super::systems::UNTIMED`.
mod marks {
    use super::*;

    use bevy_asset::AssetId;
    use bevy_camera::{Camera, NormalizedRenderTarget};
    use bevy_core_pipeline::schedule::RootNonCameraView;
    use bevy_diagnostic::{DiagnosticPath, DiagnosticsStore, FrameCount};
    use bevy_ecs::schedule::{Schedules, SystemExecutor, default_executor};
    use bevy_image::Image;
    use bevy_render::Extract;
    use bevy_render::camera::{ExtractedCamera, SortedCameras};
    use bevy_render::render_resource::{Buffer, BufferDescriptor, BufferUsages, WgpuFeatures};
    use bevy_render::renderer::{RenderAdapterInfo, RenderContext, RenderQueue};
    use bevy_render::sync_world::RenderEntity;

    /// The measurement of the frame's number, as it is kept.
    const FRAME_TAG_PATH: DiagnosticPath = DiagnosticPath::const_new("render/abyss_frame");

    /// The buffer the frame's number is written into to be measured with its spans.
    #[derive(Resource)]
    pub(super) struct FrameTag(Buffer);

    impl FromWorld for FrameTag {
        fn from_world(world: &mut World) -> Self {
            // Copied from to be measured, as Bevy's recorder asks of a value (`internal.rs:178`).
            Self(world.resource::<RenderDevice>().create_buffer(&BufferDescriptor {
                label: Some("abyss_profile_frame"),
                size: 4,
                usage: BufferUsages::COPY_SRC | BufferUsages::COPY_DST,
                mapped_at_creation: false,
            }))
        }
    }

    /// Bevy's recorder while the GPU is not timed, taken out of the render world between the start
    /// of the frame and its finish.
    #[derive(Resource, Default)]
    pub(super) struct Hidden(Option<DiagnosticsRecorder>);

    /// Whether the frame being drawn has the GPU timed, as `hide` found as the frame started.
    #[derive(Resource, Default)]
    pub(super) struct Timed(pub(super) bool);

    /// What the main world's cameras are called in the profile, read as the frame is extracted:
    /// each named one's name by its render entity, the engine's own camera's render entity, and
    /// the image the game's cameras draw into while an editor shows the game apart.
    #[derive(Resource, Default)]
    pub(super) struct CameraNames {
        pub(super) names: HashMap<Entity, String>,
        pub(super) engine: Option<Entity>,
        pub(super) game_view: Option<AssetId<Image>>,
    }

    /// Learns what the device can tell, as each device is made, and tells it while recording.
    pub(super) fn learn(
        profile: Res<Profile>,
        device: Res<RenderDevice>,
        adapter: Res<RenderAdapterInfo>,
    ) {
        let features = device.features();
        let times = features.contains(
            WgpuFeatures::TIMESTAMP_QUERY
                | WgpuFeatures::TIMESTAMP_QUERY_INSIDE_ENCODERS
                | WgpuFeatures::TIMESTAMP_QUERY_INSIDE_PASSES,
        ) && adapter.backend.to_str() != "metal";
        let counts = times && features.contains(WgpuFeatures::PIPELINE_STATISTICS_QUERY);
        profile.0.gpu_able.store(times, std::sync::atomic::Ordering::Relaxed);

        let mut state = profile.state();
        state.gpu.about =
            Some(About { times, counts, backend: crate::render::backend_name(&adapter) });
        if profile.recording() {
            tell_about(&mut state);
        }
    }

    /// Takes Bevy's recorder out for the frame while the GPU is not timed, once Bevy has started
    /// its frame.
    pub(super) fn hide(world: &mut World) {
        let wanted = world.get_resource::<Profile>().is_some_and(Profile::gpu_timed);
        let timed = wanted && world.contains_resource::<DiagnosticsRecorder>();
        world.resource_mut::<Timed>().0 = timed;
        if wanted {
            return;
        }
        if let Some(recorder) = world.remove_resource::<DiagnosticsRecorder>() {
            world.resource_mut::<Hidden>().0 = Some(recorder);
        }
    }

    /// Puts Bevy's recorder back for its systems that finish the frame: unless a new device made
    /// a new one while it was out, which then stays.
    pub(super) fn show(world: &mut World) {
        let Some(recorder) =
            world.get_resource_mut::<Hidden>().and_then(|mut hidden| hidden.0.take())
        else {
            return;
        };
        if !world.contains_resource::<DiagnosticsRecorder>() {
            world.insert_resource(recorder);
        }
    }

    /// Reads what the main world's cameras are called, while the GPU is timed.
    pub(super) fn name_cameras(
        profile: Res<Profile>,
        cameras: Extract<Query<(&RenderEntity, &Name), With<Camera>>>,
        rendered: Extract<Query<&RenderEntity>>,
        engine: Extract<Option<Res<crate::render::EngineCamera>>>,
        view: Extract<Option<Res<crate::render::GameView>>>,
        mut names: ResMut<CameraNames>,
    ) {
        names.names.clear();
        if !profile.gpu_timed() {
            return;
        }
        for (rendered, name) in &cameras {
            names.names.insert(rendered.id(), name.as_str().to_owned());
        }
        names.engine =
            engine.as_ref().and_then(|engine| rendered.get(engine.entity).ok()).map(|at| at.id());
        // An editor is what asks for the Game view's image; a built game draws into its window.
        names.game_view =
            view.as_ref().and_then(|view| view.target()).map(|target| target.handle.id());
    }

    /// What a camera is to the game, from where it draws.
    fn label(entity: Entity, camera: &ExtractedCamera, names: &CameraNames) -> &'static str {
        if names.engine == Some(entity) {
            return if names.game_view.is_some() { "Scene view" } else { "Window" };
        }
        match &camera.target {
            Some(NormalizedRenderTarget::Window(_)) => "Window",
            Some(NormalizedRenderTarget::Image(image))
                if names.game_view == Some(image.handle.id()) =>
            {
                "Game view"
            }
            Some(NormalizedRenderTarget::Image(_)) => "Render texture",
            Some(NormalizedRenderTarget::TextureView(_)) => "Texture",
            Some(NormalizedRenderTarget::None { .. }) | None => "Camera",
        }
    }

    /// While the GPU is timed, has each camera run its schedule inside a span of its own (see
    /// `time_camera`), and the schedules cameras and the views of shadows run on one thread; and
    /// keeps the frame's cameras for its measurements. Has the schedules run as they were made
    /// again once it is not.
    #[allow(clippy::too_many_arguments, reason = "the cameras and what they are told by")]
    pub(super) fn wrap_views(
        profile: Res<Profile>,
        timed: Res<Timed>,
        frame: Option<Res<FrameCount>>,
        sorted: Res<SortedCameras>,
        mut cameras: Query<&mut ExtractedCamera>,
        shadows: Query<&RootNonCameraView>,
        names: Res<CameraNames>,
        mut views: ResMut<Views>,
        mut schedules: ResMut<Schedules>,
    ) {
        let Views { by_entity, single } = &mut *views;
        by_entity.clear();
        if !timed.0 {
            // As Bevy makes the cameras' schedules (bevy_core_pipeline 0.20.1,
            // `src/schedule.rs:58-71`).
            for label in single.drain(..) {
                if let Some(schedule) = schedules.get_mut(label) {
                    schedule.set_executor(Made(default_executor()));
                }
            }
            return;
        }

        let mut one_thread = |label: InternedScheduleLabel| {
            if !single.contains(&label)
                && let Some(schedule) = schedules.get_mut(label)
            {
                schedule.set_executor(SingleThreadedExecutor::new());
                single.push(label);
            }
        };
        let mut timed = Vec::with_capacity(sorted.0.len().min(MAX_CAMERAS));
        for sorted in &sorted.0 {
            if timed.len() == MAX_CAMERAS {
                break;
            }
            let Ok(mut camera) = cameras.get_mut(sorted.entity) else {
                continue;
            };
            let own = camera.schedule;
            one_thread(own);
            by_entity.insert(sorted.entity, (own, timed.len()));
            camera.schedule = ProfiledView.intern();
            timed.push(super::Camera {
                label: label(sorted.entity, &camera, &names),
                name: names.names.get(&sorted.entity).cloned(),
            });
        }
        for shadow in &shadows {
            one_thread(shadow.0);
        }

        let frame = frame.map_or(0, |count| u64::from(count.0));
        let mut state = profile.state();
        let kept = &mut state.gpu.cameras;
        if kept.len() == KEPT_FRAMES {
            kept.pop_front();
        }
        kept.push_back((frame, timed));
    }

    /// A schedule's executor as Bevy made it, which Bevy hands out boxed.
    struct Made(Box<dyn SystemExecutor>);

    impl SystemExecutor for Made {
        fn init(&mut self, schedule: &bevy_ecs::schedule::SystemSchedule) {
            self.0.init(schedule);
        }

        fn run(
            &mut self,
            schedule: &mut bevy_ecs::schedule::SystemSchedule,
            world: &mut World,
            skip_systems: Option<&bevy_ecs::schedule::FixedBitSet>,
            error_handler: fn(bevy_ecs::error::BevyError, bevy_ecs::error::ErrorContext),
        ) {
            self.0.run(schedule, world, skip_systems, error_handler);
        }

        fn set_apply_final_deferred(&mut self, value: bool) {
            self.0.set_apply_final_deferred(value);
        }
    }

    /// Writes the frame's number to be measured with its spans, while the GPU is timed.
    pub(super) fn tag(
        tag: Option<Res<FrameTag>>,
        frame: Option<Res<FrameCount>>,
        queue: Res<RenderQueue>,
        mut ctx: RenderContext,
    ) {
        let (Some(tag), Some(recorder)) = (tag, ctx.diagnostic_recorder()) else {
            return;
        };
        let frame = frame.map_or(0, |count| count.0);
        // Written before the frame's commands are submitted, which copy it out, and the next
        // frame's after (wgpu 30.0.2, `Queue::write_buffer`).
        queue.write_buffer(&tag.0, 0, &frame.to_le_bytes());
        recorder.record_u32(ctx.command_encoder(), &tag.0.slice(..), FRAME_TAG);
    }

    /// Tells the GPU's measurements of a frame as they come, while recording.
    pub(super) fn read(profile: Res<Profile>, store: Option<Res<DiagnosticsStore>>) {
        if !profile.recording() {
            return;
        }
        let Some(store) = store else {
            return;
        };
        let Some(tag) = store.get_measurement(&FRAME_TAG_PATH) else {
            return;
        };
        let (batch, frame) = (tag.time, tag.value as u64);

        let mut state = profile.state();
        if state.gpu.seen == Some(batch) {
            return;
        }
        state.gpu.seen = Some(batch);

        // A frame's measurements, each path's added up: a span a camera opens twice is measured
        // twice.
        let mut spans: BTreeMap<&str, (Option<f64>, Option<f64>)> = BTreeMap::new();
        for diagnostic in store.iter() {
            if diagnostic.measurement().is_none_or(|last| last.time != batch) {
                continue;
            }
            let path = diagnostic.path().as_str();
            let Some((span, field)) =
                path.strip_prefix("render/").and_then(|path| path.rsplit_once('/'))
            else {
                continue;
            };
            let sum = || {
                diagnostic
                    .measurements()
                    .filter(|measured| measured.time == batch)
                    .map(|measured| measured.value)
                    .sum::<f64>()
            };
            match field {
                "elapsed_gpu" => spans.entry(span).or_default().0 = Some(sum()),
                "clipper_primitives_out" => spans.entry(span).or_default().1 = Some(sum()),
                _ => {}
            }
        }
        let measured: Vec<Measured<'_>> = spans
            .into_iter()
            .filter_map(|(path, (ms, triangles))| Some(Measured { path, ms: ms?, triangles }))
            .collect();
        if measured.is_empty() {
            return;
        }

        let State { gpu, stream, .. } = &mut *state;
        let cameras = gpu
            .cameras
            .iter()
            .find(|(drawn, _)| *drawn == frame)
            .map(|(_, cameras)| cameras.as_slice());
        let body = tell(stream, frame, &measured, cameras);
        stream.push(kind::GPU, &body);
    }
}
