//! How a game is displayed while it plays (fullscreen or windowed, vsync or not, a frame rate cap)
//! and how many frames a second it draws: what a settings screen offers and a debug overlay shows.
//!
//! # The main window
//!
//! Its mode, size and present mode are fields of the primary [`Window`], which Bevy's winit side
//! applies whenever they change (bevy_winit 0.20.1, `src/system.rs`, `changed_windows`):
//! borderless across its screen (as Player's Borderless Fullscreen opens it), exclusive at one of
//! the screen's video modes ([`screen_modes`]), or windowed at a size; presented in step with the
//! display's refresh, or as soon as a frame is ready. While Windows resizes a window it waits for
//! nothing (`crate::window`'s `moving`), and a present mode requested meanwhile is applied after.
//!
//! # Screens
//!
//! The screens are Bevy's monitors, the primary first, then the rest from left to right
//! ([`screens`]); a game names one by its position there, and is shown across it, or its window
//! moved to its middle. Two moves take winit two steps, the second sent a frame after the first,
//! once `Last` has passed and bevy_winit has applied the first (`move_on`):
//!
//! - Exclusive on one screen to exclusive on another: winit restores a screen's resolution only
//!   when a window leaves exclusive fullscreen, and moving to exclusive on another screen changes
//!   only that one's (winit 0.30.13, `src/platform_impl/windows/window.rs:723-760`), which would
//!   leave the first at the game's resolution. So the window goes borderless on the new screen
//!   first, which restores every screen.
//! - Across a screen to windowed on it: winit restores the window's previous position, which may
//!   be on another screen, and its previous size, which Bevy learns only afterward. So it is
//!   centered the frame after, at that size.
//!
//! Until the first step has reached winit, another call is computed from the earlier mode, so a
//! settings screen that sets screen, resolution and mode in one frame moves once.
//!
//! # A frame rate cap
//!
//! Bevy draws as fast as the display allows, or as fast as it can without vsync. A cap holds the
//! main thread at the end of each frame, in `Last`, until the frame's share of a second has passed
//! since the previous one was due: asleep for most of it and spinning for the last stretch, since
//! a sleep can wake up to a millisecond late. A late frame is not made up for: the next is due a
//! share after it, so a stall is not followed by a burst. In a browser there is no cap, since the
//! page is drawn as often as the browser draws it and its one thread can be neither slept nor
//! held.
//!
//! # Refresh rates
//!
//! The rates of the game's display, among which a settings screen offers caps ([`refresh_rates`]).
//! On a desktop they are its monitor's video modes at the current resolution, as winit reads them;
//! on Android, where winit reads none (winit 0.30's Android `MonitorHandle` reports 60 for every
//! display), they are the rates the game's activity reads through JNI (`display/android.rs`), the
//! current one, and 60, which a phone may use even when it lists it to no app (`EVERY_PHONE`).
//!
//! A cap matching one of a phone's rates asks its display for that rate through the window's
//! preferred refresh rate, which reaches rates the phone lists to no app, so 60 frames a second
//! show at 60 instead of against a 90 Hz refresh with every second frame shown twice. A cap that is
//! not a rate asks for its lowest whole multiple, and no cap leaves the choice to the phone. A
//! desktop display's rate is the player's to set, and is never changed.
//!
//! When the display refreshes at the cap and the game uses vsync, the cap holds each frame a little
//! less than its share and the display paces the frames, since a cap a hair slower than the
//! display, as two clocks drift, would sometimes leave a refresh with nothing new.
//!
//! # The safe area
//!
//! The part of the screen nothing covers, as insets from each edge ([`SafeArea`]): on an iPhone the
//! notch or camera island, the rounded corners and the home bar are outside it, while the game's
//! fullscreen window is drawn under them. winit reports it only on iOS, as the window's inner
//! rectangle within its outer one (winit 0.30.13, `src/platform_impl/ios/window.rs:158-204`, from
//! `safeAreaInsets`), read every frame, since it changes when the phone rotates without winit
//! saying so. On Android the game's activity reports it (the camera cutout the game is drawn
//! around, and the system bars where shown; `AbyssActivity.abyssSafeArea`, `android`), and in a
//! browser the page does, from its CSS `env(safe-area-inset-*)` over the game's canvas
//! (`abyss-web.js`, `abyssSafeArea`). Elsewhere it is empty. A document's stylesheets read it as
//! variables, in the document's own pixels as its reference resolution scales them
//! ([`SafeArea::in_interface`], `crate::ui::style`).
//!
//! Views of the game's own over the screen cover more of it: a banner ad, which a package shows
//! as a view of the platform's own over the game's, never in its picture. Each is told by a name of
//! its own, as how far in from each edge it reaches, the device's safe area beside it included
//! ([`set_covered`], [`CoveredSides`]). The safe area the game reads, and its stylesheets' variables,
//! are the device's grown to keep clear of each, side by side ([`safe_area`]), so an interface that
//! keeps to the safe area keeps clear of a banner by itself; the device's alone
//! ([`device_safe_area`]) is what such a view places itself inside.

use std::time::Duration;

// The page's clock in a browser; see `crate::app`.
use bevy_platform::time::Instant;

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_math::UVec2;
use bevy_window::{
    Monitor, MonitorSelection, OnMonitor, PresentMode, PrimaryMonitor, PrimaryWindow, VideoMode,
    VideoModeSelection, Window, WindowMode, WindowPosition,
};

use crate::{AbyssError, AbyssResult};

#[cfg(target_os = "android")]
mod android;
mod covered;

pub(crate) use covered::install_rendering;

/// How a game is shown, as it asks: laid out as C#'s `DisplaySettings` is.
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub struct DisplaySettings {
    /// Its window framed, or across the screen; see [`display_mode`].
    pub mode: u32,
    /// Whether it waits for the display to refresh before showing a frame: 1, or 0.
    pub vsync: u32,
    /// The most frames a second it draws; 0 for as many as it can.
    pub frame_cap: u32,
    /// The window's width while it is framed, in logical pixels; 0 with `window_height` for the
    /// size it has.
    pub window_width: u32,
    /// The window's height while it is framed, in logical pixels.
    pub window_height: u32,
    /// The screen's width while it is the game's own, in physical pixels: one of its
    /// [`screen_modes`]; 0 with `screen_height` for the resolution it shows.
    pub screen_width: u32,
    /// The screen's height while it is the game's own, in physical pixels.
    pub screen_height: u32,
    /// The screen's refresh rate while it is the game's own, in millihertz; 0 for the fastest it
    /// shows at that resolution.
    pub screen_refresh_millihertz: u32,
    /// The screen it is shown on: 1 for the first of [`screens`], 0 for the one its window is on.
    pub on_screen: u32,
}

/// One way the screen the game is on can be shown, as a settings screen offers it: laid out as
/// C#'s `ScreenModeRecord` is.
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub struct ScreenMode {
    /// In physical pixels.
    pub width: u32,
    /// In physical pixels.
    pub height: u32,
    /// In millihertz.
    pub refresh_millihertz: u32,
}

/// One screen the game can be shown on, as a settings screen offers it: laid out as C#'s
/// `ScreenRecord` is, its name apart ([`Screen`]).
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default)]
pub struct ScreenRow {
    /// In physical pixels, at the resolution it shows now.
    pub width: u32,
    /// In physical pixels.
    pub height: u32,
    /// In millihertz; 0 where it is not known.
    pub refresh_millihertz: u32,
    /// Whether it is the primary screen: 1, or 0.
    pub primary: u32,
    /// How many bytes of UTF-8 its name is.
    pub name_length: u32,
}

/// One screen the game can be shown on, and what the platform calls it.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Screen {
    /// Its size, refresh rate and whether it is the primary.
    pub row: ScreenRow,
    /// What the platform calls it: `\\.\DISPLAY1` on Windows; empty where it says nothing.
    pub name: String,
}

/// What [`DisplaySettings::mode`] says.
pub mod display_mode {
    /// In a window of its own size, framed.
    pub const WINDOWED: u32 = 0;
    /// Borderless across the screen it is on, the desktop's resolution kept: a Player's Borderless
    /// Fullscreen.
    pub const BORDERLESS: u32 = 1;
    /// The screen the game's own, at the resolution and refresh rate asked for: a Player's
    /// Exclusive Fullscreen.
    pub const EXCLUSIVE: u32 = 2;
}

/// The most frames a second a cap asks for: a thousandth of a second a frame.
pub const MOST_FRAMES: u32 = 1000;

/// Whether the game always has the whole screen, with no video modes to choose among: on a phone,
/// and in a browser.
const WHOLE_SCREEN_ALWAYS: bool =
    cfg!(any(target_os = "android", target_os = "ios", target_arch = "wasm32"));

/// How long of a wait for a frame is spun rather than slept, as a sleep wakes late.
const SPUN: Duration = Duration::from_micros(1500);

/// How long frames are counted over before the rate is said again.
const COUNTED_OVER: f32 = 0.5;

/// How much of a frame's share a cap the display paces holds it for: enough less than the display's
/// refresh that it is always the display that waits.
const DISPLAY_PACED: f64 = 0.95;

/// How near two refresh rates are to be the same rate, in hertz: 59.94 is 60.
const SAME_RATE: f32 = 0.5;

/// The rate every phone's display refreshes at, among a phone's rates whether it lists it or not:
/// Android lists an app the display's modes for apps, and a phone may list one mode alone, its
/// other rates only as that mode's alternatives, which it gives an app as none. An SM-S166V on
/// Android 16 lists 90 alone, and refreshes at 60 when a window asks for it.
#[cfg(target_os = "android")]
const EVERY_PHONE: f32 = 60.0;

/// The cap on the frames, when the next is due, and whether the display paces them.
#[derive(Resource, Default)]
pub(crate) struct FrameCap {
    every: Option<Duration>,
    due: Option<Instant>,
    displayed: bool,
}

/// The screen the game was last told to be shown on, and what the main window is told a frame
/// later, once winit has done what it was told this one; see the module's "Screens".
#[derive(Resource, Default)]
pub(crate) struct ScreenMove {
    chosen: Option<Entity>,
    then: Option<Pending>,
}

/// What the main window is told once a frame has passed, and what it was before the step to it.
struct Pending {
    step: Then,
    /// Its mode before the step to `step`, which winit has until a frame has passed.
    before: WindowMode,
    /// How many more runs of `move_on` pass before `step` is told: one, so a `Last` has passed
    /// between the step to it and it, wherever in a frame the step was told.
    waits: u8,
}

enum Then {
    /// Exclusive fullscreen on another screen than the one it was on, from borderless there.
    Mode(WindowMode),
    /// Centered on the screen once it is framed again and has its size back.
    Center(Entity),
}

/// The refresh rates a display shows, and the one it shows now; see [`refresh_rates`].
#[derive(Clone, Debug, Default, PartialEq)]
pub struct RefreshRates {
    /// In hertz, highest first, each once.
    pub rates: Vec<f32>,
    /// In hertz; 0 where it is not known.
    pub now: f32,
}

/// How many frames a second are drawn: counted over half a second at a time, by the clock on the
/// wall.
#[derive(Resource, Default, Debug)]
pub(crate) struct FrameRate {
    last: Option<Instant>,
    counted: u32,
    over: f32,
    rate: f32,
}

/// How far in from each edge of the screen the part nothing covers starts, in logical pixels, as a
/// stylesheet's pixels are; see the module's "The safe area". All none where nothing covers any.
#[repr(C)]
#[derive(Resource, Clone, Copy, Debug, Default, PartialEq)]
pub struct SafeArea {
    /// From the top edge: a phone's notch or camera, held upright.
    pub top: f32,
    /// From the right edge.
    pub right: f32,
    /// From the bottom edge: a phone's home bar.
    pub bottom: f32,
    /// From the left edge.
    pub left: f32,
}

impl SafeArea {
    /// The safe area of a screen whose whole is `outer` and whose part nothing covers is `inner`,
    /// each a position and a size in physical pixels as winit says them, at `scale` physical pixels
    /// to a logical one. A part bigger than the whole, which no platform says, is none.
    pub fn between(
        outer: ((i32, i32), (u32, u32)),
        inner: ((i32, i32), (u32, u32)),
        scale: f64,
    ) -> Self {
        let ((outer_x, outer_y), (outer_width, outer_height)) = outer;
        let ((inner_x, inner_y), (inner_width, inner_height)) = inner;
        let scale = if scale > 0.0 { scale } else { 1.0 };
        let left = f64::from(inner_x - outer_x);
        let top = f64::from(inner_y - outer_y);
        let right = f64::from(outer_width) - f64::from(inner_width) - left;
        let bottom = f64::from(outer_height) - f64::from(inner_height) - top;
        let logical = |inset: f64| (inset.max(0.0) / scale) as f32;
        Self {
            top: logical(top),
            right: logical(right),
            bottom: logical(bottom),
            left: logical(left),
        }
    }

    /// The safe area of insets in physical pixels, top, right, bottom and left, at `scale` physical
    /// pixels to a logical one, as Android's activity says them. An inset below none, and a scale
    /// of none, are taken as none and one.
    pub fn of_physical(insets: [i32; 4], scale: f32) -> Self {
        let scale = if scale > 0.0 { scale } else { 1.0 };
        let [top, right, bottom, left] = insets.map(|inset| inset.max(0) as f32 / scale);
        Self { top, right, bottom, left }
    }

    /// The safe area in the pixels of an interface drawn `scale` of the screen's logical pixels to
    /// one of its own, as Bevy's `UiScale` draws a document laid out for a reference resolution
    /// (`crate::ui::UiReference`): what its stylesheet pads by. A scale of none is taken as one.
    pub fn in_interface(self, scale: f32) -> Self {
        let scale = if scale > 0.0 { scale } else { 1.0 };
        Self {
            top: self.top / scale,
            right: self.right / scale,
            bottom: self.bottom / scale,
            left: self.left / scale,
        }
    }

    /// This safe area grown to keep clear of `covered` too: each side the larger of the two.
    pub fn around(self, covered: Self) -> Self {
        Self {
            top: self.top.max(covered.top),
            right: self.right.max(covered.right),
            bottom: self.bottom.max(covered.bottom),
            left: self.left.max(covered.left),
        }
    }

    /// Each side as a view may cover one: a side below none, or not a number, is none, and so is
    /// one that never ends.
    fn cleaned(self) -> Self {
        let side = |inset: f32| if inset.is_finite() { inset.max(0.0) } else { 0.0 };
        Self {
            top: side(self.top),
            right: side(self.right),
            bottom: side(self.bottom),
            left: side(self.left),
        }
    }
}

/// What the game's own views over the screen cover of it, each by the name it was told with, as
/// how far in from each edge it reaches, as a [`SafeArea`]'s sides are: a banner ad a package
/// shows. See the module's "The safe area".
#[derive(Resource, Clone, Debug, Default, PartialEq)]
pub struct CoveredSides(std::collections::BTreeMap<String, SafeArea>);

impl CoveredSides {
    /// `safe` grown to keep clear of what every view covers.
    pub fn around(&self, safe: SafeArea) -> SafeArea {
        self.0.values().fold(safe, |safe, covered| safe.around(*covered))
    }

    /// What the view called `by` covers from now on; none lets go of it.
    fn set(&mut self, by: &str, covered: SafeArea) {
        let covered = covered.cleaned();
        if covered == SafeArea::default() {
            self.0.remove(by);
        } else {
            self.0.insert(by.to_owned(), covered);
        }
    }
}

/// Counts the frames and caps them, in every world: one with no window has its frames all the same.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<FrameRate>();
    app.init_resource::<FrameCap>();
    app.init_resource::<SafeArea>();
    app.init_resource::<CoveredSides>();
    app.init_resource::<ScreenMove>();
    covered::install(app);
    // After Bevy moves its clock on, and so after a paused game's step is started.
    app.add_systems(bevy_app::First, count_frames.after(bevy_time::TimeSystems));
    // Once a frame: between two of its runs a `Last` passes, where bevy_winit tells winit what a
    // window was told (bevy_winit 0.20.1, `src/lib.rs`, `changed_windows`). After the clock, as a
    // paused game's step is started before it (`crate::game`'s `stepping`).
    app.add_systems(bevy_app::First, move_on.after(bevy_time::TimeSystems));
    app.add_systems(bevy_app::Last, pace);
    #[cfg(any(target_os = "ios", target_os = "android", target_arch = "wasm32"))]
    app.add_systems(bevy_app::First, measure_safe_area);
}

/// The safe area of the main window, as the activity last told it in physical pixels, at the
/// window's scale. Changed only where it moved, so what reads it hears a change alone.
#[cfg(target_os = "android")]
fn measure_safe_area(windows: Query<&Window, With<PrimaryWindow>>, mut safe: ResMut<SafeArea>) {
    let Some(window) = windows.iter().next() else {
        return;
    };
    let [top, right, bottom, left] = android::safe_area();
    safe.set_if_neq(SafeArea::of_physical(
        [top, right, bottom, left],
        window.resolution.scale_factor(),
    ));
}

/// The safe area of the game's canvas, as the page last measured it, in its CSS pixels, which are
/// the window's logical ones: asked for again only where the page says it measured another, by a
/// count of its measures, so a frame asks for one number alone.
#[cfg(target_arch = "wasm32")]
fn measure_safe_area(mut told: Local<u32>, mut safe: ResMut<SafeArea>) {
    #[cfg(not(test))]
    {
        let Ok(now) = page::safe_area_told() else {
            return;
        };
        if now == *told {
            return;
        }
        *told = now;
        if let Ok(sides) = page::safe_area()
            && let [top, right, bottom, left] = sides[..]
        {
            safe.set_if_neq(SafeArea {
                top: top.max(0.0) as f32,
                right: right.max(0.0) as f32,
                bottom: bottom.max(0.0) as f32,
                left: left.max(0.0) as f32,
            });
        }
    }
    #[cfg(test)]
    let _ = (&mut told, &mut safe);
}

/// The page's own answers, from `abyss-web.js`: how many times it has measured another safe area,
/// and the last, top, right, bottom and left. A page older than the functions says nothing, and the
/// safe area is none.
#[cfg(all(not(test), target_arch = "wasm32"))]
mod page {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        #[wasm_bindgen(catch, js_name = abyssSafeAreaTold)]
        pub fn safe_area_told() -> Result<u32, JsValue>;
        #[wasm_bindgen(catch, js_name = abyssSafeArea)]
        pub fn safe_area() -> Result<Vec<f64>, JsValue>;
    }
}

/// The safe area of the main window, from winit's window: on the main thread, as an exclusive
/// system runs, where Bevy keeps winit's windows (bevy_winit 0.20.1, `WINIT_WINDOWS`). Changed only
/// where it moved, so what reads it hears a change alone.
#[cfg(target_os = "ios")]
fn measure_safe_area(world: &mut World) {
    let Some(primary) = world
        .try_query_filtered::<Entity, With<PrimaryWindow>>()
        .and_then(|mut windows| windows.iter(world).next())
    else {
        return;
    };
    let measured = bevy_winit::WINIT_WINDOWS.with_borrow(|windows| {
        let window = windows.get_window(primary)?;
        let outer = window.outer_position().ok()?;
        let inner = window.inner_position().ok()?;
        let (outer_size, inner_size) = (window.outer_size(), window.inner_size());
        Some(SafeArea::between(
            ((outer.x, outer.y), (outer_size.width, outer_size.height)),
            ((inner.x, inner.y), (inner_size.width, inner_size.height)),
            window.scale_factor(),
        ))
    });
    if let Some(measured) = measured
        && let Some(mut safe) = world.get_resource_mut::<SafeArea>()
    {
        safe.set_if_neq(measured);
    }
}

/// The safe area of the screen the game is shown on: the device's ([`device_safe_area`]), grown to
/// keep clear of what the game's own views cover of it ([`set_covered`]). None where nothing covers
/// any of it, as on a desktop with no view over the game, and in a world with no window.
pub fn safe_area(world: &World) -> SafeArea {
    let device = device_safe_area(world);
    world.get_resource::<CoveredSides>().map_or(device, |covered| covered.around(device))
}

/// The safe area the device itself leaves, as last measured: a phone's notch, rounded corners and
/// home bar outside it, and none of the game's own views over it. None on a desktop, and in a world
/// with no window.
pub fn device_safe_area(world: &World) -> SafeArea {
    world.get_resource::<SafeArea>().copied().unwrap_or_default()
}

/// Tells what a view of the game's own over the screen covers of it, by `by`, a name of the view's
/// own, as how far in from each edge it reaches, the device's safe area beside it included: the safe
/// area keeps clear of it from then on. [`SafeArea::default`] once it covers nothing. A side below
/// none, or not a number, is none.
pub fn set_covered(world: &mut World, by: &str, covered: SafeArea) {
    world.get_resource_or_init::<CoveredSides>().set(by, covered);
}

// Timed by the clock on the wall rather than Bevy's, which a world with no window may not move.
fn count_frames(mut rate: ResMut<FrameRate>) {
    let now = Instant::now();
    let Some(last) = rate.last.replace(now) else {
        return;
    };
    rate.counted += 1;
    rate.over += (now - last).as_secs_f32();
    if rate.over >= COUNTED_OVER {
        rate.rate = rate.counted as f32 / rate.over;
        rate.counted = 0;
        rate.over = 0.0;
    }
}

fn pace(mut cap: ResMut<FrameCap>) {
    if cfg!(target_arch = "wasm32") {
        return;
    }
    let Some(mut every) = cap.every else {
        cap.due = None;
        return;
    };
    if cap.displayed {
        every = every.mul_f64(DISPLAY_PACED);
    }
    let now = Instant::now();
    let Some(due) = cap.due else {
        cap.due = Some(now + every);
        return;
    };
    if due > now {
        let left = due - now;
        if left > SPUN {
            std::thread::sleep(left - SPUN);
        }
        while Instant::now() < due {
            std::hint::spin_loop();
        }
        cap.due = Some(due + every);
    } else {
        // Late: the next a share after this one, not after when this one was due.
        cap.due = Some(now + every);
    }
}

/// How many frames a second are drawn, as last counted: over the frames so far before the first
/// half second has passed, and none before the first frame.
pub fn frame_rate(world: &World) -> f32 {
    world.get_resource::<FrameRate>().map_or(0.0, |rate| {
        if rate.rate > 0.0 || rate.over <= 0.0 {
            rate.rate
        } else {
            rate.counted as f32 / rate.over
        }
    })
}

/// Shows the game as `settings` say from the next frame: the main window's mode, screen, size and
/// present mode, where there is one, and the cap on the frames, in any world. What is so already is
/// no change; a move between screens that winit makes in two steps takes a frame more.
///
/// # Errors
///
/// [`AbyssError::InvalidDisplay`] for a mode there is none of, a cap above [`MOST_FRAMES`], a
/// screen there is none of, or a resolution the screen does not show.
pub fn apply(world: &mut World, settings: &DisplaySettings) -> AbyssResult<()> {
    if settings.mode > display_mode::EXCLUSIVE {
        return Err(AbyssError::InvalidDisplay(format!(
            "a window is shown windowed (0), borderless (1) or exclusive (2), not {}",
            settings.mode
        )));
    }
    if settings.frame_cap > MOST_FRAMES {
        return Err(AbyssError::InvalidDisplay(format!(
            "frames are capped at {MOST_FRAMES} a second at most, not {}",
            settings.frame_cap
        )));
    }

    // The screen and its mode are found first: a screen there is none of, or a resolution it does
    // not show, is refused with nothing changed, the cap included.
    let chosen = chosen_screen(world, settings.on_screen)?;
    let target = match chosen {
        Some(screen) => world.get::<Monitor>(screen).cloned(),
        None => monitor_of(world),
    };
    let on = chosen.map_or(MonitorSelection::Current, MonitorSelection::Entity);
    let mode = match settings.mode {
        display_mode::BORDERLESS => WindowMode::BorderlessFullscreen(on),
        // A phone's screen and a browser's page have no video modes to choose among: the screen is
        // the game's as borderless makes it.
        display_mode::EXCLUSIVE if WHOLE_SCREEN_ALWAYS => {
            WindowMode::BorderlessFullscreen(MonitorSelection::Current)
        }
        display_mode::EXCLUSIVE => {
            WindowMode::Fullscreen(on, video_mode_for(target.as_ref(), settings)?)
        }
        _ => WindowMode::Windowed,
    };
    let every = (settings.frame_cap > 0)
        .then(|| Duration::from_secs_f64(1.0 / f64::from(settings.frame_cap)));
    let shown_at = display_for(world, settings.frame_cap);
    let displayed = settings.vsync != 0
        && shown_at.is_some_and(|rate| (rate - settings.frame_cap as f32).abs() < SAME_RATE);
    let mut cap = world.get_resource_or_init::<FrameCap>();
    if cap.every != every {
        cap.every = every;
        cap.due = None;
    }
    cap.displayed = displayed;

    let mut primary = world.query_filtered::<Entity, With<PrimaryWindow>>();
    let Some(window) = primary.iter(world).next() else {
        world.get_resource_or_init::<ScreenMove>().chosen = chosen;
        return Ok(());
    };
    let shown_on = world.get::<OnMonitor>(window).map(|on| on.0);
    let current = world.get::<Window>(window).map_or(WindowMode::Windowed, |shown| shown.mode);
    let moving = world.get_resource_or_init::<ScreenMove>();
    let chosen_before = moving.chosen;
    // Until a frame has passed, winit has the mode from before a step, not the step's.
    let was = moving
        .then
        .as_ref()
        .filter(|pending| pending.waits > 0)
        .map_or(current, |pending| pending.before);
    let (now, position, then) = steps(was, shown_on, mode, chosen, chosen_before);
    let mut moving = world.resource_mut::<ScreenMove>();
    moving.chosen = chosen;
    moving.then = then.map(|step| Pending { step, before: was, waits: 1 });

    let sized = (settings.mode == display_mode::WINDOWED
        && settings.window_width > 0
        && settings.window_height > 0)
        .then_some((settings.window_width as f32, settings.window_height as f32));
    if let Some(mut shown) = world.get_mut::<Window>(window) {
        if shown.mode != now {
            shown.mode = now;
        }
        if let Some(position) = position {
            shown.position = position;
        }
        if let Some((width, height)) = sized
            && (shown.resolution.width(), shown.resolution.height()) != (width, height)
        {
            shown.resolution.set(width, height);
        }
    }
    let present =
        if settings.vsync != 0 { PresentMode::AutoVsync } else { PresentMode::AutoNoVsync };
    present_as(world, window, present);
    Ok(())
}

/// What the main window is told for `mode` on the screen `chosen`, from `was` on `shown_on`: the
/// mode now, where it is moved to now, and what it is told a frame later. See the module's
/// "Screens".
fn steps(
    was: WindowMode,
    shown_on: Option<Entity>,
    mode: WindowMode,
    chosen: Option<Entity>,
    chosen_before: Option<Entity>,
) -> (WindowMode, Option<WindowPosition>, Option<Then>) {
    let Some(screen) = chosen else {
        return (mode, None, None);
    };
    match (was, mode) {
        (WindowMode::Fullscreen(from, _), WindowMode::Fullscreen(..))
            if exclusive_on(from, shown_on) != Some(screen) =>
        {
            let borderless = WindowMode::BorderlessFullscreen(MonitorSelection::Entity(screen));
            (borderless, None, Some(Then::Mode(mode)))
        }
        (
            WindowMode::BorderlessFullscreen(_) | WindowMode::Fullscreen(..),
            WindowMode::Windowed,
        ) => (mode, None, Some(Then::Center(screen))),
        (WindowMode::Windowed, WindowMode::Windowed)
            if chosen_before != Some(screen) && shown_on != Some(screen) =>
        {
            let centered = WindowPosition::Centered(MonitorSelection::Entity(screen));
            (mode, Some(centered), None)
        }
        _ => (mode, None, None),
    }
}

/// The screen a window exclusive across `from` is on: the one it names, or the one it is on.
fn exclusive_on(from: MonitorSelection, shown_on: Option<Entity>) -> Option<Entity> {
    match from {
        MonitorSelection::Entity(screen) => Some(screen),
        _ => shown_on,
    }
}

/// Tells the main window what a move between screens tells it a frame later, once that frame has
/// passed.
fn move_on(mut moving: ResMut<ScreenMove>, mut windows: Query<&mut Window, With<PrimaryWindow>>) {
    let Some(pending) = moving.then.as_mut() else {
        return;
    };
    if pending.waits > 0 {
        pending.waits -= 1;
        return;
    }
    let Some(pending) = moving.then.take() else {
        return;
    };
    let Ok(mut shown) = windows.single_mut() else {
        return;
    };
    match pending.step {
        Then::Mode(mode) => shown.mode = mode,
        Then::Center(screen) => {
            shown.position = WindowPosition::Centered(MonitorSelection::Entity(screen));
        }
    }
}

/// The monitor `on_screen` names: none for 0, and always none on a phone and in a browser, whose
/// one screen is the game's.
fn chosen_screen(world: &mut World, on_screen: u32) -> AbyssResult<Option<Entity>> {
    if on_screen == 0 || WHOLE_SCREEN_ALWAYS {
        return Ok(None);
    }
    let sorted = sorted_monitors(world);
    sorted.get(on_screen as usize - 1).map(|(screen, ..)| Some(*screen)).ok_or_else(|| {
        AbyssError::InvalidDisplay(format!(
            "there is no screen {}: there are {}",
            on_screen - 1,
            sorted.len()
        ))
    })
}

/// Every monitor, the primary first, then the rest from left to right and top to bottom: the
/// order of [`screens`], which a screen's number is a place in.
fn sorted_monitors(world: &mut World) -> Vec<(Entity, Monitor, bool)> {
    let mut monitors = world.query::<(Entity, &Monitor, Has<PrimaryMonitor>)>();
    let mut sorted: Vec<(Entity, Monitor, bool)> = monitors
        .iter(world)
        .map(|(screen, monitor, primary)| (screen, monitor.clone(), primary))
        .collect();
    sorted.sort_by_key(|(_, monitor, primary)| {
        (!primary, monitor.physical_position.x, monitor.physical_position.y)
    });
    sorted
}

/// The screens the game can be shown on, the primary first, then the rest from left to right and
/// top to bottom, and the place among them of the one the main window is on now, or of the primary
/// where it is on none yet. None on a phone and in a browser, whose one screen is the game's, and
/// in a world with no monitor.
pub fn screens(world: &mut World) -> (Vec<Screen>, Option<usize>) {
    if WHOLE_SCREEN_ALWAYS {
        return (Vec::new(), None);
    }
    let sorted = sorted_monitors(world);
    let mut windows = world.query_filtered::<&OnMonitor, With<PrimaryWindow>>();
    let on = windows.iter(world).next().map(|on| on.0);
    let now = on
        .and_then(|on| sorted.iter().position(|(screen, ..)| *screen == on))
        .or_else(|| sorted.iter().position(|(.., primary)| *primary));
    let screens = sorted
        .into_iter()
        .map(|(_, monitor, primary)| {
            let name = monitor.name.unwrap_or_default();
            Screen {
                row: ScreenRow {
                    width: monitor.physical_width,
                    height: monitor.physical_height,
                    refresh_millihertz: monitor.refresh_rate_millihertz.unwrap_or(0),
                    primary: u32::from(primary),
                    name_length: name.len() as u32,
                },
                name,
            }
        })
        .collect();
    (screens, now)
}

/// How the game is shown now: the main window's mode and present mode, as asked of it where it is
/// being sized, and the cap; a world with no window windowed and waiting.
pub fn settings_of(world: &mut World) -> DisplaySettings {
    let frame_cap = world
        .get_resource::<FrameCap>()
        .and_then(|cap| cap.every)
        .map_or(0, |every| (1.0 / every.as_secs_f64()).round() as u32);
    let on_screen = screen_number(world);
    let mut primary = world.query_filtered::<Entity, With<PrimaryWindow>>();
    let Some(window) = primary.iter(world).next() else {
        return DisplaySettings {
            mode: display_mode::WINDOWED,
            vsync: 1,
            frame_cap,
            on_screen,
            ..DisplaySettings::default()
        };
    };
    let Some(shown) = world.get::<Window>(window) else {
        return DisplaySettings {
            mode: display_mode::WINDOWED,
            vsync: 1,
            frame_cap,
            on_screen,
            ..DisplaySettings::default()
        };
    };
    let (mode, screen) = match shown.mode {
        WindowMode::Windowed => (display_mode::WINDOWED, ScreenMode::default()),
        WindowMode::BorderlessFullscreen(_) => (display_mode::BORDERLESS, ScreenMode::default()),
        WindowMode::Fullscreen(_, VideoModeSelection::Current) => {
            (display_mode::EXCLUSIVE, ScreenMode::default())
        }
        WindowMode::Fullscreen(_, VideoModeSelection::Specific(video)) => {
            (display_mode::EXCLUSIVE, screen_mode_of(&video))
        }
    };
    let window_width = shown.resolution.width().round() as u32;
    let window_height = shown.resolution.height().round() as u32;
    let present = presented(world, window).unwrap_or(shown.present_mode);
    let vsync = u32::from(matches!(
        present,
        PresentMode::AutoVsync | PresentMode::Fifo | PresentMode::FifoRelaxed
    ));
    DisplaySettings {
        mode,
        vsync,
        frame_cap,
        window_width,
        window_height,
        screen_width: screen.width,
        screen_height: screen.height,
        screen_refresh_millihertz: screen.refresh_millihertz,
        on_screen,
    }
}

/// The number [`DisplaySettings::on_screen`] says of the screen the game was last told to be shown
/// on: 1 for the first of [`screens`], 0 for none.
fn screen_number(world: &mut World) -> u32 {
    let Some(chosen) = world.get_resource::<ScreenMove>().and_then(|moving| moving.chosen) else {
        return 0;
    };
    sorted_monitors(world)
        .iter()
        .position(|(screen, ..)| *screen == chosen)
        .map_or(0, |at| at as u32 + 1)
}

/// The ways the screen the game is on can be shown, as winit reads its video modes: largest first,
/// the fastest refresh first at each size, each once. None where there is no screen to read: in a
/// world with no monitor, in a browser, and on a phone.
pub fn screen_modes(world: &mut World) -> Vec<ScreenMode> {
    if WHOLE_SCREEN_ALWAYS {
        return Vec::new();
    }
    let Some(monitor) = monitor_of(world) else {
        return Vec::new();
    };
    let mut modes: Vec<ScreenMode> = monitor.video_modes.iter().map(screen_mode_of).collect();
    modes.sort_by(|a, b| {
        (b.width, b.height, b.refresh_millihertz).cmp(&(a.width, a.height, a.refresh_millihertz))
    });
    modes.dedup();
    modes
}

fn screen_mode_of(video: &VideoMode) -> ScreenMode {
    ScreenMode {
        width: video.physical_size.x,
        height: video.physical_size.y,
        refresh_millihertz: video.refresh_rate_millihertz,
    }
}

/// The video mode exclusive fullscreen asks for: the one the screen shows where none is asked for;
/// otherwise the screen's mode at the size asked for, at the rate asked for or its fastest there.
/// Where no screen is known yet, the size and rate as asked.
fn video_mode_for(
    monitor: Option<&Monitor>,
    settings: &DisplaySettings,
) -> AbyssResult<VideoModeSelection> {
    if settings.screen_width == 0 || settings.screen_height == 0 {
        return Ok(VideoModeSelection::Current);
    }
    let size = UVec2::new(settings.screen_width, settings.screen_height);
    let wanted = settings.screen_refresh_millihertz;
    let Some(monitor) = monitor else {
        return Ok(VideoModeSelection::Specific(VideoMode {
            physical_size: size,
            bit_depth: 32,
            refresh_rate_millihertz: wanted,
        }));
    };
    monitor
        .video_modes
        .iter()
        .filter(|video| video.physical_size == size)
        .filter(|video| {
            wanted == 0
                || (video.refresh_rate_millihertz as f32 - wanted as f32).abs() < SAME_RATE * 1000.0
        })
        .max_by_key(|video| (video.refresh_rate_millihertz, video.bit_depth))
        .map(|video| VideoModeSelection::Specific(*video))
        .ok_or_else(|| {
            let at = if wanted == 0 {
                String::new()
            } else {
                format!(" at {} Hz", wanted as f32 / 1000.0)
            };
            AbyssError::InvalidDisplay(format!("the screen shows no {}x{}{at}", size.x, size.y))
        })
}

/// The monitor the game was told to be shown on, else the one the main window is on, or the
/// primary monitor where it is on none yet: so what is read of a screen just chosen is of it,
/// before the window has moved there.
fn monitor_of(world: &mut World) -> Option<Monitor> {
    let chosen = world.get_resource::<ScreenMove>().and_then(|moving| moving.chosen);
    let mut windows = world.query_filtered::<&OnMonitor, With<PrimaryWindow>>();
    let on = windows.iter(world).next().map(|on| on.0);
    let mut primary = world.query_filtered::<Entity, (With<Monitor>, With<PrimaryMonitor>)>();
    let primary = primary.iter(world).next();
    [chosen, on, primary]
        .into_iter()
        .flatten()
        .find_map(|monitor| world.get::<Monitor>(monitor))
        .cloned()
}

/// The refresh rates the display the game is shown on can show at the resolution it shows, highest
/// first, each once, and the one it shows now: what a settings screen offers a cap among. None and
/// 0 where there is no display to read: in a world with no monitor, and in a browser.
pub fn refresh_rates(world: &mut World) -> RefreshRates {
    #[cfg(target_os = "android")]
    {
        let _ = world;
        android::refresh_rates()
            .map(|(mut rates, now)| {
                rates.extend([now, EVERY_PHONE]);
                RefreshRates { rates: distinct(rates), now }
            })
            .unwrap_or_default()
    }
    #[cfg(not(target_os = "android"))]
    {
        monitor_rates(world)
    }
}

/// The rates of the monitor the main window is on, or of the primary monitor where it is on none
/// yet, as winit reads them: its video modes at the resolution it shows, or all of its modes where
/// none is at it, and the one it shows now among them.
#[cfg_attr(target_os = "android", allow(dead_code))]
fn monitor_rates(world: &mut World) -> RefreshRates {
    let Some(monitor) = monitor_of(world) else {
        return RefreshRates::default();
    };
    let size = monitor.physical_size();
    let mut at_size: Vec<u32> = monitor
        .video_modes
        .iter()
        .filter(|mode| mode.physical_size == size)
        .map(|mode| mode.refresh_rate_millihertz)
        .collect();
    if at_size.is_empty() {
        at_size = monitor.video_modes.iter().map(|mode| mode.refresh_rate_millihertz).collect();
    }
    at_size.extend(monitor.refresh_rate_millihertz);
    let hertz = |millihertz: u32| millihertz as f32 / 1000.0;
    RefreshRates {
        rates: distinct(at_size.into_iter().map(hertz).collect()),
        now: monitor.refresh_rate_millihertz.map_or(0.0, hertz),
    }
}

/// `rates` highest first, with none that is the same rate as one higher, and none of 0 or less.
fn distinct(mut rates: Vec<f32>) -> Vec<f32> {
    rates.retain(|rate| *rate > 0.0);
    rates.sort_by(|a, b| b.total_cmp(a));
    let mut kept: Vec<f32> = Vec::with_capacity(rates.len());
    for rate in rates {
        if kept.last().is_none_or(|last| last - rate >= SAME_RATE) {
            kept.push(rate);
        }
    }
    kept
}

/// The display's refresh rate frames capped at `cap` a second are shown at: on a phone the one its
/// display is asked for, as the module's notes say; elsewhere the one the display shows now, where
/// that is the cap. None for no cap.
fn display_for(world: &mut World, cap: u32) -> Option<f32> {
    #[cfg(target_os = "android")]
    {
        let rate = rate_for(cap, &refresh_rates(world).rates);
        android::prefer(rate.unwrap_or(0.0));
        rate
    }
    #[cfg(not(target_os = "android"))]
    {
        let now = refresh_rates(world).now;
        (cap > 0 && (now - cap as f32).abs() < SAME_RATE).then_some(now)
    }
}

/// Of `rates`, highest first, the one to show frames capped at `cap` at: the cap's own, or the
/// lowest whole multiple of it; none for no cap, or a cap no rate is a multiple of.
#[cfg_attr(not(target_os = "android"), allow(dead_code))]
fn rate_for(cap: u32, rates: &[f32]) -> Option<f32> {
    if cap == 0 {
        return None;
    }
    let cap = cap as f32;
    let same = rates.iter().copied().find(|rate| (rate - cap).abs() < SAME_RATE);
    same.or_else(|| {
        rates.iter().rev().copied().find(|rate| {
            let times = (rate / cap).round();
            times >= 2.0 && (rate - times * cap).abs() < SAME_RATE
        })
    })
}

/// Has a window present as `mode`: or, while Windows sizes it and it waits for nothing, given that
/// back once it is let go of.
fn present_as(world: &mut World, window: Entity, mode: PresentMode) {
    #[cfg(target_os = "windows")]
    if crate::window::moving::present_after_sizing(world, window, mode) {
        return;
    }
    if let Some(mut shown) = world.get_mut::<Window>(window)
        && shown.present_mode != mode
    {
        shown.present_mode = mode;
    }
}

/// What a window presents as once Windows has let go of sizing it, where it is sizing it.
fn presented(world: &World, window: Entity) -> Option<PresentMode> {
    #[cfg(target_os = "windows")]
    {
        crate::window::moving::presented_after_sizing(world, window)
    }
    #[cfg(not(target_os = "windows"))]
    {
        let _ = (world, window);
        None
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use bevy_ecs::system::RunSystemOnce;

    fn world_with_a_window() -> (World, Entity) {
        let mut world = World::new();
        let window = world.spawn((Window::default(), PrimaryWindow)).id();
        (world, window)
    }

    /// The safe area from winit's two rectangles, in logical pixels: an iPhone 16e on its side,
    /// 2532 by 1170 at 3, its notch's side and the other kept clear by 47 points and its home bar
    /// by 21; upright, its notch's 47 at the top and its home bar's 34 at the bottom; and in a
    /// scaled interface's pixels. A desktop's are the same rectangle, none; and a world that never
    /// measured says none.
    #[test]
    fn the_safe_area_is_how_far_in_the_part_nothing_covers_starts() {
        let sideways = SafeArea::between(((0, 0), (2532, 1170)), ((141, 0), (2250, 1107)), 3.0);
        assert_eq!(sideways, SafeArea { top: 0.0, right: 47.0, bottom: 21.0, left: 47.0 });

        let upright = SafeArea::between(((0, 0), (1170, 2532)), ((0, 141), (1170, 2289)), 3.0);
        assert_eq!(upright, SafeArea { top: 47.0, right: 0.0, bottom: 34.0, left: 0.0 });

        // In an interface laid out for 1080 pixels high, drawn on the 390 points of the phone on
        // its side, as many of its pixels as pad by those points.
        let drawn = sideways.in_interface(390.0 / 1080.0);
        assert!((drawn.left - 47.0 * 1080.0 / 390.0).abs() < 1e-3 && drawn.top == 0.0);
        assert_eq!(sideways.in_interface(0.0), sideways);

        let desktop =
            SafeArea::between(((200, 100), (2560, 1440)), ((200, 100), (2560, 1440)), 2.0);
        assert_eq!(desktop, SafeArea::default());
        assert_eq!(safe_area(&World::new()), SafeArea::default());
    }

    /// What the game's own views cover grows the safe area side by side: a banner at the bottom of an
    /// upright iPhone, above its home bar, reaches further up than the home bar does, and the notch
    /// keeps the top; two views each keep theirs; one told none lets go, and so does one told what
    /// isn't a side. The device's own is the measured one throughout.
    #[test]
    fn what_the_games_views_cover_grows_the_safe_area() {
        let mut world = World::new();
        let upright = SafeArea { top: 47.0, right: 0.0, bottom: 34.0, left: 0.0 };
        world.insert_resource(upright);

        let banner = SafeArea { top: 0.0, right: 0.0, bottom: 34.0 + 50.0, left: 0.0 };
        set_covered(&mut world, "ads", banner);
        assert_eq!(safe_area(&world), SafeArea { bottom: 84.0, ..upright });
        assert_eq!(device_safe_area(&world), upright);

        set_covered(
            &mut world,
            "badge",
            SafeArea { top: 20.0, right: 60.0, bottom: 0.0, left: 0.0 },
        );
        assert_eq!(safe_area(&world), SafeArea { right: 60.0, bottom: 84.0, ..upright });

        set_covered(&mut world, "ads", SafeArea::default());
        set_covered(
            &mut world,
            "badge",
            SafeArea { top: f32::NAN, right: -5.0, bottom: f32::INFINITY, left: 0.0 },
        );
        assert_eq!(safe_area(&world), upright);
        assert_eq!(world.resource::<CoveredSides>(), &CoveredSides::default());
    }

    /// The safe area from an Android activity's insets in physical pixels, in logical ones: an
    /// SM-S166V upright, its camera's cutout 100 pixels at the top at a density of 2.8125, and on
    /// its side, the cutout at its left; an inset below none is none, and a scale of none is one.
    #[test]
    fn an_android_safe_area_is_its_insets_at_the_windows_scale() {
        let upright = SafeArea::of_physical([100, 0, 0, 0], 2.8125);
        assert!((upright.top - 35.555_557).abs() < 1e-4, "{upright:?}");
        assert_eq!((upright.right, upright.bottom, upright.left), (0.0, 0.0, 0.0));

        let sideways = SafeArea::of_physical([0, 0, 0, 100], 2.8125);
        assert!((sideways.left - 35.555_557).abs() < 1e-4 && sideways.top == 0.0, "{sideways:?}");

        assert_eq!(
            SafeArea::of_physical([-4, 30, 0, 0], 0.0),
            SafeArea { top: 0.0, right: 30.0, bottom: 0.0, left: 0.0 }
        );
    }

    /// Told, the main window is shown as it says - borderless across the screen it is on, or
    /// framed; waiting for the display or not - and the frames capped; read back as told, and a cap
    /// of none taken off.
    #[test]
    fn the_main_window_is_shown_as_it_is_told() {
        let (mut world, window) = world_with_a_window();
        let told = told(display_mode::BORDERLESS, 0, 60);
        apply(&mut world, &told).unwrap();

        let shown = world.get::<Window>(window).unwrap();
        assert_eq!(shown.mode, WindowMode::BorderlessFullscreen(MonitorSelection::Current));
        assert_eq!(shown.present_mode, PresentMode::AutoNoVsync);
        assert_eq!(first_three(settings_of(&mut world)), first_three(told));

        let back = told_windowed();
        apply(&mut world, &back).unwrap();
        let shown = world.get::<Window>(window).unwrap();
        assert_eq!(
            (shown.mode, shown.present_mode),
            (WindowMode::Windowed, PresentMode::AutoVsync)
        );
        assert_eq!(first_three(settings_of(&mut world)), first_three(back));
    }

    /// Settings of `mode`, `vsync` and `frame_cap`, no size asked for.
    fn told(mode: u32, vsync: u32, frame_cap: u32) -> DisplaySettings {
        DisplaySettings { mode, vsync, frame_cap, ..DisplaySettings::default() }
    }

    /// Framed and waiting for the display, with no cap.
    fn told_windowed() -> DisplaySettings {
        told(display_mode::WINDOWED, 1, 0)
    }

    fn first_three(settings: DisplaySettings) -> (u32, u32, u32) {
        (settings.mode, settings.vsync, settings.frame_cap)
    }

    /// Exclusive, the screen is the game's at the mode asked for: at a resolution, its fastest
    /// rate there, or the rate asked for, 59.94 being 60; at the resolution it shows where none is
    /// asked for; read back as shown. A resolution or a rate the screen does not show is refused,
    /// the window and the cap left as they were.
    #[test]
    fn exclusive_takes_the_screen_at_one_of_its_modes() {
        let (mut world, window) = world_with_a_window();
        world.spawn((monitor(60_000), PrimaryMonitor));
        let exclusive = |width, height, rate| DisplaySettings {
            screen_width: width,
            screen_height: height,
            screen_refresh_millihertz: rate,
            ..told(display_mode::EXCLUSIVE, 1, 0)
        };
        let mode_of = |world: &World| world.get::<Window>(window).unwrap().mode;
        let video = |width, height, refresh_rate_millihertz| {
            WindowMode::Fullscreen(
                MonitorSelection::Current,
                VideoModeSelection::Specific(VideoMode {
                    physical_size: UVec2::new(width, height),
                    bit_depth: 32,
                    refresh_rate_millihertz,
                }),
            )
        };

        apply(&mut world, &exclusive(1920, 1080, 0)).unwrap();
        assert_eq!(mode_of(&world), video(1920, 1080, 144_000), "its fastest there");
        let shown = settings_of(&mut world);
        assert_eq!(
            (shown.mode, shown.screen_width, shown.screen_height, shown.screen_refresh_millihertz),
            (display_mode::EXCLUSIVE, 1920, 1080, 144_000)
        );

        apply(&mut world, &exclusive(1920, 1080, 60_000)).unwrap();
        assert_eq!(mode_of(&world), video(1920, 1080, 60_000));
        apply(&mut world, &exclusive(1280, 720, 0)).unwrap();
        assert_eq!(mode_of(&world), video(1280, 720, 75_000));
        apply(&mut world, &exclusive(0, 0, 0)).unwrap();
        assert_eq!(
            mode_of(&world),
            WindowMode::Fullscreen(MonitorSelection::Current, VideoModeSelection::Current)
        );

        for refused in [exclusive(800, 600, 0), exclusive(1280, 720, 60_000)] {
            let capped = DisplaySettings { frame_cap: 30, ..refused };
            assert!(matches!(apply(&mut world, &capped), Err(AbyssError::InvalidDisplay(_))));
        }
        assert_eq!(
            mode_of(&world),
            WindowMode::Fullscreen(MonitorSelection::Current, VideoModeSelection::Current)
        );
        assert_eq!(settings_of(&mut world).frame_cap, 0);
    }

    /// Framed, the window takes the size asked for, read back as it is; none asked for leaves it as
    /// it is, and a size asked for while it is not framed is not applied.
    #[test]
    fn framed_the_window_takes_the_size_asked_for() {
        let (mut world, window) = world_with_a_window();
        let sized = |width, height, mode| DisplaySettings {
            window_width: width,
            window_height: height,
            ..told(mode, 1, 0)
        };
        let size_of = |world: &World| {
            let shown = &world.get::<Window>(window).unwrap().resolution;
            (shown.width(), shown.height())
        };

        apply(&mut world, &sized(1024, 768, display_mode::WINDOWED)).unwrap();
        assert_eq!(size_of(&world), (1024.0, 768.0));
        let shown = settings_of(&mut world);
        assert_eq!((shown.window_width, shown.window_height), (1024, 768));

        apply(&mut world, &sized(0, 0, display_mode::WINDOWED)).unwrap();
        assert_eq!(size_of(&world), (1024.0, 768.0), "none asked for");
        apply(&mut world, &sized(640, 480, display_mode::BORDERLESS)).unwrap();
        assert_eq!(size_of(&world), (1024.0, 768.0), "not framed");
    }

    /// The screen's modes are those of the monitor the window is on, largest first, the fastest
    /// first at each size, each once; none with no monitor.
    #[test]
    fn the_screens_modes_are_largest_and_fastest_first() {
        let (mut world, _) = world_with_a_window();
        assert!(screen_modes(&mut world).is_empty(), "no monitor");

        let mut shown = monitor(60_000);
        shown.video_modes.push(shown.video_modes[0]);
        world.spawn((shown, PrimaryMonitor));
        let mode =
            |width, height, refresh_millihertz| ScreenMode { width, height, refresh_millihertz };
        assert_eq!(
            screen_modes(&mut world),
            vec![
                mode(1920, 1080, 144_000),
                mode(1920, 1080, 120_000),
                mode(1920, 1080, 60_000),
                mode(1920, 1080, 59_940),
                mode(1280, 720, 75_000),
            ]
        );
    }

    /// What is so already is no change: a window told what it is is not marked changed, which would
    /// have Bevy apply it to the platform's window again.
    #[test]
    fn what_is_so_already_is_no_change() {
        let (mut world, window) = world_with_a_window();
        let same = told_windowed();
        world.clear_trackers();
        let tick = world.change_tick();
        apply(&mut world, &same).unwrap();
        let changed = world.entity(window).get_change_ticks::<Window>().unwrap().changed;
        assert!(!changed.is_newer_than(tick, world.change_tick()), "unchanged");
    }

    /// A mode there is none of and a cap above the most are refused, the window and the cap left as
    /// they were.
    #[test]
    fn what_cannot_be_shown_is_refused() {
        let (mut world, window) = world_with_a_window();
        for refused in [told(3, 1, 0), told(display_mode::WINDOWED, 1, MOST_FRAMES + 1)] {
            assert!(matches!(apply(&mut world, &refused), Err(AbyssError::InvalidDisplay(_))));
        }
        assert_eq!(world.get::<Window>(window).unwrap().mode, WindowMode::Windowed);
        assert_eq!(settings_of(&mut world).frame_cap, 0);
    }

    /// With no window, the cap is kept all the same, and the window is read as framed and waiting.
    #[test]
    fn a_world_with_no_window_keeps_its_cap() {
        let mut world = World::new();
        apply(&mut world, &told(display_mode::BORDERLESS, 0, 144)).unwrap();
        assert_eq!(settings_of(&mut world), told(display_mode::WINDOWED, 1, 144));
    }

    /// The records C# reads and writes are the size its own are (`DisplayTests` in
    /// Abyss.Core.Tests).
    #[test]
    fn the_records_are_the_size_c_sharp_reads() {
        assert_eq!(
            (size_of::<DisplaySettings>(), size_of::<ScreenMode>(), size_of::<ScreenRow>()),
            (36, 12, 20)
        );
    }

    fn video_mode(width: u32, height: u32, refresh_rate_millihertz: u32) -> VideoMode {
        VideoMode {
            physical_size: UVec2::new(width, height),
            bit_depth: 32,
            refresh_rate_millihertz,
        }
    }

    /// Three screens: the primary at the desktop's origin as [`monitor`] is, one of 2560 by 1440 to
    /// its left, its one mode of 1920 by 1080 at 60, and one as the primary is to its right;
    /// spawned right, primary, left, so their order is the sort's. As `[primary, left, right]`.
    fn three_screens(world: &mut World) -> [Entity; 3] {
        let named = |name: &str, x: i32, monitor: Monitor| Monitor {
            name: Some(name.to_string()),
            physical_position: bevy_math::IVec2::new(x, 0),
            ..monitor
        };
        let wide = Monitor {
            physical_width: 2560,
            physical_height: 1440,
            video_modes: vec![video_mode(2560, 1440, 144_000), video_mode(1920, 1080, 60_000)],
            ..monitor(144_000)
        };
        let right = world.spawn(named("\\\\.\\DISPLAY3", 1920, monitor(60_000))).id();
        let primary =
            world.spawn((named("\\\\.\\DISPLAY1", 0, monitor(60_000)), PrimaryMonitor)).id();
        let left = world.spawn(named("\\\\.\\DISPLAY2", -2560, wide)).id();
        [primary, left, right]
    }

    /// The screens are the primary first, then the rest from left to right, each with its name, its
    /// size and its rate now; and the one the window is on among them, or the primary before it is
    /// on one. None with no monitor.
    #[test]
    fn the_screens_are_the_primary_first_then_left_to_right() {
        let (mut world, window) = world_with_a_window();
        assert_eq!(screens(&mut world), (Vec::new(), None));

        let [_, left, _] = three_screens(&mut world);
        let (found, now) = screens(&mut world);
        let names: Vec<&str> = found.iter().map(|screen| screen.name.as_str()).collect();
        assert_eq!(names, ["\\\\.\\DISPLAY1", "\\\\.\\DISPLAY2", "\\\\.\\DISPLAY3"]);
        let wide = ScreenRow {
            width: 2560,
            height: 1440,
            refresh_millihertz: 144_000,
            primary: 0,
            name_length: 12,
        };
        assert_eq!(found[1].row, wide);
        assert_eq!((found[0].row.primary, now), (1, Some(0)), "the primary, the window on none");

        world.entity_mut(window).insert(OnMonitor(left));
        assert_eq!(screens(&mut world).1, Some(1));
    }

    /// A screen chosen takes the game: framed, the window moved to its middle, once, so the player
    /// may drag it elsewhere after, and not where it is on that screen already; borderless across
    /// it; exclusive at one of its own modes, which its resolutions are as soon as it is chosen;
    /// and read back by its number. A screen there is none of is refused, nothing changed.
    #[test]
    fn a_screen_chosen_takes_the_game() {
        let (mut world, window) = world_with_a_window();
        let [primary, left, _] = three_screens(&mut world);
        world.entity_mut(window).insert(OnMonitor(primary));
        let on = |screen, settings| DisplaySettings { on_screen: screen, ..settings };
        let shown = |world: &World| {
            let shown = world.get::<Window>(window).unwrap();
            (shown.mode, shown.position)
        };

        apply(&mut world, &on(1, told_windowed())).unwrap();
        assert_eq!(shown(&world).1, WindowPosition::Automatic, "on it already");
        apply(&mut world, &on(2, told_windowed())).unwrap();
        let centered = WindowPosition::Centered(MonitorSelection::Entity(left));
        assert_eq!(shown(&world), (WindowMode::Windowed, centered));
        let dragged = WindowPosition::At(bevy_math::IVec2::new(100, 100));
        world.get_mut::<Window>(window).unwrap().position = dragged;
        apply(&mut world, &on(2, told(display_mode::WINDOWED, 0, 0))).unwrap();
        assert_eq!(shown(&world).1, dragged, "moved once");

        apply(&mut world, &on(2, told(display_mode::BORDERLESS, 1, 0))).unwrap();
        let across = WindowMode::BorderlessFullscreen(MonitorSelection::Entity(left));
        assert_eq!(shown(&world).0, across);
        assert_eq!(settings_of(&mut world).on_screen, 2);
        let largest = ScreenMode { width: 2560, height: 1440, refresh_millihertz: 144_000 };
        assert_eq!(
            screen_modes(&mut world)[0],
            largest,
            "the chosen screen's, the window not there"
        );

        let exclusive = DisplaySettings {
            screen_width: 1920,
            screen_height: 1080,
            ..on(2, told(display_mode::EXCLUSIVE, 1, 0))
        };
        apply(&mut world, &exclusive).unwrap();
        let at_its_60 = WindowMode::Fullscreen(
            MonitorSelection::Entity(left),
            VideoModeSelection::Specific(video_mode(1920, 1080, 60_000)),
        );
        assert_eq!(shown(&world).0, at_its_60, "its own fastest, not the primary's 144");

        let refused = on(4, told(display_mode::BORDERLESS, 1, 30));
        assert!(matches!(apply(&mut world, &refused), Err(AbyssError::InvalidDisplay(_))));
        assert_eq!(shown(&world).0, at_its_60);
        assert_eq!((settings_of(&mut world).on_screen, settings_of(&mut world).frame_cap), (2, 0));
    }

    /// Exclusive on one screen to exclusive on another goes borderless across the other first, as
    /// winit puts every screen's resolution back for that, and exclusive there once a frame has
    /// passed; a call in that frame is told from the mode before, so a settings screen that sets
    /// the screen and then the resolution moves once. On the screen it is on, exclusive is at once.
    #[test]
    fn exclusive_moves_to_another_screen_from_borderless_there() {
        let (mut world, window) = world_with_a_window();
        let [primary, left, _] = three_screens(&mut world);
        world.entity_mut(window).insert(OnMonitor(primary));
        let mode_of = |world: &World| world.get::<Window>(window).unwrap().mode;
        let exclusive = |screen, width, height| DisplaySettings {
            on_screen: screen,
            screen_width: width,
            screen_height: height,
            ..told(display_mode::EXCLUSIVE, 1, 0)
        };

        apply(&mut world, &exclusive(1, 1280, 720)).unwrap();
        let at_720 = WindowMode::Fullscreen(
            MonitorSelection::Entity(primary),
            VideoModeSelection::Specific(video_mode(1280, 720, 75_000)),
        );
        assert_eq!(mode_of(&world), at_720);
        world.run_system_once(move_on).unwrap();
        assert_eq!(mode_of(&world), at_720, "nothing to move on to");

        apply(&mut world, &exclusive(2, 0, 0)).unwrap();
        apply(&mut world, &exclusive(2, 2560, 1440)).unwrap();
        let across = WindowMode::BorderlessFullscreen(MonitorSelection::Entity(left));
        assert_eq!(mode_of(&world), across);
        world.run_system_once(move_on).unwrap();
        assert_eq!(mode_of(&world), across, "until a frame has passed");
        world.run_system_once(move_on).unwrap();
        let at_1440 = WindowMode::Fullscreen(
            MonitorSelection::Entity(left),
            VideoModeSelection::Specific(video_mode(2560, 1440, 144_000)),
        );
        assert_eq!(mode_of(&world), at_1440);
    }

    /// Across a screen to framed on it, winit gives the window back its place and its size, and it
    /// is centered on the screen once a frame has passed, at that size.
    #[test]
    fn a_window_framed_again_is_centered_the_frame_after() {
        let (mut world, window) = world_with_a_window();
        let [primary, left, _] = three_screens(&mut world);
        world.entity_mut(window).insert(OnMonitor(primary));
        let position_of = |world: &World| world.get::<Window>(window).unwrap().position;
        let on_left = |settings| DisplaySettings { on_screen: 2, ..settings };

        apply(&mut world, &on_left(told(display_mode::BORDERLESS, 1, 0))).unwrap();
        world.entity_mut(window).insert(OnMonitor(left));
        apply(&mut world, &on_left(told_windowed())).unwrap();
        assert_eq!(world.get::<Window>(window).unwrap().mode, WindowMode::Windowed);
        assert_eq!(position_of(&world), WindowPosition::Automatic);
        world.run_system_once(move_on).unwrap();
        assert_eq!(position_of(&world), WindowPosition::Automatic, "until a frame has passed");
        world.run_system_once(move_on).unwrap();
        assert_eq!(position_of(&world), WindowPosition::Centered(MonitorSelection::Entity(left)));
    }

    /// A monitor of 1920 by 1080 showing `now`, with modes at 60 (and 59.94), 144 and 120 at its
    /// resolution and one at 75 at another.
    fn monitor(now: u32) -> Monitor {
        let mode = |width, height, refresh_rate_millihertz| bevy_window::VideoMode {
            physical_size: bevy_math::UVec2::new(width, height),
            bit_depth: 32,
            refresh_rate_millihertz,
        };
        Monitor {
            name: None,
            physical_width: 1920,
            physical_height: 1080,
            physical_position: bevy_math::IVec2::ZERO,
            refresh_rate_millihertz: Some(now),
            scale_factor: 1.0,
            video_modes: vec![
                mode(1920, 1080, 60_000),
                mode(1920, 1080, 59_940),
                mode(1920, 1080, 144_000),
                mode(1920, 1080, 120_000),
                mode(1280, 720, 75_000),
            ],
        }
    }

    /// The rates are those of the monitor the main window is on, or of the primary monitor before
    /// it is on one: at the resolution it shows, highest first, each once; and none with no
    /// monitor.
    #[test]
    fn the_rates_are_of_the_monitor_the_window_is_on() {
        let (mut world, window) = world_with_a_window();
        assert_eq!(refresh_rates(&mut world), RefreshRates::default(), "no monitor");

        world.spawn((monitor(60_000), PrimaryMonitor));
        assert_eq!(
            refresh_rates(&mut world),
            RefreshRates { rates: vec![144.0, 120.0, 60.0], now: 60.0 }
        );

        let mut other = monitor(165_000);
        other.video_modes = vec![other.video_modes[0]];
        let other = world.spawn(other).id();
        world.entity_mut(window).insert(OnMonitor(other));
        assert_eq!(
            refresh_rates(&mut world),
            RefreshRates { rates: vec![165.0, 60.0], now: 165.0 },
            "the one it shows now among them"
        );
    }

    /// A cap at the rate the monitor shows, the game waiting for it, is paced by the display; one
    /// at another rate, or not waiting, by the cap alone.
    #[test]
    fn a_cap_at_the_displays_rate_is_paced_by_it() {
        let (mut world, _) = world_with_a_window();
        world.spawn((monitor(60_000), PrimaryMonitor));
        let displayed = |world: &mut World, vsync, frame_cap| {
            apply(world, &told(display_mode::WINDOWED, vsync, frame_cap)).unwrap();
            world.resource::<FrameCap>().displayed
        };
        assert!(displayed(&mut world, 1, 60));
        assert!(!displayed(&mut world, 0, 60), "not waiting");
        assert!(!displayed(&mut world, 1, 144), "another rate");
        assert!(!displayed(&mut world, 1, 0), "no cap");
    }

    /// A phone's display is asked for the cap's own rate, or the lowest whole multiple of it; for
    /// none where there is no cap, or no rate is a multiple of it.
    #[test]
    fn the_rate_for_a_cap_is_its_own_or_its_lowest_multiple() {
        let rates = [120.0, 90.0, 60.0];
        assert_eq!(rate_for(60, &rates), Some(60.0));
        assert_eq!(rate_for(90, &rates), Some(90.0));
        assert_eq!(rate_for(30, &rates), Some(60.0));
        assert_eq!(rate_for(45, &rates), Some(90.0));
        assert_eq!(rate_for(40, &rates), Some(120.0));
        assert_eq!(rate_for(144, &rates), None);
        assert_eq!(rate_for(0, &rates), None);
    }

    /// While Windows sizes the window, which waits for nothing meanwhile, a present mode asked for
    /// is what it is given back after, and read back as asked.
    #[cfg(target_os = "windows")]
    #[test]
    fn a_present_mode_asked_for_while_sized_is_given_back_after() {
        let (mut world, window) = world_with_a_window();
        world
            .entity_mut(window)
            .insert(crate::window::moving::WaitedForTheDisplay(PresentMode::AutoVsync));
        world.get_mut::<Window>(window).unwrap().present_mode = PresentMode::AutoNoVsync;

        let told = told(display_mode::WINDOWED, 0, 0);
        apply(&mut world, &told).unwrap();
        assert_eq!(world.get::<Window>(window).unwrap().present_mode, PresentMode::AutoNoVsync);
        assert_eq!(
            crate::window::moving::presented_after_sizing(&world, window),
            Some(PresentMode::AutoNoVsync),
            "given back after"
        );
        assert_eq!(settings_of(&mut world).vsync, 0);
    }
}
