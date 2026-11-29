//! Handing the frame loop to Bevy, and getting it back one frame at a time.
//!
//! # Why the loop has to move at all
//!
//! Until now the host drove: C# called `Run(dt)` when it wanted a frame, and Bevy's own schedule
//! advanced only when asked. That stops working the moment a window exists. `bevy_winit` installs
//! a runner that takes the thread and never gives it back - on some platforms `App::run` is
//! documented never to return at all - because a window belongs to an event loop and an event
//! loop wants to be the outermost thing in the process.
//!
//! So the host's frame becomes a **callback**: Bevy runs the loop, and once per frame it calls out
//! to whatever the host wants to do: what a host-driven loop does, in the same order, with the same
//! world.
//!
//! # The hard part is not the callback, it is reentrancy
//!
//! The callback fires from inside a Bevy system, which means Bevy has just handed that system a
//! `&mut World`. The callback then calls into C#, and the first thing C# does is reach back
//! through the FFI - for the same world, through the same handle. Two live `&mut` to one world is
//! undefined behavior, and it is undefined behavior that would work perfectly in testing.
//!
//! The rule that makes it sound is that **nothing holds a Rust reference while the host runs**:
//!
//! 1. Bevy gives an exclusive system `&mut World`.
//! 2. The system parks a pointer to that world in [`AbyssWorld`] - a transient borrow, ending on
//!    the same line.
//! 3. The system calls the host. No reference to the world or to the engine is alive. C# may
//!    re-enter as freely as it does from its own loop, and every FFI call takes its borrow,
//!    finishes, and releases it.
//! 4. The system clears the parked pointer, again transiently, and only then is Bevy's `&mut
//!    World` used again.
//!
//! The `&mut World` from step 1 is dormant for the whole of step 3, which is what makes the parked
//! pointer legitimate rather than an alias. That obligation lives in [`with_lent_world`] and
//! nowhere else, so it is one function's correctness rather than a rule anybody has to remember.
//!
//! # Running is terminal
//!
//! `App::run` moves the app into the runner and never returns it - after the loop ends there is no
//! app and no world, by Bevy's design rather than by choice here. The world handle therefore
//! reports [`AbyssError::AppExited`](crate::error::AbyssError::AppExited) for everything
//! afterwards, and can only be destroyed. Pretending otherwise would mean handing back a handle
//! whose contents had been dropped.
//!
//! # In a browser it starts and returns
//!
//! A page cannot be held: the browser calls it for each frame it draws and gets its thread back
//! between them. So Bevy's runner there starts the window's loop on the browser's frames and
//! returns at once (bevy_winit 0.20.1, `src/state.rs:1043-1045`), and [`run`] returns with it, zero,
//! the world alive and its loop running, the host called back from each frame as anywhere else.
//! Nothing comes back when it ends but the page's closing.
//!
//! # Which thread the host is called on
//!
//! The thread that called [`run`]. Bevy runs exclusive systems on the thread driving the schedule,
//! and the runner drives it on the thread it was started from, so a host with thread affinity -
//! which is most UI code - does not have to arrange anything.

use std::panic::{AssertUnwindSafe, catch_unwind, resume_unwind};
use std::time::Duration;

use bevy_app::{AppExit, FixedUpdate, ScheduleRunnerPlugin, Update};
// Bevy's, which is the standard library's but in a browser, where the standard library has no
// clock and the page's is read instead (bevy_platform 0.20.1, `src/time/mod.rs:5-12`).
use bevy_ecs::world::World;
use bevy_platform::time::Instant;
use bevy_time::TimePlugin;

use crate::error::AbyssResult;
use crate::time::{FrameTime, fixed_time, frame_time};
use crate::world::AbyssWorld;

/// The host's frame - a game's C# - in `Update`, so what must come before or after it can say so.
#[derive(bevy_ecs::schedule::SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct HostFrame;

/// The host's fixed step - a game's C# systems at the fixed rate - in `FixedUpdate`, once for each
/// of the fixed clock's steps, before `Update` as Bevy runs them.
#[derive(bevy_ecs::schedule::SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
pub struct HostFixed;

/// Runs `frame` with the Bevy world lent to `this`, holding no reference to `this` meanwhile.
///
/// The center of the reentrancy argument in the module docs. `frame` is free to reach `this`
/// through any pointer it likes, including from another language, because this function is not
/// holding a borrow of it.
///
/// # Safety
///
/// * `this` must point to a live [`AbyssWorld`] for the whole call.
/// * No Rust reference to that world may be alive across the call - the borrows this function
///   takes are transient, and one held by the caller would alias them.
/// * `world` must not be touched by the caller until this returns. It is lent, not shared.
pub unsafe fn with_lent_world<R>(
    this: *mut AbyssWorld,
    world: &mut World,
    frame: impl FnOnce() -> R,
) -> R {
    // SAFETY: the caller guarantees `this` is live and unaliased. The borrow ends at the semicolon,
    // which is the property the whole module rests on.
    let previous = unsafe { (*this).begin_lend(world) };

    // Caught and re-raised rather than left to unwind, so the lend is undone either way. A panic
    // crossing back through here and leaving the world lent would leave a pointer to a `&mut
    // World` that has stopped being dormant, which is worse than the panic.
    let result = catch_unwind(AssertUnwindSafe(frame));

    // SAFETY: as above.
    unsafe { (*this).end_lend(previous) };

    match result {
        Ok(value) => value,
        Err(payload) => resume_unwind(payload),
    }
}

/// Hands the frame loop to Bevy, calling `frame` once per frame until it or Bevy asks to stop.
///
/// `frame` receives the frame's time - the game's clock, and the real seconds since the previous
/// frame (see [`FrameTime`]) - and returns `true` to request that the loop end. It is called from
/// inside Bevy's `Update` schedule, so anything a plugin does in `PostUpdate` or later -
/// propagation, rendering - sees this frame's writes.
///
/// `fixed`, if there is one, is called once for each of the fixed clock's steps, from inside
/// `FixedUpdate`, which Bevy runs before `Update` as many times as the game's clock has moved on by
/// a step since the last; it is given the step as its time, and returns `true` to request that the
/// loop end as `frame` does.
///
/// **Every loop has a clock.** A world with none of Bevy's - no window, nothing drawn - is given
/// one as its loop starts, and the project's Time settings it was given are put on it
/// ([`crate::time::apply`]).
///
/// Returns the process exit code Bevy settled on: `0` for a clean exit, otherwise whatever an
/// `AppExit::Error` carried.
///
/// # This does not return until the loop ends
///
/// And when it does, the world is gone: see the module docs. The handle is good for destroying and
/// nothing else. In a browser it returns zero as soon as the loop has started, and the world goes
/// on; see the module docs.
///
/// # Errors
///
/// [`AbyssError::AppIsDriving`](crate::AbyssError::AppIsDriving) if a loop is already running, or [`AbyssError::AppExited`](crate::AbyssError::AppExited) if one
/// has already finished. Neither is recoverable, which is why they are reported rather than
/// asserted.
///
/// # Safety
///
/// As [`with_lent_world`]: `this` must be live for the whole call, which is the whole life of the
/// loop, and no Rust reference to it may be held across it.
pub unsafe fn run(
    this: *mut AbyssWorld,
    mut frame: impl FnMut(&FrameTime) -> bool + Send + Sync + 'static,
    fixed: Option<impl FnMut(&FrameTime) -> bool + Send + Sync + 'static>,
) -> AbyssResult<i32> {
    // The app comes out first, and the borrow ends here. Everything after this point reaches the
    // engine through the raw pointer, because the app - and so the world - now belongs to a runner
    // that will not give it back.
    let (mut app, windowed) = {
        // SAFETY: the caller guarantees `this` is live and unaliased.
        let world = unsafe { &mut *this };
        (world.detach_app()?, world.is_windowed())
    };

    // An `App` with no runner runs exactly one frame and returns - `run_once` is Bevy's default,
    // because an app that draws nothing has nothing to loop for. A function called `run` that ran
    // one frame would be a trap, so a loop is installed when nothing else will provide one.
    //
    // "Nothing else" means no window. A runner is claimed by whichever plugin was added last, so
    // installing a headless loop over `WinitPlugin`'s would take the event loop away from the
    // window: it would open and then never redraw or respond. Bevy offers no way to ask an `App`
    // whether its runner has been set, so the engine remembers instead - which is what
    // `is_windowed` is for.
    if !windowed && !app.is_plugin_added::<ScheduleRunnerPlugin>() {
        app.add_plugins(ScheduleRunnerPlugin::run_loop(Duration::ZERO));
    }

    // A game's clock, which its C# is given and its fixed steps are taken on, in every loop: a
    // world that draws nothing has had none, since the plugins that bring Bevy's are the window's,
    // the renderer's and animation's.
    if !app.is_plugin_added::<TimePlugin>() {
        let before = app.world().entities().count_spawned();
        app.add_plugins(TimePlugin);
        let added = app.world().entities().count_spawned().saturating_sub(before);

        // Its resources are entities, and the engine's, not the game's. SAFETY: as above; the
        // borrow ends at the semicolon.
        unsafe { (*this).count_as_internal(added) };
    }
    crate::time::apply(app.world_mut());

    let engine = EnginePtr(this);
    let mut previous = Instant::now();

    let host = move |world: &mut World| {
        // Names the whole binding rather than `engine.0`, which is what makes the closure capture
        // the `EnginePtr` wrapper. Capturing the bare pointer field - Rust's default, since 2021 -
        // would make the closure neither `Send` nor `Sync`, and the wrapper is where the claim
        // that it is safe to move across threads is actually argued.
        let engine = &engine;

        let now = Instant::now();
        let time = frame_time(world, now.duration_since(previous).as_secs_f32());
        previous = now;

        // SAFETY: `engine` points at the world the caller promised stays live for the loop, and
        // this closure runs on the schedule's own thread with no other reference to it alive -
        // Bevy's `&mut World` is the one below, and it is dormant for the duration of the call.
        let stop = unsafe { with_lent_world(engine.0, world, || frame(&time)) };

        // What the host's frame took, for the editor's Profiler.
        #[cfg(feature = "editor")]
        crate::profile::host(world, now.elapsed(), false);

        if stop {
            world.write_message(AppExit::Success);
        }
    };
    use bevy_ecs::schedule::IntoScheduleConfigs;
    app.add_systems(Update, host.in_set(HostFrame));

    if let Some(mut fixed) = fixed {
        let engine = EnginePtr(this);
        let step = move |world: &mut World| {
            // As `host` above: the wrapper captured whole, and the world lent for the call.
            let engine = &engine;
            let time = fixed_time(world);
            #[cfg(feature = "editor")]
            let started = Instant::now();

            // SAFETY: as for `host`.
            let stop = unsafe { with_lent_world(engine.0, world, || fixed(&time)) };

            #[cfg(feature = "editor")]
            crate::profile::host(world, started.elapsed(), true);

            if stop {
                world.write_message(AppExit::Success);
            }
        };
        app.add_systems(FixedUpdate, step.in_set(HostFixed));
    }

    // The editor's Profiler's marks, every plugin in and the order of the schedules what it will
    // be; see `profile`. Its resource is an entity, and the engine's, as the clock's are above.
    #[cfg(feature = "editor")]
    {
        let before = app.world().entities().count_spawned();
        crate::profile::install(&mut app);
        let added = app.world().entities().count_spawned().saturating_sub(before);

        // SAFETY: as above; the borrow ends at the semicolon.
        unsafe { (*this).count_as_internal(added) };
    }

    let exit = app.run();

    // SAFETY: as above. The runner has returned, so nothing else can be touching this. Not in a
    // browser, where the loop has only started, on the page's frames, and the world is the loop's
    // from now on; see the module docs.
    #[cfg(not(target_arch = "wasm32"))]
    unsafe {
        (*this).exited()
    };

    Ok(match exit {
        AppExit::Success => 0,
        AppExit::Error(code) => i32::from(code.get()),
    })
}

/// A pointer to the engine, carried into a Bevy system.
///
/// # Safety
///
/// Bevy requires a system to be `Send + Sync`, which a raw pointer is not. The assertion is sound
/// because of *where* it is dereferenced rather than because of what it points at: exclusive
/// systems run on the thread driving the schedule, which is the thread that called [`run`] and the
/// thread the pointer came from. Nothing else ever reads this field.
struct EnginePtr(*mut AbyssWorld);

// SAFETY: see the type's documentation.
unsafe impl Send for EnginePtr {}
// SAFETY: see the type's documentation.
unsafe impl Sync for EnginePtr {}

#[cfg(test)]
mod tests {
    use std::sync::Arc;
    use std::sync::atomic::{AtomicU32, Ordering};

    use bevy_app::ScheduleRunnerPlugin;
    use bevy_ecs::resource::Resource;
    use bevy_ecs::system::ResMut;

    use super::*;
    use crate::component::ComponentSpec;
    use crate::error::AbyssError;

    /// Drives a world with Bevy's headless runner, which is the same arrangement `bevy_winit`
    /// produces without needing a window: a runner owns the loop and the host is a callback.
    ///
    /// Everything about reentrancy that matters is identical either way, so it is tested here,
    /// where it can run in a test suite on any machine and under Miri.
    ///
    /// # Why this takes a pointer and not `&mut AbyssWorld`
    ///
    /// Because taking a reference is the mistake. A `&mut AbyssWorld` held across the loop is
    /// exactly the aliasing [`run`] forbids - the callback reaches the same world through a
    /// pointer, and the outer reference invalidates it. Miri catches it, and caught it here: the
    /// first version of this helper took `&mut AbyssWorld` and every test using the world from
    /// inside its frame failed under Miri while passing perfectly in an ordinary run.
    ///
    /// So a caller derives **one** raw pointer with `&raw mut` and uses that everywhere. The FFI
    /// does the same thing for the same reason, projecting straight off the handle pointer rather
    /// than through a reference.
    ///
    /// # Safety
    ///
    /// `world` must be live for the whole loop and no Rust reference to it may be held across it.
    unsafe fn run_headless(
        world: *mut AbyssWorld,
        frame: impl FnMut(f32) -> bool + Send + Sync + 'static,
    ) -> AbyssResult<i32> {
        // SAFETY: the caller's obligation; this borrow ends at the semicolon, before the loop.
        unsafe { &mut *world }
            .app_mut()
            .expect("the host still owns the app")
            .add_plugins(ScheduleRunnerPlugin::run_loop(std::time::Duration::ZERO));

        // The real seconds, as the host measured them before frames were given the game's clock.
        let mut frame = frame;

        // SAFETY: as above.
        unsafe {
            run(
                world,
                move |time: &FrameTime| frame(time.unscaled_delta),
                None::<fn(&FrameTime) -> bool>,
            )
        }
    }

    /// A counter the callback can write and the test can read after the loop ends.
    ///
    /// The callback is moved into a Bevy system that outlives the call, so anything it reports has
    /// to be shared rather than borrowed.
    fn counter() -> (Arc<AtomicU32>, Arc<AtomicU32>) {
        let shared = Arc::new(AtomicU32::new(0));
        (Arc::clone(&shared), shared)
    }

    #[test]
    fn the_host_is_called_once_per_frame_and_can_stop_the_loop() {
        let mut world = AbyssWorld::new();
        let engine = &raw mut world;
        let (frames, seen) = counter();

        // SAFETY: `engine` is the only pointer to `world` in play, and no reference to it is held
        // across the loop - see `run_headless`.
        let code = unsafe {
            run_headless(engine, move |_| frames.fetch_add(1, Ordering::SeqCst) + 1 == 5)
        }
        .unwrap();

        assert_eq!(code, 0);
        assert_eq!(seen.load(Ordering::SeqCst), 5);
    }

    /// The delta handed to the host is real elapsed time, not a placeholder.
    #[test]
    fn the_host_is_given_the_time_since_the_previous_frame() {
        let mut world = AbyssWorld::new();
        let engine = &raw mut world;
        let (frames, seen) = counter();
        let total = Arc::new(AtomicU32::new(0));
        let measured = Arc::clone(&total);

        // SAFETY: as above.
        unsafe {
            run_headless(engine, move |delta| {
                // Microseconds, so the sum is an integer without a float atomic.
                total.fetch_add((delta * 1e6) as u32, Ordering::SeqCst);
                frames.fetch_add(1, Ordering::SeqCst) + 1 == 20
            })
        }
        .unwrap();

        assert_eq!(seen.load(Ordering::SeqCst), 20);
        assert!(measured.load(Ordering::SeqCst) > 0, "every delta was zero");
    }

    /// A loop that draws nothing is given a clock, and the project's Time settings on it: a frame is
    /// given the game's time and the real time apart, and the fixed host is called once a step with
    /// the step, as many times as the game's clock has moved on by one - at half speed, half as
    /// many.
    #[test]
    fn a_loop_takes_fixed_steps_on_the_game_s_clock() {
        use std::sync::Mutex;

        use bevy_time::TimeUpdateStrategy;

        use crate::time::TimeSettings;

        let mut world = AbyssWorld::new();
        world
            .app_mut()
            .unwrap()
            .add_plugins(ScheduleRunnerPlugin::run_loop(Duration::ZERO))
            .insert_resource(TimeUpdateStrategy::ManualDuration(Duration::from_millis(50)));
        world
            .use_time_settings(TimeSettings {
                fixed_step: 0.025,
                scale: 0.5,
                ..TimeSettings::default()
            })
            .unwrap();
        let engine = &raw mut world;

        let frames: Arc<Mutex<Vec<FrameTime>>> = Arc::default();
        let steps: Arc<Mutex<Vec<FrameTime>>> = Arc::default();
        let (framed, stepped) = (Arc::clone(&frames), Arc::clone(&steps));

        // SAFETY: as above.
        unsafe {
            run(
                engine,
                move |time: &FrameTime| {
                    let mut framed = framed.lock().unwrap();
                    framed.push(*time);
                    framed.len() == 11
                },
                Some(move |time: &FrameTime| {
                    stepped.lock().unwrap().push(*time);
                    false
                }),
            )
        }
        .unwrap();

        let frames = frames.lock().unwrap();
        let steps = steps.lock().unwrap();
        assert!(frames.iter().all(|time| time.clocked == 1));
        assert!(
            frames[1..].iter().all(|time| (time.delta - 0.025).abs() < 1e-6),
            "half of each 50 ms frame: {frames:?}"
        );
        assert!(frames.iter().all(|time| (time.scale - 0.5).abs() < f32::EPSILON));

        // Ten frames after the first, a quarter of a second of the game's time, is ten steps.
        assert_eq!(steps.len(), 10);
        assert!(
            steps
                .iter()
                .all(|time| (time.delta - 0.025).abs() < 1e-6 && time.fixed_overstep == 0.0)
        );
        assert!((steps[9].elapsed - 0.25).abs() < 1e-9, "{:?}", steps[9]);
    }

    /// The property the whole module exists for: the host reaches the world from inside its own
    /// frame, through a pointer, while Bevy is the one holding it.
    #[test]
    fn the_host_can_use_the_world_from_inside_its_frame() {
        let mut world = AbyssWorld::new();
        let position = world.register_component(&ComponentSpec::new("Position", 12, 4)).unwrap();

        let engine = EnginePtr(&raw mut world);
        let engine_ptr = engine.0;
        let (frames, seen) = counter();
        let entities = Arc::new(AtomicU32::new(0));
        let counted = Arc::clone(&entities);

        let frame = move |_: f32| {
            // Names the whole binding so the closure captures the wrapper rather than the bare
            // pointer, which is what keeps it `Send + Sync`.
            let ptr = &engine;
            // SAFETY: the engine lends the world back for exactly this call, and nothing else
            // holds a reference to it while the callback runs.
            let engine = unsafe { &mut *ptr.0 };
            engine.spawn_batch(&[position], 2).unwrap();
            entities.store(engine.entity_count(), Ordering::SeqCst);
            frames.fetch_add(1, Ordering::SeqCst) + 1 == 3
        };

        // SAFETY: one pointer, no reference held across the loop.
        let code = unsafe { run_headless(engine_ptr, frame) }.unwrap();

        assert_eq!(code, 0);
        assert_eq!(seen.load(Ordering::SeqCst), 3);
        assert_eq!(counted.load(Ordering::SeqCst), 6, "three frames spawning two entities each");
    }

    /// Bevy's own systems run in the same frames, in their own schedules.
    ///
    /// Read from inside the callback rather than afterwards, because afterwards there is no world
    /// to read - which is itself the subject of the next test.
    #[test]
    fn bevys_schedules_advance_alongside_the_host() {
        #[derive(Resource, Default)]
        struct Ticks(u32);

        let mut world = AbyssWorld::new();
        world.app_mut().unwrap().init_resource::<Ticks>();
        world.app_mut().unwrap().add_systems(Update, |mut ticks: ResMut<Ticks>| ticks.0 += 1);

        let engine = EnginePtr(&raw mut world);
        let engine_ptr = engine.0;
        let (frames, seen) = counter();
        let ticks = Arc::new(AtomicU32::new(0));
        let observed = Arc::clone(&ticks);

        let frame = move |_: f32| {
            let ptr = &engine;
            // SAFETY: the world is lent for exactly this call.
            let seen = unsafe { (*ptr.0).bevy_world().resource::<Ticks>().0 };
            ticks.store(seen, Ordering::SeqCst);
            frames.fetch_add(1, Ordering::SeqCst) + 1 == 4
        };

        // SAFETY: as above.
        unsafe { run_headless(engine_ptr, frame) }.unwrap();

        assert_eq!(seen.load(Ordering::SeqCst), 4);

        // The host runs in `Update` alongside the counting system, so on the fourth frame it has
        // seen either three or four ticks depending on the order Bevy chose within the schedule.
        // Either is correct; what would not be is zero.
        let ticks = observed.load(Ordering::SeqCst);
        assert!((3..=4).contains(&ticks), "Bevy ticked {ticks} times across four frames");
    }

    /// The loop is terminal, and says so rather than handing back a hollow world.
    #[test]
    fn the_world_is_gone_once_the_loop_ends() {
        let mut world = AbyssWorld::new();

        // SAFETY: no reference to `world` is held across the loop.
        unsafe { run_headless(&raw mut world, |_| true) }.unwrap();

        assert!(!world.is_reachable());
        assert!(matches!(world.reachable(), Err(AbyssError::AppExited)));
        assert!(matches!(world.update_bevy(), Err(AbyssError::AppExited)));
        assert!(matches!(world.app_mut(), Err(AbyssError::AppExited)));
    }

    /// A second run is refused rather than racing the first.
    #[test]
    fn a_finished_loop_cannot_be_restarted() {
        let mut world = AbyssWorld::new();

        // SAFETY: as above.
        unsafe { run_headless(&raw mut world, |_| true) }.unwrap();

        // SAFETY: the world is live and nothing holds a reference to it.
        let again =
            unsafe { run(&raw mut world, |_: &FrameTime| true, None::<fn(&FrameTime) -> bool>) };
        assert!(matches!(again, Err(AbyssError::AppExited)));
    }
}
