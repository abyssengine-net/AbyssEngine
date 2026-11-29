//! What the engine's windows draw while Windows moves or sizes one of them: nothing while one is
//! moved by its title bar, the game going on all the same, and without waiting for the display
//! while one is sized.
//!
//! # Why a drag lagged
//!
//! Pressed on a window's title bar or its edge, Windows runs a loop of its own until the button is
//! let go of, moving or sizing the window as the pointer goes, on the thread the engine draws on.
//! That loop sends the windows `WM_PAINT`, which winit makes `RedrawRequested` and Bevy a frame,
//! and every frame asks for every window to be painted again (winit 0.30.13,
//! `src/platform_impl/windows/event_loop.rs:1276-1297`; bevy_winit 0.20.1, `src/state.rs:433-445`) -
//! so frames are drawn, one after another, by the loop that should be moving the window, and it
//! moves it only between them: in steps, behind the pointer. winit's own issue #4708 says so, for
//! the same winit, Bevy and a Vulkan device as the sample's. The sample's frame times bore it out,
//! the editor's own work in each under a millisecond: three refreshes of a 240 Hz display apart,
//! twelve and a half milliseconds, and at worst seventy, waiting for the display the longer while a
//! window is moved, and still twenty to forty at times with nothing waited for.
//!
//! # What is done
//!
//! Each window of the engine's is given a subclass as it is made, which hears Windows start and stop
//! moving or sizing it (`WM_ENTERSIZEMOVE`, `WM_EXITSIZEMOVE`) and moving it (`WM_MOVING`), every
//! other message going on to winit as it did.
//!
//! - **Moved by its title bar**, from the first `WM_MOVING` until it is let go of, every window of
//!   the engine's is painted by Windows itself (`DefWindowProcW`) and not by winit, which is the
//!   fix #4708 proposes for winit: the window goes with the pointer, showing what it last drew. The
//!   frames go on without it, each tick of a timer of the moved window's own handing winit the
//!   paint it runs one on, and the render world draws nothing for them ([`draw_nothing`]): the
//!   game's time, its physics and whatever it sends and hears go on, and nothing is drawn or waited
//!   for. Let go of, the window is asked to be painted again, and the frames are drawn again.
//! - **Sized**, every window that waits for the display is made not to (`PresentMode::AutoNoVsync`)
//!   while one is, and given back what it had once the last is let go of: the frames are drawn, as
//!   the window's new size has to be laid out, and drawn without waiting.

use std::collections::HashSet;
use std::sync::{LazyLock, Mutex};

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_render::camera::SortedCameras;
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_window::{PresentMode, RawHandleWrapper, Window};
use windows_sys::Win32::Foundation::{HWND, LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::Graphics::Gdi::{RDW_INTERNALPAINT, RedrawWindow};
use windows_sys::Win32::UI::Shell::{DefSubclassProc, RemoveWindowSubclass, SetWindowSubclass};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    DefWindowProcW, KillTimer, SetTimer, USER_TIMER_MINIMUM, WM_ENTERSIZEMOVE, WM_EXITSIZEMOVE,
    WM_MOVING, WM_NCDESTROY, WM_PAINT, WM_TIMER,
};

/// The subclass's number on a window, which nothing else of the engine's uses; and its timer's.
const HEARD: usize = 0xAB55;

/// How long the timer a moved window is given waits between frames, in milliseconds: the least a
/// timer can, which Windows' own tick makes a sixty-fourth of a second unless something has asked
/// it for a finer one.
const TICK: u32 = USER_TIMER_MINIMUM;

/// The windows Windows is moving or sizing now, by their handles; none, nearly always.
static MOVING: LazyLock<Mutex<HashSet<usize>>> = LazyLock::new(Mutex::default);

/// Of those, the ones being moved rather than sized.
static MOVED: LazyLock<Mutex<HashSet<usize>>> = LazyLock::new(Mutex::default);

/// On a window whose platform window has been given [`while_moved`].
#[derive(Component)]
pub(crate) struct Heard;

/// On a window that waits for the display, made not to while one is sized: what it had.
#[derive(Component)]
pub(crate) struct WaitedForTheDisplay(pub(crate) PresentMode);

/// Gives every window of the engine's that has a platform window, as its handle says, and has not
/// been given it yet [`while_moved`]; then has the windows that wait for the display not wait while
/// any is moved or sized, and wait again after. On the main thread, which a subclass has to be set
/// on and an exclusive system runs on.
pub(crate) fn present_while_moved(world: &mut World) {
    use raw_window_handle::RawWindowHandle;

    let mut fresh = world.query_filtered::<(Entity, &RawHandleWrapper), Without<Heard>>();
    let windows: Vec<(Entity, HWND)> = fresh
        .iter(world)
        .filter_map(|(entity, wrapper)| match wrapper.get_window_handle() {
            RawWindowHandle::Win32(handle) => Some((entity, handle.hwnd.get() as HWND)),
            _ => None,
        })
        .collect();
    for (entity, hwnd) in windows {
        // SAFETY: the handle is of a window winit made on this thread and still has, and the
        // subclass is taken away again as the window goes (`WM_NCDESTROY` below).
        if unsafe { SetWindowSubclass(hwnd, Some(while_moved), HEARD, 0) } != 0 {
            world.entity_mut(entity).insert(Heard);
        }
    }

    let moving = !MOVING.lock().is_ok_and(|moving| moving.is_empty());
    if moving {
        let mut waiting = world.query_filtered::<(Entity, &Window), Without<WaitedForTheDisplay>>();
        let found: Vec<(Entity, PresentMode)> = waiting
            .iter(world)
            .filter(|(_, window)| waits(window.present_mode))
            .map(|(entity, window)| (entity, window.present_mode))
            .collect();
        for (entity, had) in found {
            let mut window = world.entity_mut(entity);
            window.insert(WaitedForTheDisplay(had));
            if let Some(mut window) = window.get_mut::<Window>() {
                window.present_mode = PresentMode::AutoNoVsync;
            }
        }
    } else {
        let mut waited = world.query::<(Entity, &WaitedForTheDisplay)>();
        let found: Vec<(Entity, PresentMode)> =
            waited.iter(world).map(|(entity, had)| (entity, had.0)).collect();
        for (entity, had) in found {
            let mut window = world.entity_mut(entity);
            window.remove::<WaitedForTheDisplay>();
            if let Some(mut window) = window.get_mut::<Window>() {
                window.present_mode = had;
            }
        }
    }
}

/// Has the render world draw nothing for the frames run while a window is moved; with the
/// renderer, which has to be there to be added to.
pub(crate) fn draw_nothing_while_moved(app: &mut App) {
    if let Some(render) = app.get_sub_app_mut(RenderApp) {
        // After the lights' views are made for every camera, as ever, and before a window's image
        // is fetched for any (bevy_pbr 0.19.1, `src/lib.rs:399-401`; bevy_render 0.19.1,
        // `src/view/window/mod.rs:45` and `src/lib.rs:301-316`).
        render.add_systems(
            Render,
            draw_nothing.in_set(RenderSystems::CreateViews).after(bevy_pbr::prepare_lights),
        );
    }
}

/// While a window is moved, the render world's sorted cameras are none: no camera's schedule runs
/// (bevy_core_pipeline 0.19.1, `src/schedule.rs:133-145`), and no window's image is fetched, for no
/// camera draws into it, nor presented (bevy_render 0.19.1, `src/view/window/mod.rs:257-265`), as
/// Bevy leaves a window no camera draws into. What is in the game's world is still copied across
/// every frame as ever, so nothing a frame says is lost to the render world.
fn draw_nothing(mut sorted: ResMut<SortedCameras>) {
    if any_moved() {
        sorted.0.clear();
    }
}

/// Whether a window presenting so waits for the display.
fn waits(mode: PresentMode) -> bool {
    matches!(mode, PresentMode::AutoVsync | PresentMode::Fifo | PresentMode::FifoRelaxed)
}

/// Whether any window is being moved by its title bar now.
fn any_moved() -> bool {
    !MOVED.lock().is_ok_and(|moved| moved.is_empty())
}

/// Whether this window is.
fn is_moved(hwnd: HWND) -> bool {
    MOVED.lock().is_ok_and(|moved| moved.contains(&(hwnd as usize)))
}

/// The subclass: the window put among those being moved or sized as Windows starts, among those
/// moved as it is, and taken out as it stops or the window goes; painted by Windows itself while
/// any is moved, a frame run at each tick of the moved one's timer; every other message on to winit
/// as it was.
unsafe extern "system" fn while_moved(
    hwnd: HWND,
    message: u32,
    wparam: WPARAM,
    lparam: LPARAM,
    _subclass: usize,
    _data: usize,
) -> LRESULT {
    match message {
        WM_ENTERSIZEMOVE => {
            if let Ok(mut moving) = MOVING.lock() {
                moving.insert(hwnd as usize);
            }
        }
        WM_MOVING => {
            let first = MOVED.lock().is_ok_and(|mut moved| moved.insert(hwnd as usize));
            if first {
                // SAFETY: the window the message is for; the timer goes as the move ends or the
                // window does.
                unsafe { SetTimer(hwnd, HEARD, TICK, None) };
            }
        }
        WM_TIMER if wparam == HEARD && is_moved(hwnd) => {
            // The paint winit runs a frame on, handed to it at each tick while the window is
            // moved, which Windows' own paints no longer are.
            // SAFETY: a paint of the window the timer is on, to what is under this subclass.
            unsafe { DefSubclassProc(hwnd, WM_PAINT, 0, 0) };
            return 0;
        }
        WM_PAINT if any_moved() => {
            // Validated as Windows paints a window, and not handed to winit: none of Windows' own
            // paints is a frame while a window is moved by its title bar.
            // SAFETY: the message as it was sent, to the window it was sent to.
            return unsafe { DefWindowProcW(hwnd, message, wparam, lparam) };
        }
        WM_EXITSIZEMOVE => {
            let was_moved = MOVED.lock().is_ok_and(|mut moved| moved.remove(&(hwnd as usize)));
            if let Ok(mut moving) = MOVING.lock() {
                moving.remove(&(hwnd as usize));
            }

            // Asked to be painted again, which has the frames drawn again where a move stopped
            // them being.
            if was_moved {
                // SAFETY: the window the message is for, which exists while it is sent.
                unsafe {
                    KillTimer(hwnd, HEARD);
                    RedrawWindow(hwnd, core::ptr::null(), 0, RDW_INTERNALPAINT);
                }
            }
        }
        WM_NCDESTROY => {
            if let Ok(mut moved) = MOVED.lock() {
                moved.remove(&(hwnd as usize));
            }
            if let Ok(mut moving) = MOVING.lock() {
                moving.remove(&(hwnd as usize));
            }

            // SAFETY: the timer and the subclass this function is, on the window going.
            unsafe {
                KillTimer(hwnd, HEARD);
                RemoveWindowSubclass(hwnd, Some(while_moved), HEARD);
            }
        }
        _ => {}
    }

    // SAFETY: forwards the message this subclass was given, as a subclass must.
    unsafe { DefSubclassProc(hwnd, message, wparam, lparam) }
}

/// Has a window Windows is sizing, which waits for nothing meanwhile, present as `mode` once it is
/// let go of: what a game asks for while the player sizes its window. False where it is not being
/// sized, for the window itself to be told.
pub(crate) fn present_after_sizing(world: &mut World, window: Entity, mode: PresentMode) -> bool {
    match world.get_mut::<WaitedForTheDisplay>(window) {
        Some(mut had) => {
            had.0 = mode;
            true
        }
        None => false,
    }
}

/// What a window Windows is sizing presents as once it is let go of; none where it is not.
pub(crate) fn presented_after_sizing(world: &World, window: Entity) -> Option<PresentMode> {
    world.get::<WaitedForTheDisplay>(window).map(|had| had.0)
}

#[cfg(test)]
mod tests {
    use std::sync::atomic::{AtomicUsize, Ordering};
    use std::time::{Duration, Instant};

    use bevy_camera::CameraOutputMode;
    use bevy_ecs::system::RunSystemOnce;
    use bevy_render::camera::SortedCamera;
    use windows_sys::Win32::Foundation::RECT;
    use windows_sys::Win32::Graphics::Gdi::{InvalidateRect, UpdateWindow};
    use windows_sys::Win32::UI::WindowsAndMessaging::{
        CreateWindowExW, DestroyWindow, DispatchMessageW, MSG, PM_NOREMOVE, PM_REMOVE,
        PeekMessageW, SW_SHOWNOACTIVATE, SendMessageW, ShowWindow, WS_EX_NOACTIVATE,
        WS_EX_TOOLWINDOW, WS_POPUP,
    };

    use super::*;

    /// The windows being moved are the whole process's, so the tests that move one take turns.
    static ONE_AT_A_TIME: Mutex<()> = Mutex::new(());

    /// The paints that got past [`while_moved`] to what is under it, which is winit in the engine.
    static PAINTED: AtomicUsize = AtomicUsize::new(0);

    unsafe extern "system" fn counted(
        hwnd: HWND,
        message: u32,
        wparam: WPARAM,
        lparam: LPARAM,
        _subclass: usize,
        _data: usize,
    ) -> LRESULT {
        if message == WM_PAINT {
            PAINTED.fetch_add(1, Ordering::SeqCst);
        }
        // SAFETY: forwards the message this subclass was given.
        unsafe { DefSubclassProc(hwnd, message, wparam, lparam) }
    }

    /// Hands the window its messages as they come, as a loop of Windows' own would, until `done`
    /// says so or `within` has gone by; how many ticks of [`while_moved`]'s timer were among them.
    fn pump(hwnd: HWND, within: Duration, done: impl Fn() -> bool) -> usize {
        let until = Instant::now() + within;
        let mut ticks = 0;
        while !done() && Instant::now() < until {
            ticks += handed(hwnd);
            std::thread::sleep(Duration::from_millis(1));
        }
        ticks
    }

    /// Hands the window the messages waiting for it now; how many were ticks of the timer.
    fn handed(hwnd: HWND) -> usize {
        let mut ticks = 0;
        // SAFETY: a message is plain numbers, which zero is a value of each of.
        let mut message: MSG = unsafe { core::mem::zeroed() };
        // SAFETY: this thread's messages for the window, each handed to it as it is taken.
        while unsafe { PeekMessageW(&mut message, hwnd, 0, 0, PM_REMOVE) } != 0 {
            if message.message == WM_TIMER && message.wParam == HEARD {
                ticks += 1;
            }
            // SAFETY: the message just taken, for the window made by the test.
            unsafe { DispatchMessageW(&message) };
        }
        ticks
    }

    /// A window moved by its title bar is painted by Windows alone, from its first move until it is
    /// let go of, a tick of its own timer handed on as a paint all the while, and is asked to be
    /// painted again then; one sized, or left alone, is painted as ever.
    #[test]
    fn a_moved_window_is_painted_by_windows_alone() {
        let _turn = ONE_AT_A_TIME.lock().unwrap_or_else(|poisoned| poisoned.into_inner());
        let class: Vec<u16> = "STATIC\0".encode_utf16().collect();
        // Shown, as only a window shown is asked to be painted, but off every display, never in
        // front and with no taskbar button: nobody sees it, and it takes nobody's keys.
        // SAFETY: a window of a class Windows has, on this thread, destroyed below.
        let hwnd = unsafe {
            CreateWindowExW(
                WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                class.as_ptr(),
                core::ptr::null(),
                WS_POPUP,
                -32000,
                -32000,
                10,
                10,
                0,
                0,
                0,
                core::ptr::null(),
            )
        };
        assert_ne!(hwnd, 0);
        // SAFETY: the window made above; painted once now, as a window just shown is.
        unsafe {
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
            UpdateWindow(hwnd);
        }
        // SAFETY: the window made above; the subclass added last hears a message first.
        unsafe {
            assert_ne!(SetWindowSubclass(hwnd, Some(counted), 1, 0), 0);
            assert_ne!(SetWindowSubclass(hwnd, Some(while_moved), HEARD, 0), 0);
        }
        let mut rect = RECT { left: 0, top: 0, right: 10, bottom: 10 };
        let rect = &raw mut rect as LPARAM;
        // SAFETY: messages Windows sends a window it moves, to the window made above.
        let send = |message, lparam| unsafe { SendMessageW(hwnd, message, 0, lparam) };
        let painted = || PAINTED.load(Ordering::SeqCst);
        let asked_to_paint = || {
            // SAFETY: a message is plain numbers, which zero is a value of each of.
            let mut message: MSG = unsafe { core::mem::zeroed() };
            // SAFETY: looks at this thread's queue for the window, taking nothing from it.
            unsafe { PeekMessageW(&mut message, hwnd, WM_PAINT, WM_PAINT, PM_NOREMOVE) != 0 }
        };
        PAINTED.store(0, Ordering::SeqCst);

        send(WM_PAINT, 0);
        assert_eq!(painted(), 1, "left alone, it is painted as ever");

        let among = |set: &Mutex<HashSet<usize>>| set.lock().unwrap().contains(&(hwnd as usize));
        send(WM_ENTERSIZEMOVE, 0);
        assert!(among(&MOVING) && !among(&MOVED));
        send(WM_PAINT, 0);
        assert_eq!(painted(), 2, "sized, it is painted as ever");

        send(WM_MOVING, rect);
        send(WM_PAINT, 0);
        send(WM_MOVING, rect);
        // SAFETY: the window made above, painted again where all of it is to be.
        unsafe {
            InvalidateRect(hwnd, core::ptr::null(), 0);
            UpdateWindow(hwnd);
        }
        assert_eq!(painted(), 2, "moved, Windows paints it");
        assert!(!asked_to_paint(), "moved, Windows paints all of it, and is not asked again");

        // A timer of something else's on the window is no frame.
        // SAFETY: a tick of another timer, to the window made above.
        unsafe { SendMessageW(hwnd, WM_TIMER, 7, 0) };
        assert_eq!(painted(), 2, "moved, another timer's tick is not a paint");

        // Moved on and on, faster than the timer ticks, as a pointer moves a window many times
        // between two: the timer set as the move began, and not again, ticks through it.
        let until = Instant::now() + Duration::from_secs(2);
        let mut ticks = 0;
        while painted() == 2 && Instant::now() < until {
            send(WM_MOVING, rect);
            ticks += handed(hwnd);
        }
        assert!(
            ticks >= 1 && painted() > 2,
            "moved, each tick of its timer is handed on as a paint"
        );

        send(WM_EXITSIZEMOVE, 0);
        assert!(asked_to_paint(), "let go of, it is asked to be painted again");
        assert!(!among(&MOVING) && !among(&MOVED));
        // Looked at, the paint asked for is taken: Windows hands one asked for so only once.
        let ticked = painted();
        send(WM_PAINT, 0);
        assert_eq!(painted(), ticked + 1, "let go of, it is painted as ever");

        // A tick Windows had already made may come after the timer is taken away, and then is
        // handed on as it is: three refreshes of the timer would come if it were still there.
        let after = painted();
        assert!(pump(hwnd, Duration::from_millis(60), || false) <= 1);
        // SAFETY: a tick of the timer that was, to the window made above.
        unsafe { SendMessageW(hwnd, WM_TIMER, HEARD, 0) };
        assert_eq!(painted(), after, "let go of, a tick is a paint no longer");

        // Gone while it is moved, it is moved no longer.
        send(WM_ENTERSIZEMOVE, 0);
        send(WM_MOVING, rect);
        // SAFETY: the window made above, which nothing uses after.
        unsafe { DestroyWindow(hwnd) };
        assert!(MOVING.lock().unwrap().is_empty());
        assert!(MOVED.lock().unwrap().is_empty());
    }

    /// While a window is moved the render world's sorted cameras are none, and once none is they
    /// are left as Bevy sorted them.
    #[test]
    fn nothing_is_drawn_while_a_window_is_moved() {
        let _turn = ONE_AT_A_TIME.lock().unwrap_or_else(|poisoned| poisoned.into_inner());
        let mut world = World::new();
        let camera = world.spawn_empty().id();
        let sorted = || {
            SortedCameras(vec![SortedCamera {
                entity: camera,
                order: 0,
                target: None,
                output_mode: CameraOutputMode::Skip,
            }])
        };
        let cameras = |world: &World| world.resource::<SortedCameras>().0.len();

        world.insert_resource(sorted());
        world.run_system_once(draw_nothing).unwrap();
        assert_eq!(cameras(&world), 1, "nothing moved, every camera draws");

        MOVED.lock().unwrap().insert(0x1234);
        world.run_system_once(draw_nothing).unwrap();
        assert_eq!(cameras(&world), 0, "a window moved, none does");

        MOVED.lock().unwrap().remove(&0x1234);
        world.insert_resource(sorted());
        world.run_system_once(draw_nothing).unwrap();
        assert_eq!(cameras(&world), 1, "let go of, every camera draws again");
    }

    /// A window that waits for the display is made not to while one is moved or sized, and given
    /// back what it had after; one that never waited is left as it is.
    #[test]
    fn a_window_waits_for_the_display_again_once_none_is_moved() {
        let _turn = ONE_AT_A_TIME.lock().unwrap_or_else(|poisoned| poisoned.into_inner());
        let mut world = World::new();
        let waiting =
            world.spawn(Window { present_mode: PresentMode::AutoVsync, ..Default::default() }).id();
        let never =
            world.spawn(Window { present_mode: PresentMode::Immediate, ..Default::default() }).id();
        let mode =
            |world: &World, entity| world.get::<Window>(entity).map(|window| window.present_mode);

        MOVING.lock().unwrap().insert(0x1234);
        present_while_moved(&mut world);
        assert_eq!(mode(&world, waiting), Some(PresentMode::AutoNoVsync));
        assert_eq!(mode(&world, never), Some(PresentMode::Immediate));

        // Still moved: nothing changes again.
        present_while_moved(&mut world);
        assert_eq!(mode(&world, waiting), Some(PresentMode::AutoNoVsync));

        MOVING.lock().unwrap().remove(&0x1234);
        present_while_moved(&mut world);
        assert_eq!(mode(&world, waiting), Some(PresentMode::AutoVsync));
        assert_eq!(mode(&world, never), Some(PresentMode::Immediate));
        assert!(world.get::<WaitedForTheDisplay>(waiting).is_none());
    }
}
