//! Opening a window, which is where Bevy takes the frame loop for good.
//!
//! Installing a window spawns a `Window` entity, for which `bevy_winit` creates the platform
//! window, and `WinitPlugin` builds the event loop at once and claims the app's runner, so from
//! then on only [`crate::app::run`] advances the app: `update_bevy` would not pump the platform's
//! messages, and the window would stop responding. So a world has a window only when its
//! [`WorldSetup`](crate::WorldSetup) names one; a headless world (tests, benchmarks, a dedicated
//! server) pays for none of it.
//!
//! `winit` builds the event loop when the plugin is added and expects the main thread, so a world
//! with a window is created from `main` and [`crate::app::run`] called from there. A host whose
//! own toolkit wants the main thread can set [`WindowSpec::embedded`], which enables
//! `WinitPlugin::run_on_any_thread` (bevy_winit 0.20.1, `src/lib.rs:76`), and reparent the
//! window from [`window_handle`]. Only on Windows and Linux: on macOS, AppKit and any hosting
//! toolkit both need the main thread, so the flag is ignored and the window opens on its own.

use bevy_app::App;
use bevy_window::{PresentMode, Window, WindowPlugin, WindowResolution};

use crate::error::{AbyssError, AbyssResult};

#[cfg(target_os = "windows")]
pub(crate) mod moving;

/// How the engine should open its window.
#[derive(Debug, Clone)]
pub struct WindowSpec {
    /// Text in the title bar.
    pub title: String,
    /// Width in logical pixels.
    pub width: u32,
    /// Height in logical pixels.
    pub height: u32,
    /// Whether to wait for vertical blank when presenting.
    ///
    /// Has no effect until there is a renderer; carried now because it belongs to the window's
    /// description rather than to the drawing, and adding it later would change the ABI.
    pub vsync: bool,
    /// Whether this window is going to be embedded in another application's.
    ///
    /// One flag, as reparenting needs all three: **no decorations**, or it is a window dropped
    /// inside a panel; **not visible at first**, or a top-level window flashes before it is
    /// reparented; and **the event loop off the main thread**, which the host keeps
    /// (`WinitPlugin::run_on_any_thread`, bevy_winit 0.20.1, `src/lib.rs:76`). The last does not
    /// work on macOS, where the flag is accepted and the window opens as its own.
    pub embedded: bool,
    /// Whether the window fills the screen it opens on without a border, the desktop's resolution
    /// kept: Borderless Fullscreen, as a game's Player says.
    pub borderless: bool,
    /// Whether a player can resize the window.
    pub resizable: bool,
    /// Where the window's client area's top left corner goes on the desktop, in physical pixels,
    /// where it was when it was last open, say; `None` for where the platform puts a new window.
    /// A place on no monitor any more is not kept: the window opens in the middle of the
    /// primary one. See [`place_clients`].
    pub position: Option<(i32, i32)>,
    /// Whether the window opens maximized: at `position` first, so that it goes back there when it
    /// is restored.
    pub maximized: bool,
}

impl Default for WindowSpec {
    fn default() -> Self {
        Self {
            title: "AbyssEngine".to_string(),
            width: 1280,
            height: 720,
            vsync: true,
            embedded: false,
            borderless: false,
            resizable: true,
            position: None,
            maximized: false,
        }
    }
}

/// Installs windowing into `app`.
///
/// After this the app has a runner of its own and must be driven with [`crate::app::run`]; see the
/// module docs.
///
/// # Panics
///
/// `winit` panics if the event loop cannot be built, which on a desktop means it was asked for off
/// the main thread: a mistake about process structure, not a condition a caller can answer, and
/// winit's message says more than a status code.
pub fn open_window(app: &mut App, spec: &WindowSpec) {
    // A world has Bevy's input from when it is made (see `crate::input::actions`); this is for an
    // app that is not a world's.
    if !app.is_plugin_added::<bevy_input::InputPlugin>() {
        app.add_plugins(bevy_input::InputPlugin);
    }
    // Gamepads, read through `gilrs` by Bevy's own plugin, which keeps its rumble by the clock
    // (bevy_gilrs 0.20.1, `src/rumble.rs:131-132`) and so needs it to be there. Not on Android or
    // iOS, where gilrs reads none and says so in the log as it starts, as an error. Nor in a game
    // built without gamepads (the `gamepads` feature), which reads none.
    if !app.is_plugin_added::<bevy_time::TimePlugin>() {
        app.add_plugins(bevy_time::TimePlugin);
    }
    #[cfg(all(feature = "gamepads", not(any(target_os = "android", target_os = "ios"))))]
    app.add_plugins(bevy_gilrs::GilrsPlugin);
    app.add_plugins(bevy_a11y::AccessibilityPlugin);

    let (primary, placing) = primary_of(spec);

    app.add_plugins(WindowPlugin {
        primary_window: Some(primary),
        // Both upstream defaults assume every window is the game's (bevy_window 0.20.1,
        // `src/lib.rs:57`). With windows opened beside the primary - see `spawn_secondary` - the
        // first keeps the app running after its main window has gone, and the second despawns a
        // window whenever the platform asks, from under whoever is drawing into it. The primary
        // still closes the way it always did; see `close_when_requested` below.
        exit_condition: bevy_window::ExitCondition::OnPrimaryClosed,
        close_when_requested: false,
        ..Default::default()
    });

    {
        use bevy_ecs::schedule::IntoScheduleConfigs;
        app.add_systems(bevy_app::Last, close_when_requested.before(bevy_window::ExitSystems));
    }

    // A window is put where its client area was asked to be, its frame around it, the primary
    // where it was last as a window opened beside it is; see `place_clients`.
    app.add_systems(bevy_app::Last, place_clients);

    // The pointer held over a window only while it has focus, and inside it; see `hold_cursors`.
    // Before `Last`, where Bevy hands both to the platform in the same frame.
    app.add_systems(bevy_app::PostUpdate, hold_cursors);

    // Whether the game is in the background, on a phone; see `crate::background`.
    crate::background::install(app);

    // The input method where a text field of the caller's own drawing asked for it, after a game's
    // text field puts its caret in the primary; see `set_input_method`.
    {
        use bevy_ecs::schedule::IntoScheduleConfigs;
        let applying = apply_input_method
            .run_if(bevy_ecs::schedule::common_conditions::resource_exists::<InputMethod>);
        #[cfg(feature = "ui")]
        let applying = applying.after(bevy_ui_widgets::ImeSystems::UpdatePosition);
        app.add_systems(bevy_app::PostUpdate, applying);
    }
    if let Some(placing) = placing {
        let world = app.world_mut();
        let found = world
            .query_filtered::<bevy_ecs::entity::Entity, bevy_ecs::query::With<bevy_window::PrimaryWindow>>()
            .iter(world)
            .next();
        if let Some(entity) = found {
            world.entity_mut(entity).insert(placing);
        }
    }

    // No window is tied to the monitor it is on. Upstream links each to its monitor and despawns
    // what is linked with it (bevy_window 0.20.1, `src/monitor.rs:60`, `linked_spawn`), and a
    // monitor goes whenever the platform stops listing it, a Mac's display asleep or a screen
    // unplugged (bevy_winit 0.20.1, `src/system.rs:239`): every window on it, the primary among
    // them, would go, ending the app with unsaved work. The link is put on again only as a window
    // changes (`:471-487`), and nothing here reads it; a window's monitor is the platform's to say
    // (`monitors`).
    app.add_observer(off_monitor);

    // Every window held to the process's end once the app is told to exit, on Apple's systems; see
    // `keep_windows_at_exit`.
    #[cfg(target_vendor = "apple")]
    {
        use bevy_ecs::schedule::IntoScheduleConfigs;
        app.add_systems(bevy_app::Last, keep_windows_at_exit.after(bevy_window::ExitSystems));
    }

    // No window draws while the platform moves one by its title bar, the game going on at a tick
    // of the moved one's own, and none waits for the display while it sizes one; see `moving`.
    #[cfg(target_os = "windows")]
    app.add_systems(bevy_app::Last, moving::present_while_moved);

    // On iOS, the app's delegate the build writes where a package's Swift names one to be handed
    // UIKit's callbacks (`dotnet/build/ios/AbyssDelegates.swift`), made by UIKit as the event loop
    // starts the app; winit sets none of its own, and passes over a name no class has.
    #[cfg(target_os = "ios")]
    winit::platform::ios::use_application_delegate("AbyssApplicationDelegate");

    // Last, and the ordering is load-bearing: a plugin claims the runner when it is added, so
    // anything installed after this would take it back. `crate::app::run` knows not to install its
    // headless loop once a window exists, which is the other half of the same rule.
    app.add_plugins(bevy_winit::WinitPlugin { run_on_any_thread: spec.embedded });
}

/// The primary window `spec` asks for, and where it is put once it is made, if anywhere (see
/// [`place_clients`]): kept hidden until it is there where the platform frames a hidden window
/// ([`HIDDEN_UNTIL_PLACED`]), so that it is first seen where it was asked to be and as big, and
/// maximized from the first where it was.
fn primary_of(spec: &WindowSpec) -> (Window, Option<PlaceClient>) {
    let placed = spec.position.filter(|_| !spec.embedded && !spec.borderless);
    let mut primary = Window {
        title: spec.title.clone(),
        resolution: WindowResolution::new(spec.width, spec.height),
        position: placed.map_or(bevy_window::WindowPosition::Automatic, |(x, y)| {
            bevy_window::WindowPosition::At(bevy_math::IVec2::new(x, y))
        }),
        decorations: !spec.embedded,
        visible: !spec.embedded,
        // Borderless across the screen it opens on, the desktop's resolution kept: what a game's
        // Player calls Borderless Fullscreen.
        mode: if spec.borderless {
            bevy_window::WindowMode::BorderlessFullscreen(bevy_window::MonitorSelection::Current)
        } else {
            bevy_window::WindowMode::Windowed
        },
        resizable: spec.resizable,
        present_mode: if spec.vsync { PresentMode::AutoVsync } else { PresentMode::AutoNoVsync },
        // In a browser, the page's canvas, `<canvas id="abyss">`, drawn at the size of whatever
        // holds it; and the keys and the wheel the game's, not the page's to scroll with.
        #[cfg(target_arch = "wasm32")]
        canvas: Some("#abyss".into()),
        #[cfg(target_arch = "wasm32")]
        fit_canvas_to_parent: true,
        #[cfg(target_arch = "wasm32")]
        prevent_default_event_handling: true,
        ..Default::default()
    };
    // Maximized where it was put, or at once where it was put nowhere: maximizing it first would
    // be undone by its being moved by its frame (`place_clients`).
    if spec.maximized && placed.is_none() && !spec.embedded && !spec.borderless {
        primary.set_maximized(true);
    }

    let placing = placed.map(|(x, y)| {
        primary.visible &= !HIDDEN_UNTIL_PLACED;
        PlaceClient {
            at: bevy_math::IVec2::new(x, y),
            frames: 0,
            maximize: spec.maximized,
            show: HIDDEN_UNTIL_PLACED,
        }
    });
    (primary, placing)
}

/// Which platform's window handle [`window_handle`] returned.
///
/// The number is part of the ABI, because the thing on the other side has to know what kind of
/// pointer it is holding before it can do anything with it.
pub mod handle_kind {
    /// Nothing: no window, or one whose handle the engine does not know how to report.
    pub const NONE: u32 = 0;
    /// A Win32 `HWND`.
    pub const WIN32: u32 = 1;
    /// An Xlib window id.
    pub const XLIB: u32 = 2;
    /// A Wayland `wl_surface` pointer.
    pub const WAYLAND: u32 = 3;
    /// An AppKit `NSView` pointer.
    pub const APPKIT: u32 = 4;
}

/// The operating system's handle for the engine's window, and which kind it is.
///
/// For a host that reparents the window into itself (see [`WindowSpec::embedded`]), which needs
/// only the handle Bevy keeps: `RawHandleWrapper::get_window_handle` is public (bevy_window 0.20.1,
/// `src/raw_handle.rs:87`).
///
/// `None` until the window exists, which is after the first frame: `bevy_winit` creates the real
/// window when it first runs, not when the plugin is added.
pub fn window_handle(world: &bevy_ecs::world::World) -> Option<(u32, u64)> {
    // Takes the world rather than the `App`, because the one caller that matters asks from inside
    // the frame callback - where Bevy has lent the world out and the app is nobody's to borrow.
    let mut windows = world
        .try_query_filtered::<&bevy_window::RawHandleWrapper, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>()
        ?;

    let wrapper = windows.iter(world).next()?;
    Some(handle_kind_and_value(wrapper))
}

/// The handle a window's wrapper holds, and which kind it is.
#[cfg_attr(
    not(windows),
    allow(clippy::unnecessary_cast, reason = "an X window is a c_ulong, 32 bits on Windows alone")
)]
fn handle_kind_and_value(wrapper: &bevy_window::RawHandleWrapper) -> (u32, u64) {
    use raw_window_handle::RawWindowHandle;

    match wrapper.get_window_handle() {
        RawWindowHandle::Win32(handle) => (handle_kind::WIN32, handle.hwnd.get() as u64),
        RawWindowHandle::Xlib(handle) => (handle_kind::XLIB, handle.window as u64),
        RawWindowHandle::Wayland(handle) => (handle_kind::WAYLAND, handle.surface.as_ptr() as u64),
        RawWindowHandle::AppKit(handle) => (handle_kind::APPKIT, handle.ns_view.as_ptr() as u64),
        // Deliberately not a panic and not an error: a platform the engine cannot name a handle
        // for is one where a docked viewport is not available, which is a fact for the editor to
        // act on rather than a failure.
        _ => (handle_kind::NONE, 0),
    }
}

/// How big the window is, in logical pixels, and how many physical pixels one of those is.
///
/// `None` until the window exists, as with [`window_handle`]. Logical pixels are what an interface
/// lays out in (font sizes, panel widths, the cursor in the input snapshot); the factor is what a
/// rasterizer needs, as text drawn at a logical size and scaled up blurs.
pub fn window_size(world: &bevy_ecs::world::World) -> Option<(f32, f32, f32)> {
    let mut windows = world
        .try_query_filtered::<&bevy_window::Window, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>(
        )?;

    let window = windows.iter(world).next()?;

    Some((window.width(), window.height(), window.resolution.scale_factor()))
}

/// Sets the window's icon: the small one in its title bar, and on Windows the large one in the
/// taskbar too.
///
/// Returns whether it was applied; `false` before the first frame, when there is no window yet,
/// as for [`window_size`]. An executable's icon is not its window's: the shell reads the file's
/// resource, while a window shows what it was given, or the system default. `bevy_window::Window`
/// has no icon field (bevy_window 0.20.1, `src/window.rs`), so this sets the platform window,
/// which upstream keeps in the public thread-local `WINIT_WINDOWS` (bevy_winit 0.20.1,
/// `src/lib.rs:56`, `src/winit_windows.rs:337`). It is populated only on the event loop's thread,
/// where frame callbacks run; asked from elsewhere it finds no window, as when asked too early.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowIcon`] if the file cannot be read or decoded, or the window system
/// refuses the pixels.
pub fn set_icon(world: &bevy_ecs::world::World, path: &str) -> AbyssResult<bool> {
    // Asked before the file is read, so that the ordinary case of being one frame early costs
    // nothing. The caller is expected to try again.
    let Some(entity) = primary_window(world) else {
        return Ok(false);
    };

    let (pixels, width, height) = read_icon(path)?;
    give_icon(entity, pixels, width, height, path)
}

/// Gives the window `entity` is the pixels of an icon, decoded; whether it was there to give them.
fn give_icon(
    entity: bevy_ecs::entity::Entity,
    pixels: Vec<u8>,
    width: u32,
    height: u32,
    what: &str,
) -> AbyssResult<bool> {
    let icon = winit::window::Icon::from_rgba(pixels, width, height)
        .map_err(|why| AbyssError::InvalidWindowIcon(format!("{what}: {why}")))?;

    Ok(bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        let Some(window) = windows.get_window(entity) else {
            return false;
        };

        // Two icons on Windows, and the one everybody notices is the second. `set_window_icon`
        // sets only the small one -- the title bar and the Alt+Tab list -- because that is all the
        // cross-platform call means (winit 0.30.13, `src/platform_impl/windows/window.rs:886`).
        // The taskbar button reads the big one, which is behind the platform extension.
        #[cfg(target_os = "windows")]
        {
            use winit::platform::windows::WindowExtWindows;
            window.set_taskbar_icon(Some(icon.clone()));
        }

        window.set_window_icon(Some(icon));
        true
    }))
}

/// The icon resource a built game's executable carries its icon as: the group a build writes as
/// resource 1, which Explorer shows the executable by too.
pub const EXECUTABLE_ICON: u16 = 1;

/// The icon a built game's executable carries where its platform keeps none in an executable - on
/// Linux, a PNG linked into it, which its `main` gives here before the game starts.
static CARRIED_ICON: std::sync::OnceLock<&'static [u8]> = std::sync::OnceLock::new();

/// Says what icon the executable carries, as an image file's bytes, for
/// [`set_icon_from_executable`] to give its window on a platform whose executables carry no icon of
/// their own. The first one said is kept.
pub fn carry_icon(image: &'static [u8]) {
    let _ = CARRIED_ICON.set(image);
}

/// Sets the window's icon from the executable's own, [`EXECUTABLE_ICON`]: at the title bar's size
/// and the taskbar's, each the image the executable carries for it. Returns whether it was set -
/// false before the window exists, as [`set_icon`] says.
///
/// Elsewhere than Windows an executable carries no icon its window can read: the window is given
/// the one its `main` said it carries ([`carry_icon`]), as a Linux window shows what it is given,
/// and where it said none there is nothing to set and it is done: true. A Mac's windows have no
/// icons; its application shows its bundle's.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowIcon`] when the executable carries no icon there, or one that cannot
/// be decoded.
pub fn set_icon_from_executable(world: &bevy_ecs::world::World) -> AbyssResult<bool> {
    let Some(entity) = primary_window(world) else {
        return Ok(false);
    };

    #[cfg(target_os = "windows")]
    {
        use winit::platform::windows::IconExtWindows;

        // The icon group by its number, from the executable this is, at the size asked: Windows
        // picks the image the group has for it, and scales another where it has none (winit
        // 0.30.13, `src/platform/windows.rs:685-697`).
        let load = |side: u32| {
            winit::window::Icon::from_resource(
                EXECUTABLE_ICON,
                Some(winit::dpi::PhysicalSize::new(side, side)),
            )
            .map_err(|why| AbyssError::InvalidWindowIcon(format!("the executable's icon: {why}")))
        };
        let (small, big) = (load(16)?, load(32)?);

        Ok(bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
            let Some(window) = windows.get_window(entity) else {
                return false;
            };

            use winit::platform::windows::WindowExtWindows;
            window.set_taskbar_icon(Some(big));
            window.set_window_icon(Some(small));
            true
        }))
    }

    #[cfg(not(target_os = "windows"))]
    {
        let Some(image) = CARRIED_ICON.get() else {
            return Ok(true);
        };

        let what = "the executable's icon";
        let (pixels, width, height) = decode_icon(image, "png", what)?;
        give_icon(entity, pixels, width, height, what)
    }
}

/// The entity `bevy_window` calls the primary window, if there is one.
fn primary_window(world: &bevy_ecs::world::World) -> Option<bevy_ecs::entity::Entity> {
    let mut windows = world
        .try_query_filtered::<bevy_ecs::entity::Entity, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>(
        )?;

    windows.iter(world).next()
}

// ---------------------------------------------------------------------------------------------
// Windows besides the first
// ---------------------------------------------------------------------------------------------
//
// An editor whose panels can be torn off onto another monitor needs the engine to open more
// windows than one, and to move, size, show and close them on request. That is all this is: the
// engine does not know what is drawn in them or why, the same way the painted interface does not
// know what Dear ImGui is. Each is an ordinary Bevy window, so `bevy_winit` creates, updates and
// destroys the real one exactly as it does the primary.

/// Marks a window the engine opened beside the primary one.
///
/// Every call that moves, sizes, shows or closes a window checks for this, so a caller holding a
/// number reaches the windows it asked for and no others - not the primary, which belongs to the
/// frame loop, and not a window some plugin opened for reasons of its own.
#[derive(bevy_ecs::prelude::Component, Debug, Clone, Copy, Default)]
pub struct SecondaryWindow;

/// The platform asked for this window to close, and nobody has answered yet.
///
/// A secondary window is not closed when the platform asks - see [`close_when_requested`] - so
/// the request is kept here until [`state`] reports it, once.
#[derive(bevy_ecs::prelude::Component, Debug, Clone, Copy, Default)]
pub struct CloseRequested;

/// Whether the platform's request to close the primary window is the frame loop's to answer.
///
/// Not held, the primary closes when asked, as upstream's does, and the application with it. Held,
/// the request is kept as a [`CloseRequested`] the way a secondary window's is, and [`state`]
/// reports it once: an editor with work not yet saved asks about it first, and then closes or
/// does not. Set with [`hold_close`].
#[derive(bevy_ecs::prelude::Resource, Debug, Clone, Copy, Default)]
pub struct HoldClose(pub bool);

/// How a secondary window should behave. Bits, and part of the ABI.
pub mod window_flags {
    /// Take the keyboard when it appears. Without it the window opens behind whatever has focus -
    /// which is what a tooltip wants and a panel does not.
    pub const FOCUS_ON_APPEAR: u32 = 1 << 0;
    /// Appear in the taskbar. Windows only; ignored elsewhere, as upstream ignores it.
    pub const TASKBAR: u32 = 1 << 1;
    /// Stay above every ordinary window.
    pub const TOPMOST: u32 = 1 << 2;
    /// Have the platform's title bar and border. A window whose content draws its own has
    /// neither.
    pub const DECORATED: u32 = 1 << 3;
    /// No minimize button in that title bar: a window that belongs to another, as a torn-off
    /// panel belongs to the editor's, is minimized with it rather than on its own.
    pub const NO_MINIMIZE: u32 = 1 << 4;
}

/// What a window is doing, in the desktop's physical pixels.
///
/// `#[repr(C)]`, 24 bytes, mirrored in C#. The position and size are the **client area's** - where
/// drawing lands - not the frame's, because that is what somebody mapping a cursor onto a panel
/// needs; for an undecorated window the two are the same.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct WindowState {
    /// Left edge of the client area, from the left of the primary monitor.
    pub x: i32,
    /// Top edge of the client area, from the top of the primary monitor.
    pub y: i32,
    /// Width of the client area.
    pub width: u32,
    /// Height of the client area.
    pub height: u32,
    /// How many physical pixels one logical pixel is on the monitor the window is on.
    pub scale: f32,
    /// See [`state_flags`].
    pub flags: u32,
}

/// Bits in [`WindowState::flags`]. Part of the ABI.
pub mod state_flags {
    /// The platform's window exists. Clear for the frame or two between asking for a window and
    /// `bevy_winit` creating it, when everything else reported is what was asked for.
    pub const CREATED: u32 = 1 << 0;
    /// It has the keyboard.
    pub const FOCUSED: u32 = 1 << 1;
    /// It is minimized.
    pub const MINIMIZED: u32 = 1 << 2;
    /// The cursor is over it.
    pub const HOVERED: u32 = 1 << 3;
    /// The platform asked for it to close since the last time anybody looked. Reported once.
    pub const CLOSE_REQUESTED: u32 = 1 << 4;
    /// It is maximized: its place and size are the monitor's, and not the ones it goes back to.
    pub const MAXIMIZED: u32 = 1 << 5;
    /// It is full screen - a Mac's, its green button's - or going into it or coming out: its place
    /// and size are its screen's, or on their way, and not the ones it goes back to.
    pub const FULL_SCREEN: u32 = 1 << 6;
}

/// One display, in the desktop's physical pixels. `#[repr(C)]`, 24 bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct MonitorRow {
    /// Left edge, from the left of the primary monitor.
    pub x: i32,
    /// Top edge, from the top of the primary monitor.
    pub y: i32,
    /// Width.
    pub width: u32,
    /// Height.
    pub height: u32,
    /// How many physical pixels one logical pixel is on it.
    pub scale: f32,
    /// One if this is the primary monitor.
    pub primary: u32,
}

/// Opens a window beside the primary one, at a position and size in physical pixels.
///
/// It stays hidden until [`show`], so a caller can place and size it before anyone sees it.
///
/// Sizes are physical, which takes one override: a window dragged between monitors has no single
/// logical size, but `bevy_winit` gives a new window's size to the platform as logical
/// (bevy_winit 0.20.1, `src/winit_windows.rs:109`), which a 150% monitor would scale from 400
/// to 600. The scale factor is overridden to one, making that conversion the identity
/// (`src/winit_windows.rs:105-107`).
///
/// There is no vertical sync: the primary paces the frame loop, and waiting for vertical blank on
/// each window too would halve the frame rate with a second window. And it can be as small as
/// asked: Bevy opens no window smaller than 180 by 120 unless told (bevy_window 0.20.1,
/// `src/window.rs:694-703`), which `bevy_winit` passes to the platform as the minimum
/// (bevy_winit 0.20.1, `src/winit_windows.rs:243-259`), stretching a tooltip window of a few dozen
/// pixels. Whatever draws here keeps its own floor, so this one is a pixel.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowRequest`] for a window with no pixels.
pub fn spawn_secondary(
    world: &mut bevy_ecs::world::World,
    position: (i32, i32),
    size: (u32, u32),
    flags: u32,
    title: &str,
) -> AbyssResult<bevy_ecs::entity::Entity> {
    use bevy_window::{WindowLevel, WindowPosition, WindowResizeConstraints};

    let (width, height) = size;
    if width == 0 || height == 0 {
        return Err(AbyssError::InvalidWindowRequest(format!(
            "a window of {width} by {height} has no pixels in it"
        )));
    }

    let decorated = flags & window_flags::DECORATED != 0;

    let window = Window {
        title: title.to_string(),
        position: WindowPosition::At(bevy_math::IVec2::new(position.0, position.1)),
        resolution: WindowResolution::new(width, height).with_scale_factor_override(1.0),
        decorations: decorated,
        // A window without a frame has no edge for the platform to resize it by; whatever draws
        // into it does that.
        resizable: decorated,
        enabled_buttons: bevy_window::EnabledButtons {
            minimize: flags & window_flags::NO_MINIMIZE == 0,
            ..Default::default()
        },
        visible: false,
        focused: flags & window_flags::FOCUS_ON_APPEAR != 0,
        skip_taskbar: flags & window_flags::TASKBAR == 0,
        window_level: if flags & window_flags::TOPMOST != 0 {
            WindowLevel::AlwaysOnTop
        } else {
            WindowLevel::Normal
        },
        present_mode: PresentMode::AutoNoVsync,
        resize_constraints: WindowResizeConstraints {
            min_width: 1.0,
            min_height: 1.0,
            ..Default::default()
        },
        ..Default::default()
    };

    let mut made = world.spawn((window, SecondaryWindow));
    if decorated {
        let at = bevy_math::IVec2::new(position.0, position.1);
        made.insert(PlaceClient { at, frames: 0, maximize: false, show: false });
    }
    Ok(made.id())
}

/// Where a window's client area was asked to be, kept until the platform's window is there,
/// whether it is maximized then, and whether it is shown then, kept hidden until it is there; see
/// [`place_clients`].
#[derive(bevy_ecs::component::Component, Debug, Clone, Copy)]
pub(crate) struct PlaceClient {
    at: bevy_math::IVec2,
    frames: u32,
    maximize: bool,
    show: bool,
}

/// Whether a window with a title bar is kept hidden until it is where it was asked to be, so that
/// it is never seen anywhere else, then shown: where the platform frames a window as it is made,
/// Windows and macOS, whose `NSWindow` has its frame from when it is made, hidden or not. On X11
/// the window manager frames one only once it is shown, and its frame is not known before; there a
/// window is shown as it is made and moved once its frame is known.
const HIDDEN_UNTIL_PLACED: bool = cfg!(any(target_os = "windows", target_os = "macos"));

/// How much of a window's client area, across and down, is on a monitor for it to be where it was
/// asked to be: enough to take hold of.
const SHOWN: bevy_math::IVec2 = bevy_math::IVec2::new(100, 50);

/// A width and a height of the platform's as a vector, each held to what it can be.
fn pixels(width: u32, height: u32) -> bevy_math::IVec2 {
    bevy_math::IVec2::new(
        i32::try_from(width).unwrap_or(i32::MAX),
        i32::try_from(height).unwrap_or(i32::MAX),
    )
}

/// Where a client area `size` big goes to be in the middle of `monitor`, a corner and a size; at
/// its corner where it is bigger than the monitor, so that its top left is there to take hold of.
fn middle_of(
    monitor: (bevy_math::IVec2, bevy_math::IVec2),
    size: bevy_math::IVec2,
) -> bevy_math::IVec2 {
    let (corner, extent) = monitor;
    corner + ((extent - size) / 2).max(bevy_math::IVec2::ZERO)
}

/// Whether a window's client area at `at`, `size` big, is on one of the `monitors`, each a corner
/// and a size, enough to take hold of ([`SHOWN`], or all of it where it is smaller).
fn shown_on(
    at: bevy_math::IVec2,
    size: bevy_math::IVec2,
    monitors: &[(bevy_math::IVec2, bevy_math::IVec2)],
) -> bool {
    let enough = size.min(SHOWN);
    monitors.iter().any(|&(corner, extent)| {
        let overlap = (at + size).min(corner + extent) - at.max(corner);
        overlap.x >= enough.x && overlap.y >= enough.y
    })
}

/// How many frames [`place_clients`] keeps putting a window where it was asked before leaving it
/// where it is: on a desktop that never frames it, say.
const PLACING_FRAMES: u32 = 120;

/// Puts each window opened with a title bar where its client area was asked to be (a secondary, and
/// the primary opened at a place), as [`place`] does. Bevy places a window by its frame, and the
/// title bar and border go inside that place, so the client area would land a title bar lower, and
/// lower again at each start; on X11 the frame is known only once the window manager framed it, a
/// frame or more after showing. Once the frame is known the window is moved by it, left alone once
/// its client area is there, and maximized then if asked; on Windows and macOS it is kept hidden
/// until then ([`HIDDEN_UNTIL_PLACED`]).
///
/// A place on no monitor any more (one unplugged, a desktop made smaller) is not kept: the window
/// goes to the middle of the primary monitor.
fn place_clients(world: &mut bevy_ecs::world::World) {
    let mut placing = world.query::<(bevy_ecs::entity::Entity, &PlaceClient)>();
    let found: Vec<(bevy_ecs::entity::Entity, PlaceClient)> =
        placing.iter(world).map(|(entity, placing)| (entity, *placing)).collect();

    for (entity, placing) in found {
        let made = bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
            let platform = windows.get_window(entity)?;
            let rect = |monitor: winit::monitor::MonitorHandle| {
                let (corner, extent) = (monitor.position(), monitor.size());
                (bevy_math::IVec2::new(corner.x, corner.y), pixels(extent.width, extent.height))
            };
            // A platform that knows of no monitor may say there is one of a pixel; none such is
            // one.
            let real =
                |monitor: &(bevy_math::IVec2, bevy_math::IVec2)| monitor.1.cmpge(SHOWN).all();
            let monitors: Vec<_> = platform.available_monitors().map(rect).filter(real).collect();
            let main = platform
                .primary_monitor()
                .or_else(|| platform.current_monitor())
                .map(rect)
                .filter(real)
                .or_else(|| monitors.first().copied());
            let size = platform.inner_size();
            let (inner, outer) = (platform.inner_position().ok()?, platform.outer_position().ok()?);
            Some((inner, outer, pixels(size.width, size.height), monitors, main, grain(platform)))
        });
        // Not made yet: the frames are counted from the platform's window.
        let Some((inner, outer, size, monitors, main, grain)) = made else {
            continue;
        };

        let inner = bevy_math::IVec2::new(inner.x, inner.y);
        let outer = bevy_math::IVec2::new(outer.x, outer.y);
        let mut window = world.entity_mut(entity);
        let mut placing = placing;
        if let Some(main) = main
            && !shown_on(placing.at, size, &monitors)
        {
            placing.at = middle_of(main, size);
            if let Some(mut moved) = window.get_mut::<PlaceClient>() {
                moved.at = placing.at;
            }
        }

        // Told to the platform's window itself, and written on the window so that Bevy says the
        // same: a change of the window alone is lost where any of the platform's events comes
        // between it and Bevy's acting on it, the window then copied as it is to what Bevy compares
        // it with (bevy_winit 0.20.1, `src/state.rs:449-454`), which an opening window has many of.
        match next_placing(placing, inner, outer, grain) {
            Placing::Done => {
                if placing.show {
                    on_platform(entity, |platform| reveal(platform, placing.maximize));
                    if let Some(mut found) = window.get_mut::<Window>()
                        && !found.visible
                    {
                        found.visible = true;
                    }
                } else if placing.maximize {
                    on_platform(entity, |platform| platform.set_maximized(true));
                }
                window.remove::<PlaceClient>();
                continue;
            }
            Placing::Move(frame_at) => {
                on_platform(entity, |platform| {
                    let at = winit::dpi::PhysicalPosition::new(frame_at.x, frame_at.y);
                    platform.set_outer_position(at);
                });
                if let Some(mut found) = window.get_mut::<Window>() {
                    let wanted = bevy_window::WindowPosition::At(frame_at);
                    if found.position != wanted {
                        found.position = wanted;
                    }
                }
            }
            Placing::Wait => {}
        }

        if let Some(mut counted) = window.get_mut::<PlaceClient>() {
            counted.frames += 1;
        }
    }
}

/// Does `what` to the platform's window of `entity`, where there is one.
fn on_platform(entity: bevy_ecs::entity::Entity, what: impl FnOnce(&winit::window::Window)) {
    bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        if let Some(platform) = windows.get_window(entity) {
            what(platform);
        }
    });
}

/// Shows a window kept hidden until it was where it was asked to be, maximized if it was asked to
/// be ([`HIDDEN_UNTIL_PLACED`]). On Windows one maximized is shown so at once (`SW_SHOWMAXIMIZED`),
/// the place it was put the one it goes back to when it is restored: winit maximizes a hidden
/// window by showing it maximized and hiding it again (winit 0.30.13,
/// `src/platform_impl/windows/window_state.rs:362-395`), seen for a moment before it is shown.
/// winit is told it is shown after, as it keeps whether it is and hides one it has as hidden
/// whenever it next changes how it is shown.
///
/// On a Mac one maximized is zoomed while it is still hidden, then shown: winit zooms it with
/// AppKit's `zoom:` (winit 0.30.13, `src/platform_impl/macos/window_delegate.rs:1256-1290`), which
/// gives a hidden window its zoomed frame at once and leaves it hidden, and the frame it had the
/// one zooming back goes to; zoomed once shown, it was seen growing there from where it was put.
fn reveal(platform: &winit::window::Window, maximize: bool) {
    #[cfg(target_os = "windows")]
    if maximize && let Some(hwnd) = hwnd(platform) {
        use windows_sys::Win32::UI::WindowsAndMessaging::{SW_SHOWMAXIMIZED, ShowWindow};
        // SAFETY: a window winit made and still has, on the thread that made it.
        unsafe { ShowWindow(hwnd, SW_SHOWMAXIMIZED) };
    }
    #[cfg(target_os = "macos")]
    if maximize {
        platform.set_maximized(true);
    }
    platform.set_visible(true);
    // Already so on Windows, which winit has heard of from the platform as it was shown, and on a
    // Mac.
    if maximize {
        platform.set_maximized(true);
    }
}

/// The platform's handle of a window winit made on Windows.
#[cfg(target_os = "windows")]
fn hwnd(platform: &winit::window::Window) -> Option<windows_sys::Win32::Foundation::HWND> {
    use raw_window_handle::{HasWindowHandle, RawWindowHandle};

    match platform.window_handle().ok()?.as_raw() {
        RawWindowHandle::Win32(handle) => {
            Some(handle.hwnd.get() as windows_sys::Win32::Foundation::HWND)
        }
        _ => None,
    }
}

/// Whether the platform has its window `platform` maximized now. On Windows it is the platform's
/// own say (`IsZoomed`), true from the moment the window starts filling its monitor: winit notes it
/// only from the size message that follows, and the editor has been seen drawing a frame between
/// the two, the window at its maximized size and said not to be maximized, which it took for the
/// size the window had been given.
#[cfg(target_os = "windows")]
fn is_maximized(platform: &winit::window::Window) -> bool {
    use windows_sys::Win32::UI::WindowsAndMessaging::IsZoomed;

    match hwnd(platform) {
        // SAFETY: a window winit made and still has; asking whether it is zoomed changes nothing.
        Some(hwnd) => unsafe { IsZoomed(hwnd) != 0 },
        None => platform.is_maximized(),
    }
}

/// Elsewhere winit's say. On a Mac, winit's say only of a window with a title bar that can be
/// resized, and no other is maximized: AppKit says whether a window is zoomed only of one with
/// both, so winit gives any other both while it asks and takes them away (winit 0.30.13,
/// `src/platform_impl/macos/window_delegate.rs:1192-1211`), taking out the window's view and moving
/// its frame each time; asked every frame, a menu window would lose clicks between press and
/// release. The person can zoom neither.
#[cfg(not(target_os = "windows"))]
fn is_maximized(platform: &winit::window::Window) -> bool {
    if cfg!(target_os = "macos") && !(platform.is_decorated() && platform.is_resizable()) {
        return false;
    }

    platform.is_maximized()
}

/// How many physical pixels apart the places are that the platform puts a window at: one, and on a
/// Mac a point, as AppKit puts a window's frame at whole points - asked for half a point down, the
/// window was put a whole one, and waited for at the half [`PLACING_FRAMES`] long, hidden.
fn grain(platform: &winit::window::Window) -> i32 {
    if cfg!(target_os = "macos") { platform.scale_factor().round().max(1.0) as i32 } else { 1 }
}

/// What [`place_clients`] does next with a window being put where its client area was asked to be.
#[derive(Debug, PartialEq, Eq)]
enum Placing {
    /// It is there, framed; or it was waited for long enough.
    Done,
    /// Its frame is put at this place, which puts its client area where it was asked.
    Move(bevy_math::IVec2),
    /// Its frame is not known yet: with none, its client area is where its frame was asked to be,
    /// until the window manager frames it.
    Wait,
}

/// The step after `placing`, for a window whose client area is at `inner` and its frame at `outer`,
/// on a platform that puts a window only every `grain` pixels ([`grain`]): there once it is nearer
/// than that.
fn next_placing(
    placing: PlaceClient,
    inner: bevy_math::IVec2,
    outer: bevy_math::IVec2,
    grain: i32,
) -> Placing {
    let frame = inner - outer;
    let there = (inner - placing.at).abs().cmplt(bevy_math::IVec2::splat(grain)).all();
    if (there && frame != bevy_math::IVec2::ZERO) || placing.frames >= PLACING_FRAMES {
        Placing::Done
    } else if !there && frame != bevy_math::IVec2::ZERO {
        Placing::Move(placing.at - frame)
    } else {
        Placing::Wait
    }
}

/// The secondary window a caller's id names.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not one, including zero and the primary's.
pub fn secondary(world: &bevy_ecs::world::World, id: u64) -> AbyssResult<bevy_ecs::entity::Entity> {
    let entity =
        bevy_ecs::entity::Entity::try_from_bits(id).ok_or(AbyssError::WindowNotFound(id))?;

    let found = world.get_entity(entity).map_err(|_| AbyssError::WindowNotFound(id))?;
    if found.contains::<SecondaryWindow>() && found.contains::<Window>() {
        Ok(entity)
    } else {
        Err(AbyssError::WindowNotFound(id))
    }
}

/// Changes a secondary window, if what is asked for differs from what it already is.
///
/// Compared first because `bevy_winit` acts on `Changed<Window>` (bevy_winit 0.20.1,
/// `src/system.rs:320`), and a caller that says where a window is every frame - which is exactly
/// what an interface dragging one around does - should not have every other field re-checked
/// against the platform every frame for nothing.
fn change(
    world: &mut bevy_ecs::world::World,
    id: u64,
    apply: impl FnOnce(&mut Window) -> bool,
) -> AbyssResult<()> {
    let entity = secondary(world, id)?;
    let mut window = world.get_mut::<Window>(entity).ok_or(AbyssError::WindowNotFound(id))?;

    let mut wanted = window.clone();
    if apply(&mut wanted) {
        *window = wanted;
    }

    Ok(())
}

/// Moves a secondary window's client area's top left corner to a point on the desktop, in physical
/// pixels: where [`state`] says it is. Bevy places a window by its frame, which a window with a
/// title bar has above and around its client area, so the frame is put that far up and to the
/// left, as far as the platform says now; a window not made yet, or without one, is put there.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
pub fn place(world: &mut bevy_ecs::world::World, id: u64, x: i32, y: i32) -> AbyssResult<()> {
    let entity = secondary(world, id)?;
    let (left, top) = bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        windows
            .get_window(entity)
            .and_then(|platform| {
                let inner = platform.inner_position().ok()?;
                let outer = platform.outer_position().ok()?;
                Some((inner.x - outer.x, inner.y - outer.y))
            })
            .unwrap_or((0, 0))
    });
    let wanted = bevy_window::WindowPosition::At(bevy_math::IVec2::new(x - left, y - top));
    if let Some(mut placing) = world.get_mut::<PlaceClient>(entity) {
        placing.at = bevy_math::IVec2::new(x, y);
    }
    change(world, id, |window| {
        let different = window.position != wanted;
        window.position = wanted;
        different
    })
}

/// Sizes a secondary window's client area, in physical pixels.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, and
/// [`AbyssError::InvalidWindowRequest`] for a size with no pixels in it.
pub fn resize(
    world: &mut bevy_ecs::world::World,
    id: u64,
    width: u32,
    height: u32,
) -> AbyssResult<()> {
    if width == 0 || height == 0 {
        return Err(AbyssError::InvalidWindowRequest(format!(
            "a window of {width} by {height} has no pixels in it"
        )));
    }

    change(world, id, |window| {
        let different = window.resolution.physical_width() != width
            || window.resolution.physical_height() != height;
        window.resolution.set_physical_resolution(width, height);
        different
    })
}

/// Shows a secondary window that was opened hidden: where a window is kept hidden until it is where
/// it was asked to be ([`HIDDEN_UNTIL_PLACED`]), once it is there.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
pub fn show(world: &mut bevy_ecs::world::World, id: u64) -> AbyssResult<()> {
    let entity = secondary(world, id)?;
    if HIDDEN_UNTIL_PLACED && let Some(mut placing) = world.get_mut::<PlaceClient>(entity) {
        placing.show = true;
        return Ok(());
    }
    change(world, id, |window| !core::mem::replace(&mut window.visible, true))
}

/// Gives a secondary window the keyboard.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
pub fn focus(world: &mut bevy_ecs::world::World, id: u64) -> AbyssResult<()> {
    // `bevy_winit` only acts when the flag goes from false to true (src/system.rs:504), so a
    // window that already has it is left alone rather than asked again.
    change(world, id, |window| !core::mem::replace(&mut window.focused, true))
}

/// Changes what a window's title bar - and the taskbar, and Alt+Tab - call it: zero for the
/// primary, or a secondary window's id.
///
/// The primary's too, unlike what moves or closes a window: what it is called is the frame
/// loop's to say as much as anybody's, and saying it changes nothing else about it.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there is
/// no primary window.
pub fn retitle(world: &mut bevy_ecs::world::World, id: u64, title: &str) -> AbyssResult<()> {
    let entity = any_window(world, id)?;
    let mut window = world.get_mut::<Window>(entity).ok_or(AbyssError::WindowNotFound(id))?;

    // Only when it differs, so a caller may say it every frame without the window being told.
    if window.title != title {
        window.title = title.to_string();
    }

    Ok(())
}

/// Says whether the platform's request to close the primary window is the frame loop's to answer;
/// see [`HoldClose`].
pub fn hold_close(world: &mut bevy_ecs::world::World, held: bool) {
    world.insert_resource(HoldClose(held));
}

/// Closes a secondary window.
///
/// Despawning is closing: `bevy_winit` destroys the platform's window when its entity goes. What
/// was drawing into it is the caller's to take down first; see `crate::AbyssWorld`, which does.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
pub fn despawn_secondary(world: &mut bevy_ecs::world::World, id: u64) -> AbyssResult<()> {
    let entity = secondary(world, id)?;
    world.despawn(entity);
    Ok(())
}

/// A window's state: zero for the primary, or a secondary window's id.
///
/// A close request is reported once and then forgotten, since it is an event rather than a
/// state, and a caller shown it every frame would act on it every frame.
///
/// Two things come from the platform window directly, because Bevy's `Window` lacks them. Its
/// position is the frame's top left from the platform's move event (bevy_winit 0.20.1,
/// `src/state.rs:400`), which for a decorated window is the title bar's corner, not where drawing
/// starts, so a cursor mapped with it lands a title bar too high; and it has no minimized field.
/// Both come from winit through the same thread-local [`set_icon`] reads; before the platform
/// window exists, the requested state is reported and [`state_flags::CREATED`] is clear.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there is
/// no primary.
pub fn state(world: &mut bevy_ecs::world::World, id: u64) -> AbyssResult<WindowState> {
    let entity = any_window(world, id)?;

    let window = world.get::<Window>(entity).ok_or(AbyssError::WindowNotFound(id))?;

    let (x, y) = match window.position {
        bevy_window::WindowPosition::At(at) => (at.x, at.y),
        _ => (0, 0),
    };

    let mut state = WindowState {
        x,
        y,
        width: window.resolution.physical_width(),
        height: window.resolution.physical_height(),
        scale: window.scale_factor(),
        flags: 0,
    };

    let focused = window.focused;

    if window.cursor_position().is_some() {
        state.flags |= state_flags::HOVERED;
    }

    bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        let Some(platform) = windows.get_window(entity) else {
            return;
        };

        state.flags |= state_flags::CREATED;

        // Only once the window exists: a window asked to take focus when it appears says so
        // before it has appeared, and reporting that would claim a keyboard nobody has given it.
        if focused {
            state.flags |= state_flags::FOCUSED;
        }

        if let Ok(position) = platform.inner_position() {
            state.x = position.x;
            state.y = position.y;
        }

        let size = platform.inner_size();
        state.width = size.width;
        state.height = size.height;

        if platform.is_minimized() == Some(true) {
            state.flags |= state_flags::MINIMIZED;
        }

        if is_maximized(platform) {
            state.flags |= state_flags::MAXIMIZED;
        }

        // On a Mac winit notes it as the window starts going full screen, before its size changes,
        // and forgets it once it has come back (winit 0.30.13,
        // `src/platform_impl/macos/window_delegate.rs:232-254` and `:303-311`): no size on the way
        // is said to be the window's own. Without it the editor kept the screen's size as the
        // place its window goes back to.
        if platform.fullscreen().is_some() {
            state.flags |= state_flags::FULL_SCREEN;
        }
    });

    // A window still being put where its client area was asked to be (`place_clients`) is said to
    // be there: a caller shown the frame's offset meanwhile would take it for the platform's move.
    if state.flags & state_flags::CREATED != 0
        && let Some(placing) = world.get::<PlaceClient>(entity)
    {
        state.x = placing.at.x;
        state.y = placing.at.y;
    }

    if world.get::<CloseRequested>(entity).is_some() {
        state.flags |= state_flags::CLOSE_REQUESTED;
        world.entity_mut(entity).remove::<CloseRequested>();
    }

    Ok(state)
}

/// The operating system's handle for any of the engine's windows, and which kind it is.
///
/// `None` until the platform's window exists. See [`window_handle`] for the primary's, and for why
/// an engine hands a handle out at all.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
pub fn secondary_handle(
    world: &bevy_ecs::world::World,
    id: u64,
) -> AbyssResult<Option<(u32, u64)>> {
    let entity = secondary(world, id)?;

    Ok(world.get::<bevy_window::RawHandleWrapper>(entity).map(handle_kind_and_value))
}

/// The shapes the pointer can be asked to take over a window. Part of the ABI.
///
/// Named the way CSS and `bevy_window::SystemCursorIcon` name them, and exactly the set an
/// immediate-mode interface asks for - Dear ImGui's nine - rather than all thirty-odd of Bevy's: a
/// shape nobody asks for is a number somebody has to keep stable for nothing. Adding one is adding
/// a constant and a line to [`system_cursor`].
pub mod cursor_shape {
    /// The platform's ordinary arrow.
    pub const DEFAULT: u32 = 0;
    /// Over text that can be typed into.
    pub const TEXT: u32 = 1;
    /// Over something that is followed when clicked: a link.
    pub const POINTER: u32 = 2;
    /// Moving something in any direction.
    pub const MOVE: u32 = 3;
    /// Over something that will not take the click.
    pub const NOT_ALLOWED: u32 = 4;
    /// On a vertical edge: the splitter between two side-by-side panels.
    pub const EW_RESIZE: u32 = 5;
    /// On a horizontal edge.
    pub const NS_RESIZE: u32 = 6;
    /// On a corner that resizes along the rising diagonal.
    pub const NESW_RESIZE: u32 = 7;
    /// On a corner that resizes along the falling diagonal.
    pub const NWSE_RESIZE: u32 = 8;
}

/// Bevy's name for one of [`cursor_shape`]'s.
fn system_cursor(shape: u32) -> Option<bevy_window::SystemCursorIcon> {
    use bevy_window::SystemCursorIcon as Icon;

    Some(match shape {
        cursor_shape::DEFAULT => Icon::Default,
        cursor_shape::TEXT => Icon::Text,
        cursor_shape::POINTER => Icon::Pointer,
        cursor_shape::MOVE => Icon::Move,
        cursor_shape::NOT_ALLOWED => Icon::NotAllowed,
        cursor_shape::EW_RESIZE => Icon::EwResize,
        cursor_shape::NS_RESIZE => Icon::NsResize,
        cursor_shape::NESW_RESIZE => Icon::NeswResize,
        cursor_shape::NWSE_RESIZE => Icon::NwseResize,
        _ => return None,
    })
}

/// The window an id names: zero for the primary, otherwise a secondary window's.
pub(crate) fn any_window(
    world: &bevy_ecs::world::World,
    id: u64,
) -> AbyssResult<bevy_ecs::entity::Entity> {
    if id == 0 {
        primary_window(world).ok_or(AbyssError::WindowNotFound(0))
    } else {
        secondary(world, id)
    }
}

/// The window the platform's input method was asked for in, with the caret under which it shows
/// what it offers, in the window's logical pixels from its top left; see [`set_input_method`].
#[derive(bevy_ecs::resource::Resource, Default)]
struct InputMethod {
    wanted: Option<(bevy_ecs::entity::Entity, bevy_math::Vec2)>,
}

/// Turns the platform's input method on in one of the engine's windows, for a text field the caller
/// draws itself, with its caret at `caret`, and off in every other; `None` turns it off.
///
/// `id` is zero for the primary or a secondary window's id. What the method composes is shown by
/// the caller ([`crate::input::TextStream::composition`]) and typed as it commits it. Once asked,
/// it is this that turns the method on or off in every window, each frame after a game's text field
/// turns it on in the primary, which it keeps there while the game has the keyboard
/// (`apply_input_method`).
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn set_input_method(
    world: &mut bevy_ecs::world::World,
    id: Option<u64>,
    caret: bevy_math::Vec2,
) -> AbyssResult<()> {
    let wanted = match id {
        Some(id) => Some((any_window(world, id)?, caret)),
        None => None,
    };

    match world.get_resource_mut::<InputMethod>() {
        Some(mut method) if method.wanted != wanted => method.wanted = wanted,
        Some(_) => {}
        None if wanted.is_some() => world.insert_resource(InputMethod { wanted }),
        None => {}
    }

    Ok(())
}

/// The input method on in the window it was asked for in, its caret where it was said, and off in
/// every other, but the primary where a game's text field has it on and the game has the keyboard:
/// Bevy turns it on there or off each frame before this, as a field has focus (bevy_ui_widgets
/// 0.20.1, `src/text_input.rs:624-653`), and the platform is told after this (bevy_winit 0.20.1,
/// `src/system.rs:532-541`, in `Last`). Without the interface module nothing turns it on for a
/// game.
fn apply_input_method(
    method: bevy_ecs::system::Res<InputMethod>,
    actions: Option<bevy_ecs::system::Res<crate::input::actions::InputActions>>,
    mut windows: bevy_ecs::system::Query<(
        bevy_ecs::entity::Entity,
        &mut bevy_window::Window,
        bevy_ecs::query::Has<bevy_window::PrimaryWindow>,
    )>,
) {
    let game = actions.is_none_or(|actions| actions.gate().keyboard_mouse);
    for (entity, mut window, primary) in &mut windows {
        let caret = method.wanted.filter(|(at, _)| *at == entity).map(|(_, caret)| caret);
        let field = cfg!(feature = "ui") && primary && game && window.ime_enabled;
        let on = caret.is_some() || field;
        if window.ime_enabled != on {
            window.ime_enabled = on;
        }
        if let Some(caret) = caret
            && window.ime_position != caret
        {
            window.ime_position = caret;
        }
    }
}

/// Sets the pointer's shape while it is over one of the engine's windows.
///
/// `id` is zero for the primary or a secondary window's id. The shape belongs to the window: each
/// keeps its own and the system shows the one under the pointer, so an interface spread over
/// several windows gives every one the same shape and lets the system choose. Bevy holds it as a
/// `CursorIcon` component on the window's entity, which `bevy_winit` passes to the platform
/// whenever it changes (bevy_winit 0.20.1, `src/cursor/mod.rs:111-120`, and `:105` where it
/// reaches the window). It is compared first, since an interface sets the shape every frame and
/// an unchanged shape should not make the platform set it again.
///
/// # Errors
///
/// [`AbyssError::InvalidWindowRequest`] for a number that is not one of [`cursor_shape`]'s, and
/// [`AbyssError::WindowNotFound`] for an id that names no window, including zero in a world
/// without a primary window, which is every headless one.
pub fn set_cursor(world: &mut bevy_ecs::world::World, id: u64, shape: u32) -> AbyssResult<()> {
    let icon = system_cursor(shape).ok_or_else(|| {
        AbyssError::InvalidWindowRequest(format!("{shape} is not a cursor shape"))
    })?;
    let entity = any_window(world, id)?;
    let wanted = bevy_window::CursorIcon::System(icon);

    if world.get::<bevy_window::CursorIcon>(entity) != Some(&wanted) {
        world.entity_mut(entity).insert(wanted);
    }

    Ok(())
}

/// The shape the pointer takes over one of the engine's windows; see [`set_cursor`].
///
/// [`cursor_shape::DEFAULT`] for a window nobody has set one on, which is what the platform shows.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn cursor(world: &bevy_ecs::world::World, id: u64) -> AbyssResult<u32> {
    let entity = any_window(world, id)?;

    let Some(icon) = world.get::<bevy_window::CursorIcon>(entity).and_then(|icon| icon.as_system())
    else {
        return Ok(cursor_shape::DEFAULT);
    };

    Ok((0..=cursor_shape::NWSE_RESIZE)
        .find(|shape| system_cursor(*shape).as_ref() == Some(icon))
        .unwrap_or(cursor_shape::DEFAULT))
}

/// Where the pointer was over a window when [`capture_cursor`] took it, in physical pixels, so
/// that letting it go puts it back there. `None` when it was not over the window.
#[derive(bevy_ecs::component::Component)]
struct CapturedCursor(Option<bevy_math::DVec2>);

/// Hides and holds the pointer over a window, or releases it where it was captured.
///
/// For a camera turned by the mouse: the pointer stays where it was, hidden and held while the
/// right button turns the view, and returns when released, while motion still arrives as raw
/// motion. Hidden in the window's `CursorOptions`, which on Windows, X11 and Wayland hides it only
/// inside the window (bevy_window 0.20.1, `src/window.rs:753-770`), and held there as `Locked` by
/// [`hold_cursors`] while the window has focus. On Windows the platform locks it to its pixel
/// (winit 0.30.13, `src/platform_impl/windows/window_state.rs:486-496`); where the platform cannot
/// lock it, as on X11 (`src/platform_impl/linux/x11/window.rs:1495-1497`), `bevy_winit` confines
/// it to the window instead (bevy_winit 0.20.1, `src/winit_windows.rs:448-450`), still hidden.
/// Releasing sets the position it was captured at, which `bevy_winit` passes to the platform
/// (`src/system.rs:426-430`). Repeating the current state changes nothing: captured twice, it
/// returns to where it was first captured.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn capture_cursor(
    world: &mut bevy_ecs::world::World,
    id: u64,
    captured: bool,
) -> AbyssResult<()> {
    use bevy_window::{CursorOptions, Window};

    let entity = any_window(world, id)?;
    if world.get::<CapturedCursor>(entity).is_some() == captured {
        return Ok(());
    }

    let mut window = world.entity_mut(entity);

    // Only what this says is changed: a window's other cursor options are its own, and the hold
    // is `hold_cursors`', which follows the window's focus.
    let mut options = window.get::<CursorOptions>().cloned().unwrap_or_default();
    options.visible = !captured;
    window.insert(options);

    if captured {
        let at = window
            .get::<Window>()
            .and_then(Window::physical_cursor_position)
            .map(|at| at.as_dvec2());
        window.insert(CapturedCursor(at));
        return Ok(());
    }

    if let Some(CapturedCursor(Some(at))) = window.take::<CapturedCursor>()
        && let Some(mut shown) = window.get_mut::<Window>()
    {
        shown.set_physical_cursor_position(Some(at));
    }

    Ok(())
}

/// Shows or hides the pointer over a window, held or not: what an editor does for a game that
/// hides it, while the pointer is over the game's picture. A window whose pointer
/// [`capture_cursor`] holds is left as it is, hidden, until it lets go. Saying what is already so
/// changes nothing.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn show_cursor(world: &mut bevy_ecs::world::World, id: u64, shown: bool) -> AbyssResult<()> {
    use bevy_window::CursorOptions;

    let entity = any_window(world, id)?;
    if world.get::<CapturedCursor>(entity).is_some() {
        return Ok(());
    }
    let mut window = world.entity_mut(entity);
    let mut options = window.get::<CursorOptions>().cloned().unwrap_or_default();
    if options.visible != shown {
        options.visible = shown;
        window.insert(options);
    }
    Ok(())
}

/// Holds the pointer over each window something asks to hold it over - the primary, for a game on
/// its own whose cursor is locked ([`crate::input::actions::GameCursor`]), and any window
/// [`capture_cursor`] took it over - while that window has the keyboard, and only then; first put
/// inside the window where it is not over it.
///
/// Bevy hands the platform a hold as it is asked (bevy_winit 0.20.1, `src/system.rs:597-647`), and
/// none of the desktops keeps that right across focus by itself. On Windows the hold is a clip of
/// the pointer, which winit sets only while the window has focus, and only as the hold is asked or
/// the pointer crosses the window's edge (winit 0.30.13,
/// `src/platform_impl/windows/window_state.rs:483-544`), and which Windows drops as the window
/// loses focus (`src/changelog/v0.19.md:25`): clicked into with the pointer already over it, a
/// window never held it, the pointer drifted out as the mouse turned the view and was held just
/// outside, and the next click went to whatever window was there. A locked pointer is held on
/// the pixel it is on (`:489-503`), so a window that took focus as it opened held it over
/// another window, where the pointer had been. On macOS the hold detaches the pointer from the
/// mouse for the whole desktop, whichever window is in front
/// (`src/platform_impl/macos/window_delegate.rs:1123-1135`); on X11 it is a grab of the pointer
/// that outlasts the window's focus (`src/platform_impl/linux/x11/window.rs:1493-1571`). Taken off
/// as the window loses focus, the hold is handed to the platform again each time it comes back,
/// by then the window's. Bevy puts the pointer before it holds it (bevy_winit 0.20.1,
/// `src/lib.rs:157-165`), so on Windows and macOS a pointer off the window is held in its
/// middle; X11 confines it into the window itself.
///
/// The focus is winit's, kept from the platform's messages
/// (`src/platform_impl/windows/window.rs:972-975`): Bevy's flag starts as the window asked
/// (bevy_winit 0.20.1, `src/winit_windows.rs:124`), and a window that opened behind another is
/// never told otherwise. Bevy's where winit has no window, as in a world with no platform. A
/// browser and a phone let go of the pointer themselves when the game is not in front, so there it
/// is held as it is asked.
#[allow(
    clippy::type_complexity,
    reason = "a query of each window and what asks to hold its pointer, as Bevy writes one"
)]
fn hold_cursors(
    actions: Option<bevy_ecs::system::Res<crate::input::actions::InputActions>>,
    mut windows: bevy_ecs::system::Query<(
        bevy_ecs::entity::Entity,
        &mut Window,
        &mut bevy_window::CursorOptions,
        bevy_ecs::query::Has<CapturedCursor>,
        bevy_ecs::query::Has<bevy_window::PrimaryWindow>,
    )>,
    _main_thread: bevy_ecs::system::NonSendMarker,
) {
    use bevy_window::CursorGrabMode;

    let game = actions.is_some_and(|actions| actions.gate().cursor && actions.cursor().locked);
    for (entity, mut window, mut options, captured, primary) in &mut windows {
        let asked = captured || (primary && game);
        let held = asked && (!HOLD_NEEDS_FOCUS || has_focus(entity, &window));
        let mode = if held { CursorGrabMode::Locked } else { CursorGrabMode::None };
        if options.grab_mode == mode {
            continue;
        }
        if held && HOLD_WHERE_IT_IS && window.physical_cursor_position().is_none() {
            let middle = bevy_math::DVec2::new(
                f64::from(window.physical_width()),
                f64::from(window.physical_height()),
            ) / 2.0;
            window.set_physical_cursor_position(Some(middle));
        }
        options.grab_mode = mode;
    }
}

/// Whether a held pointer is let go while its window does not have focus: on the desktops, whose
/// holds do not follow focus by themselves; see [`hold_cursors`].
const HOLD_NEEDS_FOCUS: bool =
    cfg!(any(target_os = "windows", target_os = "macos", target_os = "linux"));

/// Whether the platform holds the pointer on the pixel it is on, wherever that is, rather than
/// inside the window; see [`hold_cursors`].
const HOLD_WHERE_IT_IS: bool = cfg!(any(target_os = "windows", target_os = "macos"));

/// Whether `window` has the keyboard, as winit has it from the platform; as Bevy has it where winit
/// has no window for it. See [`hold_cursors`].
fn has_focus(entity: bevy_ecs::entity::Entity, window: &Window) -> bool {
    bevy_winit::WINIT_WINDOWS
        .with_borrow(|windows| windows.get_window(entity).map(|platform| platform.has_focus()))
        .unwrap_or(window.focused)
}

/// The entity of the window `id` names: zero for the primary, as [`capture_cursor`] takes one.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn window_entity(
    world: &bevy_ecs::world::World,
    id: u64,
) -> AbyssResult<bevy_ecs::entity::Entity> {
    any_window(world, id)
}

/// Whether [`capture_cursor`] holds the pointer over a window.
///
/// # Errors
///
/// [`AbyssError::WindowNotFound`] for an id that names no window.
pub fn cursor_captured(world: &bevy_ecs::world::World, id: u64) -> AbyssResult<bool> {
    Ok(world.get::<CapturedCursor>(any_window(world, id)?).is_some())
}

/// Every monitor `bevy_winit` knows about, the primary first.
///
/// Primary first because that is the order an interface laying windows out across monitors
/// expects - Dear ImGui's own platform backends put it at the front - and because it is the one a
/// window with nowhere better to go should end up on. Empty on a world with no windowing, which
/// is every headless one; a caller that needs at least one monitor supplies it.
pub fn monitors(world: &mut bevy_ecs::world::World) -> Vec<MonitorRow> {
    let Some(mut query) = world
        .try_query::<(&bevy_window::Monitor, bevy_ecs::query::Has<bevy_window::PrimaryMonitor>)>()
    else {
        return Vec::new();
    };

    let mut rows: Vec<MonitorRow> = query
        .iter(world)
        .map(|(monitor, primary)| MonitorRow {
            x: monitor.physical_position.x,
            y: monitor.physical_position.y,
            width: monitor.physical_width,
            height: monitor.physical_height,
            scale: monitor.scale_factor as f32,
            primary: u32::from(primary),
        })
        .collect();

    rows.sort_by_key(|row| core::cmp::Reverse(row.primary));
    rows
}

/// Closes the primary window when the platform asks, unless [`HoldClose`] holds it, and only
/// records the request for the others.
///
/// Upstream's own version (bevy_window 0.20.1, `src/system.rs:50`) closes whatever is asked, and
/// is turned off in [`open_window`]. Alt+F4 on a torn-off panel would otherwise destroy a window
/// something else is still drawing into and will go on asking about. What the platform's request
/// means for one of those is for whatever opened it to decide, so it is kept - see
/// [`CloseRequested`] - and the primary goes through the same two frames upstream takes, one to
/// mark it and one to despawn it, so that a second request arriving for a window already gone is
/// harmless.
///
/// Held, the primary's request is kept the way a secondary window's is, for the frame loop to
/// answer: it closes the application itself, or does not.
fn close_when_requested(
    mut commands: bevy_ecs::prelude::Commands,
    mut requests: bevy_ecs::message::MessageReader<bevy_window::WindowCloseRequested>,
    closing: bevy_ecs::prelude::Query<
        bevy_ecs::entity::Entity,
        bevy_ecs::prelude::With<bevy_window::ClosingWindow>,
    >,
    secondary: bevy_ecs::prelude::Query<(), bevy_ecs::prelude::With<SecondaryWindow>>,
    primary: bevy_ecs::prelude::Query<(), bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>,
    held: Option<bevy_ecs::prelude::Res<HoldClose>>,
) {
    for window in &closing {
        commands.entity(window).despawn();
    }

    let held = held.is_some_and(|held| held.0);

    for request in requests.read() {
        if secondary.contains(request.window) || (held && primary.contains(request.window)) {
            commands.entity(request.window).try_insert(CloseRequested);
        } else {
            commands.entity(request.window).try_insert(bevy_window::ClosingWindow);
        }
    }
}

/// Takes a window's link to its monitor off as it is put on, so that a monitor going takes no
/// window with it; see [`open_window`].
fn off_monitor(
    event: bevy_ecs::observer::On<bevy_ecs::lifecycle::Insert<bevy_window::OnMonitor>>,
    mut commands: bevy_ecs::prelude::Commands,
) {
    commands.entity(event.entity).try_remove::<bevy_window::OnMonitor>();
}

/// Reads an icon file and hands back its pixels as eight-bit RGBA.
///
/// An image a texture may be - a PNG, a JPEG, a BMP, a TGA or a WebP, read as its extension says, a
/// PNG for none - because that is what a window icon is: a rectangle of pixels at one size. A
/// `.ico` holds several sizes and a directory over them, which is the shell's arrangement rather
/// than a window's - the platform picks out of it, and nothing here would know which.
fn read_icon(path: &str) -> AbyssResult<(Vec<u8>, u32, u32)> {
    let bytes = std::fs::read(path)
        .map_err(|why| AbyssError::InvalidWindowIcon(format!("{path}: {why}")))?;

    let extension = std::path::Path::new(path)
        .extension()
        .and_then(|extension| extension.to_str())
        .unwrap_or("png");

    decode_icon(&bytes, extension, path)
}

/// Decodes an image file's bytes, of the kind `extension` names, to eight-bit RGBA, as
/// [`read_icon`] says; `what` names it in an error.
fn decode_icon(bytes: &[u8], extension: &str, what: &str) -> AbyssResult<(Vec<u8>, u32, u32)> {
    use bevy_asset::RenderAssetUsages;
    use bevy_image::{CompressedImageFormats, Image, ImageSampler, ImageType};
    use bevy_render::render_resource::TextureFormat;

    let decoded = Image::from_buffer(
        bytes,
        ImageType::Extension(extension),
        CompressedImageFormats::NONE,
        // Said to be sRGB so that an ordinary eight-bit image decodes to the format below and is
        // handed on untouched. It is a label rather than a conversion: the bytes in the file are
        // the bytes the window system wants.
        true,
        ImageSampler::Default,
        RenderAssetUsages::MAIN_WORLD,
    )
    .map_err(|why| AbyssError::InvalidWindowIcon(format!("{what}: {why}")))?;

    let width = decoded.texture_descriptor.size.width;
    let height = decoded.texture_descriptor.size.height;

    // A gray or palletted PNG decodes to something narrower than four channels, and the window
    // system takes four. Converting is what makes any PNG usable rather than only the ones an
    // artist happened to export with an alpha channel.
    let rgba = if decoded.texture_descriptor.format == TextureFormat::Rgba8UnormSrgb {
        decoded
    } else {
        decoded.convert(TextureFormat::Rgba8UnormSrgb).ok_or_else(|| {
            AbyssError::InvalidWindowIcon(format!("{what}: that kind of image cannot be converted"))
        })?
    };

    let pixels = rgba.data.ok_or_else(|| {
        AbyssError::InvalidWindowIcon(format!("{what}: the image decoded to no pixels"))
    })?;

    Ok((pixels, width, height))
}

/// The windows held to the process's end once the app was told to exit; see
/// [`keep_windows_at_exit`]. Never emptied: a static is not dropped.
#[cfg(target_vendor = "apple")]
static KEPT_AT_EXIT: std::sync::Mutex<Vec<bevy_window::RawHandleWrapper>> =
    std::sync::Mutex::new(Vec::new());

/// As the app is told to exit, holds every window to the process's end, by a handle of its own.
///
/// On Apple's systems winit drops a window on the main thread alone, and dropped on another it
/// waits for the main queue (winit 0.30.13, `src/platform_impl/macos/window.rs:19-22`). The render
/// world holds each window too, for frames in flight (bevy_window 0.20.1, `src/raw_handle.rs:51-62`),
/// and as the app ends the main thread waits for the render thread to give the render app back,
/// draining nothing of the main queue meanwhile (bevy_render 0.20.1,
/// `src/pipelined_rendering.rs:67-83`). Where the render thread let go of the last of a window
/// then, each waited for the other: a game that quit while its first frame was still drawing, as one
/// opened outside Steam does, never ended. Held here, no window is let go of off the main thread
/// as the app ends, and the process's end takes them.
#[cfg(target_vendor = "apple")]
fn keep_windows_at_exit(
    mut exits: bevy_ecs::message::MessageReader<bevy_app::AppExit>,
    windows: bevy_ecs::system::Query<&bevy_window::RawHandleWrapper>,
) {
    if exits.read().next().is_none() {
        return;
    }
    KEPT_AT_EXIT
        .lock()
        .unwrap_or_else(std::sync::PoisonError::into_inner)
        .extend(windows.iter().cloned());
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The spec's defaults are a real window rather than a zero-sized one.
    ///
    /// No test here opens a window: `winit` builds its event loop on the main thread and a test
    /// harness does not run there, so the window itself is proven by a sample the docs name rather
    /// than by a test that would be a lie on some machines and a hang on others.
    #[test]
    fn the_default_spec_describes_a_usable_window() {
        let spec = WindowSpec::default();

        assert!(spec.width >= 640 && spec.height >= 480);
        assert!(!spec.title.is_empty());
        assert!(spec.vsync);
    }

    /// A window opened with a title bar is put where its client area was asked to be: on Windows,
    /// its frame known as it is made, moved by it at once; on X11, waited for until the window
    /// manager frames it, then moved; on a Mac, made with its client area there, or as near as a
    /// whole point puts it; and left where it is when nothing ever frames it.
    #[test]
    fn a_framed_window_is_put_where_its_client_area_was_asked_to_be() {
        use bevy_math::IVec2;
        let asked =
            PlaceClient { at: IVec2::new(300, 200), frames: 0, maximize: false, show: false };

        // Windows: made with its frame at the place asked, the client area a title bar lower.
        let (inner, outer) = (IVec2::new(308, 231), IVec2::new(300, 200));
        assert_eq!(next_placing(asked, inner, outer, 1), Placing::Move(IVec2::new(292, 169)));
        let moved = (IVec2::new(300, 200), IVec2::new(292, 169));
        assert_eq!(next_placing(asked, moved.0, moved.1, 1), Placing::Done);

        // X11: no frame until the window manager makes one, then the same.
        let unframed = IVec2::new(300, 200);
        assert_eq!(next_placing(asked, unframed, unframed, 1), Placing::Wait);
        let framed = (IVec2::new(301, 220), IVec2::new(300, 200));
        assert_eq!(next_placing(asked, framed.0, framed.1, 1), Placing::Move(IVec2::new(299, 180)));

        // macOS: made with its client area at the place asked, a frame above it. AppKit puts the
        // frame at whole points, two pixels at 2x, so one asked for at an odd pixel lands at the
        // even one beside it, which is as near as it goes, and not further.
        let made = (IVec2::new(300, 200), IVec2::new(300, 144));
        assert_eq!(next_placing(asked, made.0, made.1, 2), Placing::Done);
        let odd = PlaceClient { at: IVec2::new(611, 457), ..asked };
        let rounded = (IVec2::new(612, 458), IVec2::new(612, 402));
        assert_eq!(next_placing(odd, rounded.0, rounded.1, 2), Placing::Done);
        assert_eq!(next_placing(odd, rounded.0, rounded.1, 1), Placing::Move(IVec2::new(611, 401)));
        let elsewhere = (IVec2::new(280, 400), IVec2::new(280, 344));
        assert_eq!(
            next_placing(odd, elsewhere.0, elsewhere.1, 2),
            Placing::Move(IVec2::new(611, 401))
        );

        // Never framed: waited for, then left.
        let late = PlaceClient { frames: PLACING_FRAMES, ..asked };
        assert_eq!(next_placing(late, unframed, unframed, 1), Placing::Done);
        let waiting = PlaceClient { frames: PLACING_FRAMES - 1, ..asked };
        assert_eq!(next_placing(waiting, unframed, unframed, 1), Placing::Wait);
    }

    /// A window is where it was asked to be only where enough of it is on a monitor to take hold
    /// of: one on the second monitor still there is, one on a monitor unplugged since is not, nor
    /// one with only a sliver left on a monitor; a small one wholly on one is.
    #[test]
    fn a_place_on_no_monitor_is_not_kept() {
        use bevy_math::IVec2;
        let monitors = [
            (IVec2::new(0, 0), IVec2::new(1920, 1080)),
            (IVec2::new(1920, 0), IVec2::new(2560, 1440)),
        ];
        let size = IVec2::new(1152, 540);

        assert!(shown_on(IVec2::new(2326, 389), size, &monitors));
        assert!(!shown_on(IVec2::new(5000, 389), size, &monitors), "a monitor unplugged");
        assert!(!shown_on(IVec2::new(4430, 389), size, &monitors), "50 px across is too little");
        assert!(shown_on(IVec2::new(4380, 389), size, &monitors), "100 px across is enough");
        assert!(!shown_on(IVec2::new(300, -520), size, &monitors), "20 px down is too little");
        assert!(
            shown_on(IVec2::new(1880, 1050), IVec2::new(30, 20), &monitors),
            "small and all on one"
        );
        assert!(!shown_on(IVec2::new(300, 200), size, &[]));

        // One not kept goes to the middle of the main monitor; one bigger than it, to its corner.
        assert_eq!(middle_of(monitors[0], IVec2::new(1200, 760)), IVec2::new(360, 160));
        assert_eq!(middle_of(monitors[1], IVec2::new(1200, 760)), IVec2::new(2600, 340));
        assert_eq!(middle_of(monitors[0], IVec2::new(2544, 1361)), IVec2::new(0, 0));
    }

    /// A main window opened at a place is first seen there: on Windows and macOS opened hidden and
    /// shown once it is there, maximized then if it was; on X11 shown as it is made and moved
    /// there. One opened at no place is shown as it is made, maximized at once if it was.
    #[test]
    fn a_main_window_opened_at_a_place_is_hidden_until_it_is_there() {
        use bevy_math::IVec2;
        let placed =
            WindowSpec { position: Some((2408, 281)), maximized: true, ..WindowSpec::default() };
        let (mut window, placing) = primary_of(&placed);
        let placing = placing.expect("put where it was asked to be");

        assert_eq!(window.position, bevy_window::WindowPosition::At(IVec2::new(2408, 281)));
        assert_eq!(placing.at, IVec2::new(2408, 281));
        assert!(placing.maximize, "maximized once it is there");
        assert_eq!(window.internal.take_maximize_request(), None, "not before");
        assert_eq!(window.visible, !HIDDEN_UNTIL_PLACED);
        assert_eq!(placing.show, HIDDEN_UNTIL_PLACED);
        #[cfg(target_os = "windows")]
        assert!(!window.visible && placing.show, "Windows frames a hidden window");
        #[cfg(target_os = "macos")]
        assert!(!window.visible && placing.show, "AppKit frames a hidden window");
        #[cfg(target_os = "linux")]
        assert!(window.visible && !placing.show, "X11 frames a window once it is shown");

        let nowhere = WindowSpec { maximized: true, ..WindowSpec::default() };
        let (mut window, placing) = primary_of(&nowhere);
        assert!(placing.is_none());
        assert!(window.visible);
        assert_eq!(window.internal.take_maximize_request(), Some(true));
    }

    /// The input method is on in the window it was asked for in, its caret where it was said, and
    /// off in every other; the primary keeps it where a game's text field turned it on while the
    /// game has the keyboard, and not while it does not; off in every window once it is no longer
    /// asked for; and nothing is done where it was never asked for.
    #[test]
    fn the_input_method_is_on_where_it_was_asked_for() {
        use crate::input::actions::{InputActions, InputGate};
        use bevy_ecs::system::RunSystemOnce;
        use bevy_math::Vec2;

        let mut world = bevy_ecs::world::World::new();
        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        let panel =
            spawn_secondary(&mut world, (0, 0), (640, 480), 0, "Inspector").expect("a real size");
        let on = |world: &bevy_ecs::world::World, window| {
            world.get::<Window>(window).expect("a window").ime_enabled
        };
        let run = |world: &mut bevy_ecs::world::World| {
            if world.contains_resource::<InputMethod>() {
                world.run_system_once(apply_input_method).expect("it runs");
            }
        };

        set_input_method(&mut world, None, Vec2::ZERO).expect("off is always there");
        assert!(!world.contains_resource::<InputMethod>(), "never asked for, nothing is done");

        set_input_method(&mut world, Some(panel.to_bits()), Vec2::new(40.0, 73.0))
            .expect("a secondary window");
        run(&mut world);
        assert!(on(&world, panel) && !on(&world, primary));
        assert_eq!(
            world.get::<Window>(panel).expect("a window").ime_position,
            Vec2::new(40.0, 73.0)
        );

        // A game's text field turns it on in the primary before this, every frame.
        world.get_mut::<Window>(primary).expect("a window").ime_enabled = true;
        run(&mut world);
        assert_eq!(on(&world, primary), cfg!(feature = "ui"));
        world.insert_resource(InputActions::default());
        world.resource_mut::<InputActions>().set_gate(InputGate {
            keyboard_mouse: false,
            pads: true,
            picture: None,
            cursor: false,
        });
        world.get_mut::<Window>(primary).expect("a window").ime_enabled = true;
        run(&mut world);
        assert!(!on(&world, primary), "not while the game does not have the keyboard");

        set_input_method(&mut world, Some(0), Vec2::new(5.0, 6.0)).expect("the primary");
        run(&mut world);
        assert!(on(&world, primary) && !on(&world, panel));

        set_input_method(&mut world, None, Vec2::ZERO).expect("off is always there");
        run(&mut world);
        assert!(!on(&world, primary) && !on(&world, panel));

        assert!(matches!(
            set_input_method(&mut world, Some(12_345), Vec2::ZERO),
            Err(AbyssError::WindowNotFound(12_345))
        ));
    }

    /// A torn-off panel's window, opened hidden, is shown when it is asked to be - on Windows and
    /// macOS once it is where it was asked to be, as `place_clients` shows it then, and on X11 at
    /// once; one without a title bar, put where it was asked as it is made, at once.
    #[test]
    fn a_window_with_a_title_bar_is_shown_once_it_is_where_it_was_asked() {
        let mut world = bevy_ecs::world::World::new();
        let framed = spawn_secondary(
            &mut world,
            (300, 200),
            (640, 480),
            window_flags::DECORATED,
            "Inspector",
        )
        .expect("a real size");
        let bare = spawn_secondary(&mut world, (300, 200), (640, 480), 0, "Inspector")
            .expect("a real size");

        show(&mut world, framed.to_bits()).expect("a secondary window");
        show(&mut world, bare.to_bits()).expect("a secondary window");

        let placing = world.get::<PlaceClient>(framed).expect("being put there");
        let shown = world.get::<Window>(framed).expect("a window").visible;
        assert_eq!(placing.show, HIDDEN_UNTIL_PLACED);
        assert_eq!(shown, !HIDDEN_UNTIL_PLACED);
        #[cfg(any(target_os = "windows", target_os = "macos"))]
        assert!(!shown && placing.show, "shown by place_clients once it is there");
        #[cfg(target_os = "linux")]
        assert!(shown, "shown at once");
        assert!(world.get::<Window>(bare).expect("a window").visible);
    }

    /// An embedded window is a different window, and the flag is what says so.
    ///
    /// Nothing here opens one - `winit` builds its event loop on a thread a test harness does not
    /// control - so what is pinned is the description: a docked viewport must not have its own
    /// decorations, must not appear before the host has reparented it, and needs an event loop
    /// the host is not already using. See [`WindowSpec::embedded`].
    #[test]
    fn a_window_is_not_embedded_unless_it_is_asked_to_be() {
        assert!(!WindowSpec::default().embedded, "a game's window is its own");

        let embedded = WindowSpec { embedded: true, ..WindowSpec::default() };
        assert!(embedded.embedded);
    }

    /// Asking how big the window is before there is one says so, rather than guessing.
    ///
    /// The answer is `None` for every frame before the first, because `bevy_winit` creates the
    /// real window when its runner first runs. An interface that took a zero or a default instead
    /// would lay its first frame out against a surface that does not exist - and would then be
    /// laid out correctly ever after, so nothing would point at the one frame that was wrong.
    #[test]
    fn a_world_with_no_window_reports_no_size() {
        let world = bevy_ecs::world::World::new();

        assert!(window_size(&world).is_none());
    }

    /// Every handle kind is a distinct number, because the number is the ABI.
    ///
    /// The kind has to travel with the handle: an editor holding a pointer cannot do anything with
    /// it until it knows whether it is an `HWND`, an X11 window id or an `NSView`. Zero means
    /// there is nothing to hand over, which is the ordinary answer before the first frame.
    #[test]
    fn every_window_handle_kind_is_its_own_number() {
        let kinds = [
            handle_kind::NONE,
            handle_kind::WIN32,
            handle_kind::XLIB,
            handle_kind::WAYLAND,
            handle_kind::APPKIT,
        ];

        for (i, left) in kinds.iter().enumerate() {
            for right in &kinds[i + 1..] {
                assert_ne!(left, right);
            }
        }

        assert_eq!(handle_kind::NONE, 0, "nothing is zero, so a caller can test it as one");
    }

    /// Asking for an icon before there is a window says so instead of failing.
    ///
    /// **The ordinary case, not an edge one.** The real window appears on the first frame, so an
    /// editor's first attempt is always this one and it has to be cheap and quiet: an error would
    /// make a caller distinguish "too early" from "that file is wrong", and there is no way to
    /// tell them apart from a status code.
    #[test]
    fn an_icon_before_there_is_a_window_is_not_applied() {
        let world = bevy_ecs::world::World::new();

        assert_eq!(set_icon(&world, "nothing.png"), Ok(false));
    }

    /// A file that is not there is a mistake worth hearing about.
    ///
    /// It is checked after the window, so this reads a real file path through the whole of
    /// `read_icon` rather than stopping at the window that is not there.
    #[test]
    fn an_icon_that_cannot_be_read_says_which_file() {
        let missing = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("no-such-icon.png");
        let path = missing.to_string_lossy().to_string();

        let Err(AbyssError::InvalidWindowIcon(why)) = read_icon(&path).map(|_| ()) else {
            panic!("a missing icon has to be an error, and has to name the file");
        };

        assert!(why.contains("no-such-icon.png"), "the message names the file: {why}");
    }

    /// A real PNG decodes to four bytes a pixel, which is what the window system takes.
    ///
    /// The engine's own icon, read the way the editor reads it - so this is the decode, the
    /// conversion and the size report at once, and a file replaced by one this cannot read fails
    /// here rather than in front of somebody.
    #[test]
    fn the_engine_s_icon_decodes_to_rgba() {
        let icon = std::path::Path::new(env!("CARGO_MANIFEST_DIR"))
            .join("../../../assets/icons/logo/abyss_256.png");

        let (pixels, width, height) =
            read_icon(&icon.to_string_lossy()).expect("the engine ships this icon");

        assert_eq!(width, 256);
        assert_eq!(height, 256);
        assert_eq!(
            pixels.len(),
            (width * height * 4) as usize,
            "four bytes a pixel, which is what `Icon::from_rgba` measures against"
        );
    }

    /// The icon a built game's executable carries on Linux decodes from its bytes as the file it
    /// was made from does, the first said is the one kept, and bytes that are no picture name it in
    /// what goes wrong.
    #[test]
    fn a_carried_icon_is_its_file_s_pixels() {
        let file = std::path::Path::new(env!("CARGO_MANIFEST_DIR"))
            .join("../../../assets/icons/logo/abyss_256.png");
        let bytes: &'static [u8] = std::fs::read(&file).unwrap().leak();

        let what = "the executable's icon";
        let (pixels, width, height) = decode_icon(bytes, "png", what).unwrap();
        assert_eq!((width, height), (256, 256));
        assert_eq!(pixels, read_icon(&file.to_string_lossy()).unwrap().0);

        carry_icon(bytes);
        carry_icon(b"another");
        assert_eq!(CARRIED_ICON.get().copied(), Some(bytes));

        let Err(AbyssError::InvalidWindowIcon(why)) =
            decode_icon(b"not a picture", "png", what).map(|_| ())
        else {
            panic!("bytes that are no picture are an error");
        };
        assert!(why.starts_with(what), "the message names it: {why}");
    }

    /// A JPEG, a BMP and a TGA are a window's icon as a PNG is, each read as its extension says.
    #[test]
    fn a_jpeg_a_bmp_and_a_tga_are_window_icons_too() {
        let root = std::env::temp_dir().join(format!("abyss-window-icon-{}", std::process::id()));
        std::fs::create_dir_all(&root).unwrap();
        let made = image::RgbaImage::from_fn(32, 16, |_, _| image::Rgba([20, 200, 40, 255]));

        for name in ["icon.jpg", "icon.bmp", "icon.tga"] {
            let path = root.join(name);
            if name.ends_with(".jpg") {
                image::DynamicImage::ImageRgba8(made.clone()).to_rgb8().save(&path).unwrap();
            } else {
                made.save(&path).unwrap();
            }

            let (pixels, width, height) = read_icon(&path.to_string_lossy()).unwrap();
            assert_eq!((width, height, pixels.len()), (32, 16, 32 * 16 * 4), "{name}");
            assert!(pixels[1] > 180 && pixels[0] < 50, "{name}: {:?}", &pixels[..4]);
        }

        let _ = std::fs::remove_dir_all(&root);
    }

    // ------------------------------------------------------------------------------------------
    // Windows besides the first
    // ------------------------------------------------------------------------------------------
    //
    // None of these opens a real window, for the reason the first test in this module gives.
    // What they pin is the half that is the engine's: what a secondary window is asked to be, what
    // is reported about it before the platform has made it, and which windows a caller can reach.

    use bevy_ecs::world::World;

    fn open(world: &mut World, flags: u32) -> bevy_ecs::entity::Entity {
        spawn_secondary(world, (300, 200), (640, 480), flags, "Inspector").expect("a real size")
    }

    /// A secondary window opens hidden, where and as big as it was asked, and without vsync.
    #[test]
    fn a_secondary_window_opens_hidden_where_it_was_asked() {
        let mut world = World::new();
        let window = open(&mut world, 0);

        let found = world.get::<Window>(window).expect("a window");

        assert_eq!(
            found.position,
            bevy_window::WindowPosition::At(bevy_math::IVec2::new(300, 200))
        );
        assert_eq!(found.resolution.physical_width(), 640);
        assert_eq!(found.resolution.physical_height(), 480);
        assert!(!found.visible, "hidden until somebody shows it");
        assert_eq!(found.title, "Inspector");
        assert_eq!(found.present_mode, PresentMode::AutoNoVsync, "one window paces the loop");
    }

    /// Its size is physical pixels whatever monitor it lands on, which takes a scale of one.
    ///
    /// `bevy_winit` hands a new window's size to the platform as a logical one, and the platform
    /// scales that by the monitor - so without the override, a window asked for at 640 pixels on
    /// a monitor at 150% would open at 960 and every panel in it would be laid out wrongly.
    #[test]
    fn a_secondary_window_is_measured_in_physical_pixels() {
        let mut world = World::new();
        let window = open(&mut world, 0);

        let found = world.get::<Window>(window).expect("a window");

        assert_eq!(found.resolution.scale_factor_override(), Some(1.0));
        assert_eq!(found.width(), 640.0, "so logical and physical are the same number");
    }

    /// A window the size of a tooltip is allowed to be that size.
    ///
    /// Bevy's default floor is 180 by 120, which `bevy_winit` makes the platform window's smallest
    /// size; a menu hanging past the editor's edge opened at 180 by 120 and was drawn stretched to
    /// fill it.
    #[test]
    fn a_small_window_is_as_small_as_it_was_asked() {
        let mut world = World::new();
        let window = spawn_secondary(&mut world, (0, 0), (80, 24), 0, "").expect("a real size");

        let found = world.get::<Window>(window).expect("a window");
        let floor = found.resize_constraints.check_constraints();

        assert!(floor.min_width <= 80.0 && floor.min_height <= 24.0, "{floor:?}");
    }

    /// The flags say what they say, and the default is a panel's: no frame, no taskbar button,
    /// not above everything, and no focus when it appears.
    #[test]
    fn the_flags_decide_frame_taskbar_level_and_focus() {
        let mut world = World::new();

        let plain = open(&mut world, 0);
        let found = world.get::<Window>(plain).expect("a window");
        assert!(!found.decorations && !found.resizable);
        assert!(found.skip_taskbar);
        assert!(!found.focused);
        assert_eq!(found.window_level, bevy_window::WindowLevel::Normal);

        let everything = open(
            &mut world,
            window_flags::DECORATED
                | window_flags::TASKBAR
                | window_flags::TOPMOST
                | window_flags::FOCUS_ON_APPEAR,
        );
        let found = world.get::<Window>(everything).expect("a window");
        assert!(found.decorations && found.resizable);
        assert!(!found.skip_taskbar);
        assert!(found.focused);
        assert_eq!(found.window_level, bevy_window::WindowLevel::AlwaysOnTop);
        assert!(found.enabled_buttons.minimize && found.enabled_buttons.maximize);

        let owned = open(&mut world, window_flags::DECORATED | window_flags::NO_MINIMIZE);
        let found = world.get::<Window>(owned).expect("a window");
        assert!(!found.enabled_buttons.minimize, "no minimize button");
        assert!(found.enabled_buttons.maximize && found.enabled_buttons.close);
    }

    /// A window with no pixels is refused rather than opened.
    #[test]
    fn a_window_with_no_pixels_is_refused() {
        let mut world = World::new();

        assert!(matches!(
            spawn_secondary(&mut world, (0, 0), (0, 480), 0, ""),
            Err(AbyssError::InvalidWindowRequest(_))
        ));

        let window = open(&mut world, 0).to_bits();
        assert!(matches!(
            resize(&mut world, window, 640, 0),
            Err(AbyssError::InvalidWindowRequest(_))
        ));
    }

    /// A caller reaches the windows it opened and no others.
    ///
    /// Not the primary, which belongs to the frame loop, and not an entity that merely carries a
    /// `Window` because some plugin spawned one: moving either from a panel's drag would be a bug
    /// nobody could explain.
    #[test]
    fn only_a_secondary_window_can_be_moved() {
        let mut world = World::new();
        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        let foreign = world.spawn(Window::default()).id();

        for id in [0, primary.to_bits(), foreign.to_bits(), u64::MAX] {
            assert!(
                matches!(place(&mut world, id, 1, 1), Err(AbyssError::WindowNotFound(_))),
                "window {id} is not one the engine opened beside the primary",
            );
        }

        let mine = open(&mut world, 0).to_bits();
        assert!(place(&mut world, mine, 1, 1).is_ok());
    }

    /// Saying what a window already is changes nothing, and saying something new does.
    ///
    /// `bevy_winit` acts on `Changed<Window>`, and an interface dragging a window says where it is
    /// every frame; if every call counted as a change, every field would be re-checked against the
    /// platform every frame.
    #[test]
    fn saying_what_is_already_so_is_not_a_change() {
        use bevy_ecs::change_detection::DetectChanges;

        let mut world = World::new();
        let window = open(&mut world, 0);
        let id = window.to_bits();

        world.clear_trackers();
        place(&mut world, id, 300, 200).expect("a secondary window");
        resize(&mut world, id, 640, 480).expect("a secondary window");
        retitle(&mut world, id, "Inspector").expect("a secondary window");
        assert!(!world.entity(window).get_ref::<Window>().expect("a window").is_changed());

        place(&mut world, id, 310, 200).expect("a secondary window");
        assert!(world.entity(window).get_ref::<Window>().expect("a window").is_changed());
    }

    /// Before the platform has made the window, its state is what was asked for, and says so.
    #[test]
    fn the_state_before_the_platform_window_exists_is_what_was_asked() {
        let mut world = World::new();
        let window = open(&mut world, window_flags::FOCUS_ON_APPEAR).to_bits();

        let state = state(&mut world, window).expect("a secondary window");

        assert_eq!((state.x, state.y, state.width, state.height), (300, 200, 640, 480));
        assert_eq!(state.flags & state_flags::CREATED, 0, "not made yet");
        assert_eq!(
            state.flags & state_flags::FOCUSED,
            0,
            "and not focused either, whatever it will be when it appears",
        );
    }

    /// Each window keeps the pointer shape it was given, the primary included, and saying the
    /// same shape again is not a change - an interface says it every frame.
    #[test]
    fn a_window_keeps_the_pointer_shape_it_was_given() {
        use bevy_ecs::change_detection::DetectChanges;
        use bevy_window::{CursorIcon, SystemCursorIcon};

        let mut world = World::new();
        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        let panel = open(&mut world, 0);

        assert_eq!(cursor(&world, 0).expect("the primary"), cursor_shape::DEFAULT);

        set_cursor(&mut world, 0, cursor_shape::EW_RESIZE).expect("the primary");
        set_cursor(&mut world, panel.to_bits(), cursor_shape::TEXT).expect("a secondary window");

        assert_eq!(cursor(&world, 0).expect("the primary"), cursor_shape::EW_RESIZE);
        assert_eq!(cursor(&world, panel.to_bits()).expect("a secondary"), cursor_shape::TEXT);
        assert_eq!(
            world.get::<CursorIcon>(primary),
            Some(&CursorIcon::System(SystemCursorIcon::EwResize)),
            "carried the way bevy_winit reads it",
        );

        world.clear_trackers();
        set_cursor(&mut world, 0, cursor_shape::EW_RESIZE).expect("the primary");
        assert!(!world.entity(primary).get_ref::<CursorIcon>().expect("an icon").is_changed());

        set_cursor(&mut world, 0, cursor_shape::DEFAULT).expect("the primary");
        assert!(world.entity(primary).get_ref::<CursorIcon>().expect("an icon").is_changed());
    }

    /// Every shape survives the trip, and what is not a shape or not a window is refused.
    #[test]
    fn every_pointer_shape_comes_back_and_nothing_else_goes_in() {
        let mut world = World::new();
        let panel = open(&mut world, 0).to_bits();

        for shape in 0..=cursor_shape::NWSE_RESIZE {
            set_cursor(&mut world, panel, shape).expect("a shape");
            assert_eq!(cursor(&world, panel).expect("a secondary window"), shape);
        }

        assert!(matches!(
            set_cursor(&mut world, panel, cursor_shape::NWSE_RESIZE + 1),
            Err(AbyssError::InvalidWindowRequest(_))
        ));
        // No primary: a headless world, which has no pointer to shape.
        assert!(matches!(
            set_cursor(&mut world, 0, cursor_shape::TEXT),
            Err(AbyssError::WindowNotFound(0))
        ));
    }

    /// The pointer held over a window is hidden and held inside it, and let go it is shown, free,
    /// and put back where it was taken - the first time it was taken, however far it wandered and
    /// however often it was held; the window's other cursor options stay its own; and there is no
    /// pointer to hold over a primary a headless world does not have.
    #[test]
    fn the_pointer_held_over_a_window_goes_back_where_it_was_taken() {
        use bevy_ecs::system::RunSystemOnce;
        use bevy_math::{DVec2, Vec2};
        use bevy_window::{CursorGrabMode, CursorOptions};

        let mut world = World::new();
        let panel = open(&mut world, window_flags::FOCUS_ON_APPEAR);
        let id = panel.to_bits();
        let place = |world: &mut World, x: f64, y: f64| {
            world
                .get_mut::<Window>(panel)
                .expect("a window")
                .set_physical_cursor_position(Some(DVec2::new(x, y)));
        };

        place(&mut world, 120.0, 80.0);
        world.get_mut::<CursorOptions>(panel).expect("options").hit_test = false;
        assert!(!cursor_captured(&world, id).expect("a window"));

        capture_cursor(&mut world, id, true).expect("a window");
        world.run_system_once(hold_cursors).expect("holds");
        let held = world.get::<CursorOptions>(panel).expect("options").clone();
        assert!(cursor_captured(&world, id).expect("a window"));
        assert!(!held.visible);
        assert_eq!(held.grab_mode, CursorGrabMode::Locked);
        assert!(!held.hit_test, "the window's own");

        place(&mut world, 400.0, 300.0);
        capture_cursor(&mut world, id, true).expect("a window");

        capture_cursor(&mut world, id, false).expect("a window");
        world.run_system_once(hold_cursors).expect("lets go");
        let free = world.get::<CursorOptions>(panel).expect("options").clone();
        assert!(!cursor_captured(&world, id).expect("a window"));
        assert!(free.visible);
        assert_eq!(free.grab_mode, CursorGrabMode::None);
        assert!(!free.hit_test, "the window's own");
        assert_eq!(
            world.get::<Window>(panel).expect("a window").physical_cursor_position(),
            Some(Vec2::new(120.0, 80.0)),
        );

        place(&mut world, 400.0, 300.0);
        capture_cursor(&mut world, id, false).expect("a window");
        assert_eq!(
            world.get::<Window>(panel).expect("a window").physical_cursor_position(),
            Some(Vec2::new(400.0, 300.0)),
            "let go of again, it stays where it is",
        );

        assert!(matches!(capture_cursor(&mut world, 0, true), Err(AbyssError::WindowNotFound(0))));
    }

    /// A window holds the pointer it was asked to only while it has the keyboard, lets go of it
    /// while another window has it, and holds it again as it comes back: the platform is handed
    /// the hold each time, which Windows drops with the focus and set none of while the window was
    /// behind another. A game on its own holds it over its primary as its cursor is locked; in an
    /// editor's world, which holds it itself, the game's lock holds nothing.
    #[test]
    fn a_window_holds_the_pointer_only_while_it_has_focus() {
        use crate::input::actions::{GameCursor, InputActions, InputGate};
        use bevy_ecs::system::RunSystemOnce;
        use bevy_window::{CursorGrabMode, CursorOptions, PrimaryWindow};

        let mut world = World::new();
        let panel = open(&mut world, window_flags::FOCUS_ON_APPEAR);
        let hold = |world: &mut World, window| {
            world.run_system_once(hold_cursors).expect("holds");
            world.get::<CursorOptions>(window).expect("options").grab_mode
        };
        let focus = |world: &mut World, window, focused| {
            world.get_mut::<Window>(window).expect("a window").focused = focused;
        };

        assert_eq!(hold(&mut world, panel), CursorGrabMode::None, "nothing asked");
        capture_cursor(&mut world, panel.to_bits(), true).expect("a window");
        assert_eq!(hold(&mut world, panel), CursorGrabMode::Locked);
        focus(&mut world, panel, false);
        assert_eq!(hold(&mut world, panel), CursorGrabMode::None, "another window has the keys");
        focus(&mut world, panel, true);
        assert_eq!(hold(&mut world, panel), CursorGrabMode::Locked, "handed over again");
        capture_cursor(&mut world, panel.to_bits(), false).expect("a window");
        assert_eq!(hold(&mut world, panel), CursorGrabMode::None);

        let primary = world.spawn((Window::default(), PrimaryWindow)).id();
        world.init_resource::<InputActions>();
        world.resource_mut::<InputActions>().set_cursor(GameCursor { locked: true, hidden: true });
        assert_eq!(hold(&mut world, primary), CursorGrabMode::Locked);
        assert_eq!(hold(&mut world, panel), CursorGrabMode::None, "the game's is the primary");
        focus(&mut world, primary, false);
        assert_eq!(hold(&mut world, primary), CursorGrabMode::None);
        focus(&mut world, primary, true);
        world
            .resource_mut::<InputActions>()
            .set_gate(InputGate { cursor: false, ..InputGate::default() });
        assert_eq!(hold(&mut world, primary), CursorGrabMode::None, "an editor's to hold");
    }

    /// A pointer held while it is off its window - over another, as a window took focus as it
    /// opened - is put in the window's middle first, where the platform holds a pointer on the
    /// pixel it is on; one over the window is held where it is; and a window behind another takes
    /// nothing.
    #[test]
    fn a_pointer_held_from_off_its_window_is_held_in_it() {
        use bevy_ecs::system::RunSystemOnce;
        use bevy_math::{DVec2, Vec2};
        use bevy_window::{CursorGrabMode, CursorOptions};

        let mut world = World::new();
        let panel = open(&mut world, 0);
        let id = panel.to_bits();
        let hold = |world: &mut World| {
            world.run_system_once(hold_cursors).expect("holds");
            let grab = world.get::<CursorOptions>(panel).expect("options").grab_mode;
            (grab, world.get::<Window>(panel).expect("a window").physical_cursor_position())
        };

        capture_cursor(&mut world, id, true).expect("a window");
        assert_eq!(hold(&mut world), (CursorGrabMode::None, None), "behind another window");

        world.get_mut::<Window>(panel).expect("a window").focused = true;
        let middle = HOLD_WHERE_IT_IS.then_some(Vec2::new(320.0, 240.0));
        assert_eq!(hold(&mut world), (CursorGrabMode::Locked, middle));

        capture_cursor(&mut world, id, false).expect("a window");
        hold(&mut world);
        world
            .get_mut::<Window>(panel)
            .expect("a window")
            .set_physical_cursor_position(Some(DVec2::new(100.0, 50.0)));
        capture_cursor(&mut world, id, true).expect("a window");
        assert_eq!(hold(&mut world), (CursorGrabMode::Locked, Some(Vec2::new(100.0, 50.0))));
    }

    /// A request to close is reported once, because it is an event.
    #[test]
    fn a_request_to_close_is_reported_once() {
        let mut world = World::new();
        let window = open(&mut world, 0);
        world.entity_mut(window).insert(CloseRequested);

        let first = state(&mut world, window.to_bits()).expect("a secondary window");
        let second = state(&mut world, window.to_bits()).expect("a secondary window");

        assert_ne!(first.flags & state_flags::CLOSE_REQUESTED, 0);
        assert_eq!(second.flags & state_flags::CLOSE_REQUESTED, 0);
    }

    /// The primary has a state too, and a world without one says so rather than guessing.
    #[test]
    fn the_primary_window_is_zero() {
        let mut world = World::new();
        assert!(matches!(state(&mut world, 0), Err(AbyssError::WindowNotFound(0))));

        world.spawn((
            Window { resolution: WindowResolution::new(1440, 810), ..Default::default() },
            bevy_window::PrimaryWindow,
        ));

        let primary = state(&mut world, 0).expect("a primary window");
        assert_eq!((primary.width, primary.height), (1440, 810));
    }

    /// Monitors come back with the primary first, whatever order they were found in.
    #[test]
    fn the_primary_monitor_comes_first() {
        let mut world = World::new();

        let monitor = |x: i32| bevy_window::Monitor {
            name: None,
            physical_height: 1080,
            physical_width: 1920,
            physical_position: bevy_math::IVec2::new(x, 0),
            refresh_rate_millihertz: None,
            scale_factor: 1.0,
            video_modes: Vec::new(),
        };

        world.spawn(monitor(1920));
        world.spawn((monitor(0), bevy_window::PrimaryMonitor));

        let found = monitors(&mut world);

        assert_eq!(found.len(), 2);
        assert_eq!((found[0].x, found[0].primary), (0, 1));
        assert_eq!((found[1].x, found[1].primary), (1920, 0));
    }

    /// A monitor going takes no window with it. Upstream despawns every window linked to a
    /// monitor with it, and a Mac's display going to sleep is a monitor going: the editor's
    /// windows went, and the editor with them.
    #[test]
    fn a_monitor_going_takes_no_window_with_it() {
        let mut world = World::new();
        world.add_observer(off_monitor);

        let monitor = world
            .spawn(bevy_window::Monitor {
                name: None,
                physical_height: 1080,
                physical_width: 1920,
                physical_position: bevy_math::IVec2::ZERO,
                refresh_rate_millihertz: None,
                scale_factor: 1.0,
                video_modes: Vec::new(),
            })
            .id();
        let window = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();

        world.entity_mut(window).insert(bevy_window::OnMonitor(monitor));
        world.flush();
        world.despawn(monitor);
        world.flush();

        assert!(world.get_entity(window).is_ok());
        assert!(world.get::<bevy_window::OnMonitor>(window).is_none());
    }

    /// Without it, the trap it takes away: the window goes with its monitor.
    #[test]
    fn upstream_takes_a_window_with_its_monitor() {
        let mut world = World::new();

        let monitor = world.spawn(bevy_window::Monitor {
            name: None,
            physical_height: 1080,
            physical_width: 1920,
            physical_position: bevy_math::IVec2::ZERO,
            refresh_rate_millihertz: None,
            scale_factor: 1.0,
            video_modes: Vec::new(),
        });
        let monitor = monitor.id();
        let window = world.spawn((Window::default(), bevy_window::OnMonitor(monitor))).id();

        world.despawn(monitor);
        world.flush();

        assert!(world.get_entity(window).is_err());
    }

    /// The platform asking to close a panel's window only records it; asking to close the primary
    /// closes it, over two frames, as upstream does.
    ///
    /// Upstream's own handler closes whatever is asked, which would destroy a torn-off panel's
    /// window from under the interface that is drawing into it - and that interface would go on
    /// asking about a window that no longer exists.
    #[test]
    fn a_close_request_closes_the_primary_and_only_marks_the_others() {
        use bevy_ecs::system::RunSystemOnce;

        let mut world = World::new();
        world.init_resource::<bevy_ecs::message::Messages<bevy_window::WindowCloseRequested>>();

        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        let panel = open(&mut world, 0);

        for window in [primary, panel] {
            world.write_message(bevy_window::WindowCloseRequested { window });
        }

        world.run_system_once(close_when_requested).expect("the system runs");

        assert!(world.get::<bevy_window::ClosingWindow>(primary).is_some());
        assert!(world.get::<CloseRequested>(panel).is_some());
        assert!(world.get::<bevy_window::ClosingWindow>(panel).is_none());

        world.run_system_once(close_when_requested).expect("the system runs");

        assert!(world.get_entity(primary).is_err(), "the primary is gone on the second frame");
        assert!(world.get_entity(panel).is_ok(), "and the panel's window is still there");
    }

    /// Held, the platform asking to close the primary is kept and reported once, the way a panel's
    /// is, and the window stays; let go, the next request closes it.
    ///
    /// An editor with work not yet saved asks about it before the window goes, and closes it
    /// itself, or does not.
    #[test]
    fn a_held_close_is_reported_rather_than_done() {
        use bevy_ecs::system::RunSystemOnce;

        let mut world = World::new();
        world.init_resource::<bevy_ecs::message::Messages<bevy_window::WindowCloseRequested>>();

        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        let other = world.spawn(Window::default()).id();
        hold_close(&mut world, true);

        for window in [primary, other] {
            world.write_message(bevy_window::WindowCloseRequested { window });
        }
        world.run_system_once(close_when_requested).expect("the system runs");
        world.run_system_once(close_when_requested).expect("the system runs");

        assert!(world.get_entity(primary).is_ok(), "held, the primary stays");
        assert!(world.get_entity(other).is_err(), "a window nobody holds still closes");

        let first = state(&mut world, 0).expect("a primary window");
        let second = state(&mut world, 0).expect("a primary window");
        assert_ne!(first.flags & state_flags::CLOSE_REQUESTED, 0);
        assert_eq!(second.flags & state_flags::CLOSE_REQUESTED, 0, "reported once");

        hold_close(&mut world, false);
        world.write_message(bevy_window::WindowCloseRequested { window: primary });
        world.run_system_once(close_when_requested).expect("the system runs");
        world.run_system_once(close_when_requested).expect("the system runs");

        assert!(world.get_entity(primary).is_err(), "let go, it closes as it always did");
    }

    /// The primary can be renamed as the panels' windows can: the title bar is where an editor
    /// says which scene is open and whether it is saved.
    #[test]
    fn the_primary_can_be_retitled() {
        let mut world = World::new();
        assert!(matches!(retitle(&mut world, 0, "Abyss"), Err(AbyssError::WindowNotFound(0))));

        let primary = world.spawn((Window::default(), bevy_window::PrimaryWindow)).id();
        retitle(&mut world, 0, "orbit*").expect("a primary window");

        assert_eq!(world.get::<Window>(primary).expect("a window").title, "orbit*");
    }

    /// As the app is told to exit, every window is held to the process's end, so the render world
    /// never lets go of the last of one; nothing is held before.
    #[cfg(target_vendor = "apple")]
    #[test]
    fn windows_are_held_to_the_end_once_the_app_exits() {
        use std::ptr::NonNull;
        use std::sync::Arc;
        use std::sync::atomic::{AtomicBool, Ordering};

        use bevy_ecs::system::RunSystemOnce;
        use raw_window_handle::{
            AppKitDisplayHandle, AppKitWindowHandle, DisplayHandle, HandleError, HasDisplayHandle,
            HasWindowHandle, RawDisplayHandle, RawWindowHandle, WindowHandle,
        };

        /// A window that says when it is dropped, and whose handle is never used.
        struct Watched(Arc<AtomicBool>);
        impl Drop for Watched {
            fn drop(&mut self) {
                self.0.store(true, Ordering::SeqCst);
            }
        }
        impl HasWindowHandle for Watched {
            fn window_handle(&self) -> Result<WindowHandle<'_>, HandleError> {
                let view = NonNull::<std::ffi::c_void>::dangling();
                let raw = RawWindowHandle::AppKit(AppKitWindowHandle::new(view));
                // SAFETY: never drawn into or read; the handle is only carried.
                Ok(unsafe { WindowHandle::borrow_raw(raw) })
            }
        }
        impl HasDisplayHandle for Watched {
            fn display_handle(&self) -> Result<DisplayHandle<'_>, HandleError> {
                let raw = RawDisplayHandle::AppKit(AppKitDisplayHandle::new());
                // SAFETY: as the window's.
                Ok(unsafe { DisplayHandle::borrow_raw(raw) })
            }
        }
        let wrapped = |dropped: &Arc<AtomicBool>| {
            let window = bevy_window::WindowWrapper::new(Watched(dropped.clone()));
            bevy_window::RawHandleWrapper::new(&window).unwrap()
        };

        let mut world = World::new();
        world.init_resource::<bevy_ecs::message::Messages<bevy_app::AppExit>>();

        let playing = Arc::new(AtomicBool::new(false));
        let entity = world.spawn(wrapped(&playing)).id();
        world.run_system_once(super::keep_windows_at_exit).unwrap();
        world.despawn(entity);
        assert!(playing.load(Ordering::SeqCst), "nothing held while the app goes on");

        let ending = Arc::new(AtomicBool::new(false));
        let entity = world.spawn(wrapped(&ending)).id();
        world.write_message(bevy_app::AppExit::Success);
        world.run_system_once(super::keep_windows_at_exit).unwrap();
        world.despawn(entity);
        assert!(!ending.load(Ordering::SeqCst), "held once the app exits");
    }
}
