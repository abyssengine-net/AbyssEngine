//! What the engine does with a frame wgpu refused: a window's surface the platform would not
//! configure is made again, and anything else is said in the log and ends the game.
//!
//! Bevy's own handler quits at any error, as an error wgpu reports is the renderer used wrongly and
//! going on would meet it again at every frame (bevy_render 0.20.1, `src/error_handler.rs:69-82`);
//! that is kept. It says only the error's kind - "Quitting the application due to Validation
//! RenderError" (`:79`) - and the line it logs as the error is caught is wgpu's `Display`, the
//! words "Validation Error" (`:139`): the description that says which texture and which pass is in
//! the error handed to the handler, and nowhere else, so the log here says it. And it ends the app
//! at once, where the engine ends the loop through the game's next frame ([`crate::app::end`]), so
//! the game quits in it as it would itself, its settings saved while its world is there.
//!
//! A surface wgpu could not configure is not the renderer used wrongly. wgpu-core 30.0.2 calls it
//! `InvalidSurface` wherever the platform said the surface was lost, out of date, hidden, late or
//! refused (`src/device/resource.rs:5387-5396`); DX12 on the Microsoft Basic Render Driver, as in a
//! virtual machine, refuses `ResizeBuffers` as a window changes (wgpu-hal 30.0.2,
//! `src/dx12/mod.rs:1503-1519`). The surface is left unconfigured, and what wgpu says of a lost one
//! is to make it again (wgpu 30.0.2, `src/api/surface_texture.rs:67-73`). Bevy makes a surface for
//! each window that has none and configures it (bevy_render 0.20.1,
//! `src/view/window/mod.rs:368-449`), so the windows' are taken away and the next frame has new
//! ones. One the platform goes on refusing, with no frame shown between, is the window's for good,
//! and the game quits as for anything else.

use bevy_app::{App, AppExit};
use bevy_ecs::prelude::{Entity, IntoScheduleConfigs, Query, ResMut, Resource, With, World};
use bevy_render::error_handler::{RenderError, RenderErrorHandler, RenderErrorPolicy};
use bevy_render::view::window::{ExtractedWindow, SurfaceData, prepare_windows};
use bevy_render::{Render, RenderApp, RenderSystems};

/// How many times the windows' surfaces are made again with no frame shown between, before the
/// platform's refusal is taken as the window's for good.
pub const SURFACES_REMADE_AT_MOST: u32 = 3;

/// The times the windows' surfaces were made again since every window last had a frame to show,
/// in the render world.
#[derive(Resource, Default, Debug, PartialEq, Eq)]
pub struct SurfacesRemade(pub u32);

/// Answers a frame wgpu refuses as the module says, in place of Bevy's own handler, and counts the
/// frames the windows show. Called after `RenderPlugin` is added, as that inserts Bevy's.
pub fn install(app: &mut App) {
    app.insert_resource(RenderErrorHandler(answer));
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.init_resource::<SurfacesRemade>().add_systems(
            Render,
            count_shown.in_set(RenderSystems::PrepareViews).after(prepare_windows),
        );
    }
}

/// Makes the windows' surfaces again where the platform would not configure one, at most
/// [`SURFACES_REMADE_AT_MOST`] times with no frame shown between; anything else is logged with
/// what wgpu said, and ends the loop ([`crate::app::end`]). Bevy calls it during the next frame's
/// extract, with the main world and then the render world.
pub fn answer(
    error: &RenderError,
    main_world: &mut World,
    render_world: &mut World,
) -> RenderErrorPolicy {
    // Bevy asks again at every frame the renderer stays stopped (bevy_render 0.20.1,
    // `src/error_handler.rs:58-60` and `:205-209`), and the loop is already ending.
    if crate::app::ending(main_world) {
        return RenderErrorPolicy::StopRendering;
    }

    let said = described(error);
    if surface_unconfigured(error) {
        let mut remade = render_world.get_resource_or_init::<SurfacesRemade>();
        if remade.0 < SURFACES_REMADE_AT_MOST {
            remade.0 += 1;
            bevy_log::warn!(
                "a window's surface could not be configured, so it is made again: {said}"
            );

            // The error does not say whose it was: every window's is made again, a frame without
            // drawing for the rest.
            let windows: Vec<Entity> = render_world
                .query_filtered::<Entity, With<SurfaceData>>()
                .iter(render_world)
                .collect();
            for window in windows {
                render_world.entity_mut(window).remove::<SurfaceData>();
            }
            return RenderErrorPolicy::Ignore;
        }
    }

    bevy_log::error!(
        "the renderer refused a frame ({:?}), so the application stops: {said}",
        error.ty
    );
    crate::app::end(main_world, AppExit::error());
    RenderErrorPolicy::StopRendering
}

/// The error's description and the chain of sources under it, which is what wgpu found: the
/// description alone is often the kind again.
fn described(error: &RenderError) -> String {
    let mut said = error.description.trim().to_owned();
    let mut cause: Option<&(dyn core::error::Error + 'static)> =
        error.source.as_ref().map(|source| &***source as &(dyn core::error::Error + 'static));

    while let Some(found) = cause {
        said.push_str(": ");
        said.push_str(found.to_string().trim());
        cause = found.source();
    }
    said
}

/// Whether wgpu refused a surface's configuration as the platform's: what wgpu's backend wraps
/// every error of a call in (wgpu 30.0.2, `src/backend/wgpu_core.rs:280-284`), around
/// `ConfigureSurfaceError::InvalidSurface`, which only configuring a surface returns.
#[cfg(not(target_arch = "wasm32"))]
fn surface_unconfigured(error: &RenderError) -> bool {
    use wgpu_core::present::ConfigureSurfaceError;

    let Some(source) = error.source.as_ref() else {
        return false;
    };
    let source: &(dyn core::error::Error + 'static) = &***source;
    source
        .downcast_ref::<wgpu_core::error::ContextError>()
        .and_then(|context| context.source.downcast_ref::<ConfigureSurfaceError>())
        .is_some_and(|refused| matches!(refused, ConfigureSurfaceError::InvalidSurface))
}

/// A page's canvas is the browser's to keep, and nothing is made again there.
#[cfg(target_arch = "wasm32")]
fn surface_unconfigured(_: &RenderError) -> bool {
    false
}

/// Starts the count again once every window has a frame to show: the surfaces made again took.
fn count_shown(windows: Query<&ExtractedWindow>, mut remade: ResMut<SurfacesRemade>) {
    if remade.0 > 0
        && !windows.is_empty()
        && windows.iter().all(|window| window.swap_chain_texture.is_some())
    {
        remade.0 = 0;
    }
}

#[cfg(all(test, not(target_arch = "wasm32")))]
mod tests;
