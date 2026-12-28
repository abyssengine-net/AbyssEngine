//! The GPU's records, read back as the host reads them, from measurements kept as Bevy keeps them;
//! and the cameras wrapped in spans of their own as they draw.

use std::time::Duration;

use bevy_asset::Handle;
use bevy_camera::{ImageRenderTarget, NormalizedRenderTarget};
use bevy_diagnostic::{
    Diagnostic, DiagnosticMeasurement, DiagnosticPath, DiagnosticsStore, FrameCount,
};
use bevy_ecs::schedule::{Schedule, Schedules};
use bevy_ecs::system::RunSystemOnce;
use bevy_render::camera::{ExtractedCamera, SortedCamera, SortedCameras};

mod pictures;

use super::*;
use crate::profile::stream::KEPT;
use crate::profile::tests::serial;
use crate::profile::{set_gpu, set_recording, take};

/// A span of a GPU record, its names read.
#[derive(Debug, PartialEq)]
struct Told {
    parent: Option<usize>,
    name: String,
    detail: Option<String>,
    flags: u8,
    ns: u64,
    triangles: u64,
}

/// What the records waiting in `world`'s profile tell: each record's kind, what GPU about records
/// say, and the spans of GPU records, by frame.
#[derive(Default)]
struct Read {
    kinds: Vec<u8>,
    about: Vec<(u8, String)>,
    gpu: Vec<(u64, Vec<Told>)>,
}

/// Reads a record's numbers in order.
struct Reader<'a>(&'a [u8]);

impl<'a> Reader<'a> {
    fn bytes(&mut self, count: usize) -> &'a [u8] {
        let (read, rest) = self.0.split_at(count);
        self.0 = rest;
        read
    }

    fn u8(&mut self) -> u8 {
        self.bytes(1)[0]
    }

    fn u16(&mut self) -> u16 {
        u16::from_le_bytes(self.bytes(2).try_into().unwrap())
    }

    fn u32(&mut self) -> u32 {
        u32::from_le_bytes(self.bytes(4).try_into().unwrap())
    }

    fn u64(&mut self) -> u64 {
        u64::from_le_bytes(self.bytes(8).try_into().unwrap())
    }
}

fn read(world: &World) -> Read {
    let mut read = Read::default();
    read_into(world, &mut Vec::new(), &mut read);
    read
}

/// Reads the records waiting in `world`'s profile into `read`, with the names told so far this
/// session in `names`, as a session tells each name once.
fn read_into(world: &World, names: &mut Vec<String>, read: &mut Read) {
    let mut buffer = vec![0; 1 << 20];
    let taken = take(world, &mut buffer);
    assert_eq!(taken.next, 0, "everything taken at once");

    let mut records = Reader(&buffer[..taken.written]);
    while !records.0.is_empty() {
        let kind = records.u8();
        let length = records.u32() as usize;
        let mut body = Reader(records.bytes(length));
        read.kinds.push(kind);
        let name = |names: &[String], number: u32| {
            (number != u32::MAX).then(|| names[number as usize].clone())
        };
        match kind {
            kind::STARTED => {
                body.u32();
                names.clear();
            }
            kind::NAMES => {
                assert_eq!(body.u32() as usize, names.len(), "names told in order");
                for _ in 0..body.u32() {
                    let length = body.u16() as usize;
                    names.push(String::from_utf8(body.bytes(length).to_vec()).unwrap());
                }
            }
            kind::GPU_ABOUT => {
                let flags = body.u8();
                read.about.push((flags, name(names, body.u32()).unwrap()));
            }
            kind::GPU => {
                let frame = body.u64();
                let spans = (0..body.u16())
                    .map(|_| {
                        let parent = body.u16();
                        Told {
                            parent: (parent != u16::MAX).then_some(usize::from(parent)),
                            name: name(names, body.u32()).unwrap(),
                            detail: name(names, body.u32()),
                            flags: body.u8(),
                            ns: body.u64(),
                            triangles: body.u64(),
                        }
                    })
                    .collect();
                read.gpu.push((frame, spans));
            }
            _ => body.0 = &[],
        }
        assert!(body.0.is_empty(), "a record of kind {kind} read to its end");
    }
}

/// A measurement kept as Bevy keeps a render diagnostic's (bevy_render 0.20.1,
/// `src/diagnostic/internal.rs:727-744`).
fn measure(store: &mut DiagnosticsStore, path: &'static str, time: Instant, value: f64) {
    let path = DiagnosticPath::new(path);
    if store.get(&path).is_none() {
        store.add(Diagnostic::new(path.clone()));
    }
    store.get_mut(&path).unwrap().add_measurement(DiagnosticMeasurement { time, value });
}

fn told(
    parent: Option<usize>,
    name: &str,
    detail: Option<&str>,
    flags: u8,
    ns: u64,
    triangles: u64,
) -> Told {
    Told { parent, name: name.to_owned(), detail: detail.map(str::to_owned), flags, ns, triangles }
}

/// A frame's measurements are told once, as the frame they say they are of: each camera's span
/// named for what the camera is and by its name, the passes under the span they were measured in
/// or the nearest one measured, a pass measured twice added up, triangles where they were counted,
/// and nothing of an earlier frame's or of what is not the GPU's time.
#[test]
fn a_frames_measurements_are_told_by_camera_and_pass() {
    let _serial = serial();
    let mut world = World::new();
    let profile = Profile::default();
    world.insert_resource(profile.clone());
    set_recording(&world, true);
    profile.state().gpu.cameras.push_back((
        41,
        vec![
            super::Camera { label: "Game view", name: Some("Main Camera".into()) },
            super::Camera { label: "Scene view", name: None },
        ],
    ));

    let earlier = Instant::now();
    let batch = earlier + Duration::from_millis(16);
    let mut store = DiagnosticsStore::default();
    measure(&mut store, "render/camera0/main_opaque_pass_3d/elapsed_gpu", earlier, 9.0);
    measure(&mut store, "render/gone/elapsed_gpu", earlier, 4.0);
    measure(&mut store, "render/abyss_frame", batch, 41.0);
    measure(&mut store, "render/camera0/elapsed_gpu", batch, 2.0);
    measure(&mut store, "render/camera0/main_opaque_pass_3d/elapsed_gpu", batch, 1.25);
    measure(&mut store, "render/camera0/main_opaque_pass_3d/elapsed_cpu", batch, 0.3);
    measure(&mut store, "render/camera0/main_opaque_pass_3d/clipper_primitives_out", batch, 3e3);
    measure(&mut store, "render/camera1/elapsed_gpu", batch, 0.75);
    measure(&mut store, "render/camera1/ui/elapsed_gpu", batch, 0.25);
    measure(&mut store, "render/camera1/ui/elapsed_gpu", batch, 0.25);
    measure(&mut store, "render/camera1/abyss_ui_layered/glass/elapsed_gpu", batch, 0.1);
    measure(&mut store, "render/camera7/elapsed_gpu", batch, 0.5);
    measure(&mut store, "render/early_mesh_preprocessing/elapsed_gpu", batch, 0.125);
    world.insert_resource(store);
    read(&world);

    world.run_system_once(marks::read).unwrap();
    world.run_system_once(marks::read).unwrap();
    let read = read(&world);
    let [(frame, spans)] = read.gpu.as_slice() else {
        panic!("one GPU record: {:?}", read.gpu.len());
    };
    assert_eq!(*frame, 41);
    assert_eq!(
        *spans,
        vec![
            told(None, "Game view", Some("Main Camera"), CAMERA, 2_000_000, 0),
            told(Some(0), "main_opaque_pass_3d", None, TRIANGLES, 1_250_000, 3000),
            told(None, "Scene view", None, CAMERA, 750_000, 0),
            told(Some(2), "glass", None, 0, 100_000, 0),
            told(Some(2), "ui", None, 0, 500_000, 0),
            told(None, "Camera", None, CAMERA, 500_000, 0),
            told(None, "early_mesh_preprocessing", None, 0, 125_000, 0),
        ]
    );

    set_recording(&world, false);
}

/// Measurements that come while nothing records, or that say nothing of the GPU's time, are not
/// told.
#[test]
fn measurements_without_a_recording_or_times_are_not_told() {
    let _serial = serial();
    let mut world = World::new();
    world.insert_resource(Profile::default());
    let batch = Instant::now();
    let mut store = DiagnosticsStore::default();
    measure(&mut store, "render/abyss_frame", batch, 3.0);
    measure(&mut store, "render/camera0/elapsed_cpu", batch, 1.0);
    world.insert_resource(store);

    world.run_system_once(marks::read).unwrap();
    set_recording(&world, true);
    world.run_system_once(marks::read).unwrap();
    assert!(read(&world).gpu.is_empty());

    set_recording(&world, false);
}

/// The GPU is timed only while the world records, its host asks, and its device can tell.
#[test]
fn the_gpu_is_timed_while_recording_asked_and_able() {
    let _serial = serial();
    let world = {
        let mut world = World::new();
        world.insert_resource(Profile::default());
        world
    };
    let profile = world.resource::<Profile>().clone();
    let able = |able: bool| profile.0.gpu_able.store(able, std::sync::atomic::Ordering::Relaxed);

    set_gpu(&world, true);
    able(true);
    assert!(!profile.gpu_timed(), "not recording");
    set_recording(&world, true);
    assert!(profile.gpu_timed());
    set_gpu(&world, false);
    assert!(!profile.gpu_timed(), "not asked");
    set_gpu(&world, true);
    able(false);
    assert!(!profile.gpu_timed(), "not able");

    set_recording(&world, false);
}

/// What the device can tell is told at the start of each session, its backend named, and kept
/// however many records wait after it.
#[test]
fn what_the_device_can_tell_is_told_each_session_and_kept() {
    let _serial = serial();
    let mut world = World::new();
    let profile = Profile::default();
    world.insert_resource(profile.clone());
    profile.state().gpu.about =
        Some(About { times: true, counts: false, backend: "DirectX 12".into() });

    set_recording(&world, true);
    {
        let mut state = profile.state();
        for _ in 0..KEPT + 8 {
            state.stream.push(kind::FRAME, &Body::default());
        }
    }
    let first = read(&world);
    assert_eq!(first.kinds[..3], [kind::STARTED, kind::NAMES, kind::GPU_ABOUT]);
    assert_eq!(first.about, [(TIMES, "DirectX 12".to_owned())]);

    set_recording(&world, false);
    profile.state().gpu.about = Some(About { times: true, counts: true, backend: "Vulkan".into() });
    set_recording(&world, true);
    let again = read(&world);
    assert_eq!(again.kinds, [kind::STARTED, kind::NAMES, kind::GPU_ABOUT]);
    assert_eq!(again.about, [(TIMES | COUNTS, "Vulkan".to_owned())]);

    set_recording(&world, false);
}

#[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
struct Drawn3d;

#[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
struct Drawn2d;

#[derive(Resource, Default)]
struct Ran(u32);

fn extracted(
    schedule: impl ScheduleLabel,
    target: Option<NormalizedRenderTarget>,
) -> ExtractedCamera {
    ExtractedCamera {
        target,
        physical_viewport_size: None,
        physical_target_size: None,
        viewport: None,
        schedule: schedule.intern(),
        order: 0,
        output_mode: Default::default(),
        msaa_writeback: Default::default(),
        clear_color: Default::default(),
        sorted_camera_index_for_target: 0,
        exposure: 1.0,
        hdr: false,
    }
}

/// While the GPU is timed, each camera, in the order they draw, runs the profile's schedule in
/// place of its own, which that one runs: its own kept with its place, and the frame's cameras kept
/// for its measurements, each named for what it is. Once it is not, nothing is wrapped.
#[test]
fn cameras_run_their_schedules_inside_the_profiles_while_timed() {
    // Its schedules' spans are made as another test's subscriber times them.
    let _serial = serial();
    let mut world = World::new();
    let profile = Profile::default();
    world.insert_resource(profile.clone());
    world.init_resource::<Views>();
    world.init_resource::<marks::CameraNames>();
    world.insert_resource(marks::Timed(true));
    world.insert_resource(FrameCount(41));
    world.init_resource::<Ran>();
    world.init_resource::<Schedules>();
    world.add_schedule(Schedule::new(Drawn3d));
    let mut drawn = Schedule::new(Drawn2d);
    drawn.add_systems(|mut ran: ResMut<Ran>| ran.0 += 1);
    world.add_schedule(drawn);

    let shown = Handle::<bevy_image::Image>::default();
    let game = NormalizedRenderTarget::Image(ImageRenderTarget {
        handle: shown.clone(),
        scale_factor: 1.0,
    });
    let scene = world.spawn(extracted(Drawn3d, None)).id();
    let main = world.spawn(extracted(Drawn2d, Some(game.clone()))).id();
    let sorted = |entity: Entity, target: Option<NormalizedRenderTarget>| SortedCamera {
        entity,
        order: 0,
        target,
        output_mode: Default::default(),
    };
    world.insert_resource(SortedCameras(vec![sorted(main, Some(game)), sorted(scene, None)]));
    {
        let mut names = world.resource_mut::<marks::CameraNames>();
        names.names.insert(main, "Main Camera".into());
        names.engine = Some(scene);
        names.game_view = Some(shown.id());
    }

    world.run_system_once(marks::wrap_views).unwrap();
    for camera in [scene, main] {
        assert_eq!(world.get::<ExtractedCamera>(camera).unwrap().schedule, ProfiledView.intern());
    }
    let views = world.resource::<Views>();
    assert_eq!(views.by_entity[&main], (Drawn2d.intern(), 0));
    assert_eq!(views.by_entity[&scene], (Drawn3d.intern(), 1));
    assert_eq!(views.single, [Drawn2d.intern(), Drawn3d.intern()]);
    assert_eq!(
        profile.state().gpu.cameras.back(),
        Some(&(
            41,
            vec![
                super::Camera { label: "Game view", name: Some("Main Camera".into()) },
                super::Camera { label: "Scene view", name: None },
            ]
        ))
    );

    // Without Bevy's recorder, the camera's own schedule runs with no span around it.
    world.insert_resource(CurrentView(main));
    world.run_system_once(time_camera).unwrap();
    assert_eq!(world.resource::<Ran>().0, 1);

    world.insert_resource(marks::Timed(false));
    world.run_system_once(marks::wrap_views).unwrap();
    let views = world.resource::<Views>();
    assert!(views.by_entity.is_empty() && views.single.is_empty());
}
