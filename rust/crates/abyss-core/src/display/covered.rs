//! The game's view covered on iOS: nothing drawn while a view controller is presented over it full
//! screen - an ad, say - which has UIKit take the view out of its window, and the game going on
//! meanwhile.
//!
//! The game had no frames while covered: winit has UIKit redraw the game's view
//! (`setNeedsDisplay`), which UIKit does only for a view in a window, and Bevy runs a frame only once
//! a view is redrawn, waiting after it (bevy_winit 0.20.1, `src/state.rs`,
//! `ran_update_since_last_redraw`, `ControlFlow::Wait`, as it cannot tell whether a window is shown
//! on iOS). So its flows, what it awaited and Swift's answers all stopped until the ad was closed
//! (an iPhone 14 with a test interstitial, both threads idle). The engine's winit redraws a view
//! out of its window itself (`rust/patches/README.md`), and while the view is covered the frames
//! are woken by time: Bevy's `WinitSettings` reactive at 60 a second whether the window has focus
//! or not, the game's own settings put back once it is shown.
//!
//! Nothing is drawn meanwhile: a Metal layer out of its window is not shown, so it gives back none
//! of the drawables it presented, and wgpu asks it for the next one with no timeout (wgpu-hal
//! 30.0.2, `src/metal/surface.rs:335`, `setAllowsNextDrawableTimeout(false)`): `prepare_windows`
//! (bevy_render 0.20.1, `src/view/window/mod.rs:315`) would wait on it, the render thread with it,
//! and the next frame on the render thread. wgpu skips a window macOS says is covered (the same
//! file, `acquire_texture`, gfx-rs/wgpu#8309), and nothing of the kind on iOS. So the engine skips
//! it: while the view is covered, each window's surface is set aside for `prepare_windows`, which
//! passes over a window with none (`src/view/window/mod.rs:276`), and given back once it has run.
//! The window has no texture that frame, and its cameras draw nothing, as for a window wgpu says is
//! occluded (`src/view/window/mod.rs:343`). Set aside after `create_surfaces`, which would make a
//! window with no surface a new one.
//!
//! Covered from the moment the view controller is presented (the engine's winit,
//! `WindowExtIOS::is_view_shown`), before the view leaves its window as it ends sliding in, so no
//! frame the renderer has begun - it draws a frame behind the game - asks for a drawable the view
//! no longer shows.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};

use bevy_app::App;
use bevy_ecs::prelude::*;
use bevy_render::view::window::{ExtractedWindow, SurfaceData, create_surfaces, prepare_windows};
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_winit::{UpdateMode, WinitSettings};

/// How often the game's frames are woken while its view is covered: as often as a phone's screen
/// shows them, which none are.
const COVERED_FRAME: std::time::Duration = std::time::Duration::from_nanos(1_000_000_000 / 60);

/// Whether the game's view is out of its window: said by the game's world once a frame, and read
/// by the renderer's on its own thread, one flag in both.
#[derive(Resource, Clone, Default)]
pub(crate) struct Covered(Arc<AtomicBool>);

impl Covered {
    /// Says whether the view is covered; whether that changed. Said only on iOS, the one place a
    /// view is taken out of its window.
    #[cfg_attr(not(target_os = "ios"), allow(dead_code))]
    pub(crate) fn set(&self, covered: bool) -> bool {
        self.0.swap(covered, Ordering::Relaxed) != covered
    }

    /// Whether the view is covered, as last said.
    pub(crate) fn is(&self) -> bool {
        self.0.load(Ordering::Relaxed)
    }
}

/// The windows' surfaces set aside while the view is covered, each by its window, until
/// `prepare_windows` has run.
#[derive(Resource)]
struct SetAside<T: Component>(Vec<(Entity, T)>);

impl<T: Component> Default for SetAside<T> {
    fn default() -> Self {
        Self(Vec::new())
    }
}

/// Says each frame whether the game's view is in its window, where there is one to be out of.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<Covered>();
    // At the end of the frame, closest to the renderer's reading of it as the frame is handed over.
    #[cfg(target_os = "ios")]
    app.add_systems(bevy_app::Last, measure);
}

/// Has the renderer skip asking for the window's next texture while its view is covered.
pub(crate) fn install_rendering(app: &mut App) {
    let covered = app.world_mut().get_resource_or_init::<Covered>().clone();
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.insert_resource(covered);
        render_app.init_resource::<SetAside<SurfaceData>>();
        render_app.add_systems(
            Render,
            (
                set_aside::<SurfaceData>
                    .after(create_surfaces)
                    .before(prepare_windows)
                    .in_set(RenderSystems::PrepareViews),
                give_back::<SurfaceData>.after(prepare_windows).in_set(RenderSystems::PrepareViews),
            ),
        );
    }
}

/// While the view is covered, sets each window's `T` aside: its surface, for the renderer.
fn set_aside<T: Component>(world: &mut World) {
    if !world.resource::<Covered>().is() {
        return;
    }
    let windows: Vec<Entity> =
        world.query_filtered::<Entity, (With<ExtractedWindow>, With<T>)>().iter(world).collect();
    for window in windows {
        if let Some(taken) = world.entity_mut(window).take::<T>() {
            world.resource_mut::<SetAside<T>>().0.push((window, taken));
        }
    }
}

/// Gives back what [`set_aside`] took, to each window still there.
fn give_back<T: Component>(world: &mut World) {
    let aside = std::mem::take(&mut world.resource_mut::<SetAside<T>>().0);
    for (window, taken) in aside {
        if let Ok(mut entity) = world.get_entity_mut(window) {
            entity.insert(taken);
        }
    }
}

/// Has the game's frames woken by time while its view is `covered`, keeping its own settings in
/// `kept` meanwhile, and gives them back once it is shown.
#[cfg_attr(not(target_os = "ios"), allow(dead_code))]
fn keep_going(world: &mut World, covered: bool, kept: &mut Option<WinitSettings>) {
    let Some(mut settings) = world.get_resource_mut::<WinitSettings>() else {
        return;
    };
    if covered {
        if kept.is_none() {
            *kept = Some(settings.clone());
        }
        settings.focused_mode = UpdateMode::reactive(COVERED_FRAME);
        settings.unfocused_mode = UpdateMode::reactive(COVERED_FRAME);
    } else if let Some(own) = kept.take() {
        *settings = own;
    }
}

/// Says whether the game's view is shown, from winit's window: on the main thread, as an exclusive
/// system runs, where Bevy keeps winit's windows (bevy_winit 0.20.1, `WINIT_WINDOWS`).
#[cfg(target_os = "ios")]
fn measure(world: &mut World, mut kept: Local<Option<WinitSettings>>) {
    use bevy_window::PrimaryWindow;
    use winit::platform::ios::WindowExtIOS;

    let Some(primary) = world
        .try_query_filtered::<Entity, With<PrimaryWindow>>()
        .and_then(|mut windows| windows.iter(world).next())
    else {
        return;
    };
    let Some(shown) = bevy_winit::WINIT_WINDOWS
        .with_borrow(|windows| windows.get_window(primary).map(|window| window.is_view_shown()))
    else {
        return;
    };
    if world.resource::<Covered>().set(!shown) {
        keep_going(world, !shown, &mut kept);
        if shown {
            bevy_log::info!("the game's view is shown again: drawn again");
        } else {
            bevy_log::info!(
                "the game's view is covered by a view controller presented full screen: not drawn until it is shown again, the game going on"
            );
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A window's surface, as far as setting it aside goes.
    #[derive(Component, Debug, PartialEq)]
    struct Surface(u32);

    fn window(world: &mut World, surface: u32) -> Entity {
        world
            .spawn((
                ExtractedWindow {
                    physical_width: 1,
                    physical_height: 1,
                    present_mode: Default::default(),
                    desired_maximum_frame_latency: None,
                    swap_chain_texture_view: None,
                    swap_chain_texture: None,
                    swap_chain_texture_format: None,
                    swap_chain_texture_view_format: None,
                    size_changed: false,
                    present_mode_changed: false,
                    alpha_mode: Default::default(),
                    needs_initial_present: false,
                },
                Surface(surface),
            ))
            .id()
    }

    /// While the view is covered, each window's surface is set aside, so nothing asks it for a
    /// texture, and given back after, the same one; while it is not, nothing is touched. A window
    /// gone meanwhile is given nothing.
    #[test]
    fn a_covered_windows_surface_is_set_aside_and_given_back() {
        let mut world = World::new();
        let covered = Covered::default();
        world.insert_resource(covered.clone());
        world.init_resource::<SetAside<Surface>>();
        let first = window(&mut world, 1);
        let second = window(&mut world, 2);
        let other = world.spawn(Surface(3)).id();

        set_aside::<Surface>(&mut world);
        assert_eq!(world.get::<Surface>(first), Some(&Surface(1)));

        assert!(covered.set(true));
        assert!(!covered.set(true));
        set_aside::<Surface>(&mut world);
        assert_eq!((world.get::<Surface>(first), world.get::<Surface>(second)), (None, None));
        assert_eq!(world.get::<Surface>(other), Some(&Surface(3)));

        world.despawn(second);
        give_back::<Surface>(&mut world);
        assert_eq!(world.get::<Surface>(first), Some(&Surface(1)));
        assert!(world.resource::<SetAside<Surface>>().0.is_empty());

        assert!(covered.set(false));
        set_aside::<Surface>(&mut world);
        assert_eq!(world.get::<Surface>(first), Some(&Surface(1)));
    }

    /// While the view is covered, the game's frames are woken by time, whether its window has focus
    /// or not; once it is shown, the game's own settings are back, the same as before however often
    /// it was said to be covered.
    #[test]
    fn a_covered_games_frames_are_woken_by_time_until_it_is_shown() {
        let mut world = World::new();
        let own = WinitSettings {
            focused_mode: UpdateMode::Continuous,
            unfocused_mode: UpdateMode::reactive_low_power(std::time::Duration::from_secs(60)),
        };
        world.insert_resource(own.clone());
        let mut kept = None;

        keep_going(&mut world, true, &mut kept);
        keep_going(&mut world, true, &mut kept);
        let covered = world.resource::<WinitSettings>();
        assert_eq!(
            (covered.focused_mode, covered.unfocused_mode),
            (UpdateMode::reactive(COVERED_FRAME), UpdateMode::reactive(COVERED_FRAME))
        );

        keep_going(&mut world, false, &mut kept);
        let shown = world.resource::<WinitSettings>();
        assert_eq!(
            (shown.focused_mode, shown.unfocused_mode),
            (own.focused_mode, own.unfocused_mode)
        );
        assert!(kept.is_none());
    }
}
