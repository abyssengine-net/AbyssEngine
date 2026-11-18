//! What a game says of how it is shown as it plays — its window across the screen or in a frame,
//! waiting for the display or not, and no more frames a second than it asks for — and how many
//! frames a second it is drawing: what a settings screen offers and a debug screen shows.
//!
//! # The main window, changed as Bevy changes one
//!
//! Its mode and its present mode are fields of the primary [`Window`], which Bevy's winit side
//! applies whenever they change (bevy_winit 0.19.1, `src/system.rs`, `changed_windows`): borderless
//! across the screen it is on, as a Player's Borderless Fullscreen opens it, or framed; and
//! presented as the display refreshes, or as soon as a frame is ready. While Windows sizes a window
//! it waits for nothing ([`crate::window`]'s `moving`), and a present mode asked for meanwhile is
//! what it is given back after.
//!
//! # A cap on the frames
//!
//! Bevy draws as fast as the display lets it, or as fast as it can where it waits for nothing. A cap
//! holds the main thread at the end of each frame, in `Last`, until a frame's share of a second has
//! passed since the last one was due: asleep for most of it and spinning for the last stretch, as a
//! sleep wakes late by as much as a millisecond. A frame that came late is not made up for: the next
//! is due a share after it, so a stall is not followed by a burst.
//!
//! In a browser there is no cap: the page is drawn as often as the browser draws it, and its one
//! thread can be neither put to sleep nor held.
//!
//! # Refresh rates
//!
//! The rates the display the game is on refreshes at, which a settings screen offers its caps
//! among ([`refresh_rates`]). On a desktop they are its monitor's video modes at the resolution it
//! shows, as winit reads them; on Android, where winit reads none (winit 0.30, its Android
//! `MonitorHandle` says 60 of every display), they are the rates the game's activity reads through
//! JNI (`display/android.rs`), the one shown now, and 60, which a phone may refresh at and list an
//! app none of (`EVERY_PHONE`).
//!
//! A cap at one of a phone's rates asks its display for that rate, by the window's preferred
//! refresh rate, which reaches a rate the phone lists no app; so 60 frames a second are shown at 60
//! rather than drawn against a refresh of 90, each second frame shown twice. A cap no rate is asks
//! for the lowest whole multiple of it there is, and none for no cap, the phone's own choice. A
//! desktop's display is the player's to set, and is asked nothing.
//!
//! Where the display refreshes at the cap and the game waits for it, the cap holds each frame for
//! a little less than its share, and the display paces the frames: a cap a hair slower than the
//! display, as two clocks are, would leave it a refresh with nothing new now and then.
//!
//! # The safe area
//!
//! The part of the screen nothing covers, as how far in from each edge it starts ([`SafeArea`]):
//! on an iPhone the notch or the camera's island, the rounded corners and the home bar are outside
//! it, and a game's window, which fills the whole screen, is drawn under them. winit says it on iOS
//! alone, as its window's inner rectangle within its outer one (winit 0.30.13,
//! `src/platform_impl/ios/window.rs:158-204`, the window's `safeAreaInsets`), read every frame, as
//! it changes when the phone is turned and winit says nothing of it. Everywhere else it is none.
//! A document's stylesheets read it as variables, in the document's own pixels as its reference
//! resolution scales them ([`SafeArea::in_interface`], `crate::ui::style`).

use std::time::Duration;

// The page's clock in a browser; see `crate::app`.
use bevy_platform::time::Instant;

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_window::{
    Monitor, MonitorSelection, OnMonitor, PresentMode, PrimaryMonitor, PrimaryWindow, Window,
    WindowMode,
};

use crate::{AbyssError, AbyssResult};

#[cfg(target_os = "android")]
mod android;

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
}

/// What [`DisplaySettings::mode`] says.
pub mod display_mode {
    /// In a window of its own size, framed.
    pub const WINDOWED: u32 = 0;
    /// Borderless across the screen it is on, the desktop's resolution kept: a Player's Borderless
    /// Fullscreen.
    pub const BORDERLESS: u32 = 1;
}

/// The most frames a second a cap asks for: a thousandth of a second a frame.
pub const MOST_FRAMES: u32 = 1000;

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

/// The refresh rates a display shows, and the one it shows now; see [`refresh_rates`].
#[derive(Clone, Debug, Default, PartialEq)]
pub struct RefreshRates {
    /// In hertz, highest first, each once.
    pub rates: Vec<f32>,
    /// In hertz; 0 where it is not known.
    pub now: f32,
}

/// How many frames a second are drawn: counted over half a second at a time, by the clock on the wall.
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
}

/// Counts the frames and caps them, in every world: one with no window has its frames all the same.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<FrameRate>();
    app.init_resource::<FrameCap>();
    app.init_resource::<SafeArea>();
    // After Bevy moves its clock on, and so after a paused game's step is started.
    app.add_systems(bevy_app::First, count_frames.after(bevy_time::TimeSystems));
    app.add_systems(bevy_app::Last, pace);
    #[cfg(target_os = "ios")]
    app.add_systems(bevy_app::First, measure_safe_area);
}

/// The safe area of the main window, from winit's window: on the main thread, as an exclusive system
/// runs, where Bevy keeps winit's windows (bevy_winit 0.20.1, `WINIT_WINDOWS`). Changed only where it
/// moved, so what reads it hears a change alone.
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

/// The safe area of the screen the game is shown on, as last measured; none where nothing covers
/// any of it, as on a desktop, and in a world with no window.
pub fn safe_area(world: &World) -> SafeArea {
    world.get_resource::<SafeArea>().copied().unwrap_or_default()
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

/// Shows the game as `settings` say from the next frame: the main window's mode and present mode,
/// where there is one, and the cap on the frames, in any world. What is so already is no change.
///
/// # Errors
///
/// [`AbyssError::InvalidDisplay`] for a mode there is none of, or a cap above [`MOST_FRAMES`].
pub fn apply(world: &mut World, settings: &DisplaySettings) -> AbyssResult<()> {
    if settings.mode > display_mode::BORDERLESS {
        return Err(AbyssError::InvalidDisplay(format!(
            "a window is shown windowed (0) or borderless (1), not {}",
            settings.mode
        )));
    }
    if settings.frame_cap > MOST_FRAMES {
        return Err(AbyssError::InvalidDisplay(format!(
            "frames are capped at {MOST_FRAMES} a second at most, not {}",
            settings.frame_cap
        )));
    }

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
        return Ok(());
    };
    let mode = if settings.mode == display_mode::BORDERLESS {
        WindowMode::BorderlessFullscreen(MonitorSelection::Current)
    } else {
        WindowMode::Windowed
    };
    if let Some(mut shown) = world.get_mut::<Window>(window)
        && shown.mode != mode
    {
        shown.mode = mode;
    }
    let present =
        if settings.vsync != 0 { PresentMode::AutoVsync } else { PresentMode::AutoNoVsync };
    present_as(world, window, present);
    Ok(())
}

/// How the game is shown now: the main window's mode and present mode, as asked of it where it is
/// being sized, and the cap; a world with no window windowed and waiting.
pub fn settings_of(world: &mut World) -> DisplaySettings {
    let frame_cap = world
        .get_resource::<FrameCap>()
        .and_then(|cap| cap.every)
        .map_or(0, |every| (1.0 / every.as_secs_f64()).round() as u32);
    let mut primary = world.query_filtered::<Entity, With<PrimaryWindow>>();
    let Some(window) = primary.iter(world).next() else {
        return DisplaySettings { mode: display_mode::WINDOWED, vsync: 1, frame_cap };
    };
    let Some(shown) = world.get::<Window>(window) else {
        return DisplaySettings { mode: display_mode::WINDOWED, vsync: 1, frame_cap };
    };
    let mode = match shown.mode {
        WindowMode::Windowed => display_mode::WINDOWED,
        _ => display_mode::BORDERLESS,
    };
    let present = presented(world, window).unwrap_or(shown.present_mode);
    let vsync = u32::from(matches!(
        present,
        PresentMode::AutoVsync | PresentMode::Fifo | PresentMode::FifoRelaxed
    ));
    DisplaySettings { mode, vsync, frame_cap }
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
    let mut windows = world.query_filtered::<&OnMonitor, With<PrimaryWindow>>();
    let on = windows.iter(world).next().map(|on| on.0);
    let mut primary = world.query_filtered::<Entity, (With<Monitor>, With<PrimaryMonitor>)>();
    let primary = primary.iter(world).next();
    let Some(monitor) = on.or(primary).and_then(|monitor| world.get::<Monitor>(monitor)) else {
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

    fn world_with_a_window() -> (World, Entity) {
        let mut world = World::new();
        let window = world.spawn((Window::default(), PrimaryWindow)).id();
        (world, window)
    }

    /// The safe area from winit's two rectangles, in logical pixels: an iPhone 16e on its side,
    /// 2532 by 1170 at 3, its notch's side and the other kept clear by 47 points and its home bar by
    /// 21; upright, its notch's 47 at the top and its home bar's 34 at the bottom; and in a scaled
    /// interface's pixels. A desktop's are the same rectangle, none; and a world that never measured
    /// says none.
    #[test]
    fn the_safe_area_is_how_far_in_the_part_nothing_covers_starts() {
        let sideways = SafeArea::between(((0, 0), (2532, 1170)), ((141, 0), (2250, 1107)), 3.0);
        assert_eq!(sideways, SafeArea { top: 0.0, right: 47.0, bottom: 21.0, left: 47.0 });

        let upright = SafeArea::between(((0, 0), (1170, 2532)), ((0, 141), (1170, 2289)), 3.0);
        assert_eq!(upright, SafeArea { top: 47.0, right: 0.0, bottom: 34.0, left: 0.0 });

        // In an interface laid out for 1080 pixels high, drawn on the 390 points of the phone on its
        // side, as many of its pixels as pad by those points.
        let drawn = sideways.in_interface(390.0 / 1080.0);
        assert!((drawn.left - 47.0 * 1080.0 / 390.0).abs() < 1e-3 && drawn.top == 0.0);
        assert_eq!(sideways.in_interface(0.0), sideways);

        let desktop =
            SafeArea::between(((200, 100), (2560, 1440)), ((200, 100), (2560, 1440)), 2.0);
        assert_eq!(desktop, SafeArea::default());
        assert_eq!(safe_area(&World::new()), SafeArea::default());
    }

    /// Told, the main window is shown as it says — borderless across the screen it is on, or framed;
    /// waiting for the display or not — and the frames capped; read back as told, and a cap of
    /// none taken off.
    #[test]
    fn the_main_window_is_shown_as_it_is_told() {
        let (mut world, window) = world_with_a_window();
        let told = DisplaySettings { mode: display_mode::BORDERLESS, vsync: 0, frame_cap: 60 };
        apply(&mut world, &told).unwrap();

        let shown = world.get::<Window>(window).unwrap();
        assert_eq!(shown.mode, WindowMode::BorderlessFullscreen(MonitorSelection::Current));
        assert_eq!(shown.present_mode, PresentMode::AutoNoVsync);
        assert_eq!(settings_of(&mut world), told);

        let back = DisplaySettings { mode: display_mode::WINDOWED, vsync: 1, frame_cap: 0 };
        apply(&mut world, &back).unwrap();
        let shown = world.get::<Window>(window).unwrap();
        assert_eq!(
            (shown.mode, shown.present_mode),
            (WindowMode::Windowed, PresentMode::AutoVsync)
        );
        assert_eq!(settings_of(&mut world), back);
    }

    /// What is so already is no change: a window told what it is is not marked changed, which would
    /// have Bevy apply it to the platform's window again.
    #[test]
    fn what_is_so_already_is_no_change() {
        let (mut world, window) = world_with_a_window();
        let same = DisplaySettings { mode: display_mode::WINDOWED, vsync: 1, frame_cap: 0 };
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
        for refused in [
            DisplaySettings { mode: 2, vsync: 1, frame_cap: 0 },
            DisplaySettings { mode: 0, vsync: 1, frame_cap: MOST_FRAMES + 1 },
        ] {
            assert!(matches!(apply(&mut world, &refused), Err(AbyssError::InvalidDisplay(_))));
        }
        assert_eq!(world.get::<Window>(window).unwrap().mode, WindowMode::Windowed);
        assert_eq!(settings_of(&mut world).frame_cap, 0);
    }

    /// With no window, the cap is kept all the same, and the window is read as framed and waiting.
    #[test]
    fn a_world_with_no_window_keeps_its_cap() {
        let mut world = World::new();
        let told = DisplaySettings { mode: display_mode::BORDERLESS, vsync: 0, frame_cap: 144 };
        apply(&mut world, &told).unwrap();
        assert_eq!(
            settings_of(&mut world),
            DisplaySettings { mode: display_mode::WINDOWED, vsync: 1, frame_cap: 144 }
        );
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
    /// it is on one: at the resolution it shows, highest first, each once; and none with no monitor.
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
            apply(world, &DisplaySettings { mode: display_mode::WINDOWED, vsync, frame_cap })
                .unwrap();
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

    /// While Windows sizes the window, which waits for nothing meanwhile, a present mode asked for is
    /// what it is given back after, and read back as asked.
    #[cfg(target_os = "windows")]
    #[test]
    fn a_present_mode_asked_for_while_sized_is_given_back_after() {
        let (mut world, window) = world_with_a_window();
        world
            .entity_mut(window)
            .insert(crate::window::moving::WaitedForTheDisplay(PresentMode::AutoVsync));
        world.get_mut::<Window>(window).unwrap().present_mode = PresentMode::AutoNoVsync;

        let told = DisplaySettings { mode: display_mode::WINDOWED, vsync: 0, frame_cap: 0 };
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
