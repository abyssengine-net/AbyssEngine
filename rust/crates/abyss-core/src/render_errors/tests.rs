use super::*;
use bevy_ecs::message::Messages;
use bevy_ecs::system::RunSystemOnce;
use bevy_render::error_handler::{ErrorType, WgpuErrorSource};
use wgpu_core::present::ConfigureSurfaceError;

/// What wgpu hands the handler for a call it refused: the call's name around what it found
/// (wgpu 30.0.2, `src/backend/wgpu_core.rs:280-284`).
fn refused(
    fn_ident: &'static str,
    found: impl core::error::Error + Send + Sync + 'static,
) -> RenderError {
    RenderError {
        ty: ErrorType::Validation,
        description: "Validation Error".to_owned(),
        source: Some(WgpuErrorSource::new(Box::new(wgpu_core::error::ContextError {
            fn_ident,
            source: Box::new(found),
            label: String::new(),
        }))),
    }
}

/// A surface the platform would not configure, as DX12 refuses `ResizeBuffers` on the Microsoft
/// Basic Render Driver.
fn unconfigured() -> RenderError {
    refused("Surface::configure", ConfigureSurfaceError::InvalidSurface)
}

/// A main world that takes the message to quit, and a render world.
fn worlds() -> (World, World) {
    let mut main = World::new();
    main.init_resource::<Messages<AppExit>>();
    (main, World::new())
}

fn quits(main: &World) -> bool {
    !main.resource::<Messages<AppExit>>().is_empty()
}

#[test]
fn a_surface_the_platform_would_not_configure_is_made_again() {
    let (mut main, mut render) = worlds();
    let policy = answer(&unconfigured(), &mut main, &mut render);

    assert!(matches!(policy, RenderErrorPolicy::Ignore));
    assert!(!quits(&main));
    assert_eq!(render.resource::<SurfacesRemade>(), &SurfacesRemade(1));
}

#[test]
fn a_surface_refused_again_and_again_with_no_frame_shown_quits() {
    let (mut main, mut render) = worlds();
    for _ in 0..SURFACES_REMADE_AT_MOST {
        assert!(matches!(
            answer(&unconfigured(), &mut main, &mut render),
            RenderErrorPolicy::Ignore
        ));
    }

    let policy = answer(&unconfigured(), &mut main, &mut render);
    assert!(matches!(policy, RenderErrorPolicy::StopRendering));
    assert!(quits(&main));
}

#[test]
fn a_refusal_in_a_game_s_loop_ends_it_through_the_game_s_next_frame() {
    // Nothing quits at once: the game's next frame is told, so it quits in it while its world is
    // there; asked again as the renderer stays stopped, it says nothing more.
    let (mut main, mut render) = worlds();
    main.init_resource::<crate::app::HostedLoop>();
    let refusal = RenderError {
        ty: ErrorType::Validation,
        description: "Validation Error".to_owned(),
        source: None,
    };

    for _ in 0..2 {
        let policy = answer(&refusal, &mut main, &mut render);
        assert!(matches!(policy, RenderErrorPolicy::StopRendering));
    }
    assert!(!quits(&main));
    assert_eq!(
        main.get_resource::<crate::app::Ending>(),
        Some(&crate::app::Ending(AppExit::error()))
    );
}

#[test]
fn a_refusal_a_new_surface_cannot_mend_quits_at_once() {
    // A window with no area is refused whatever its surface; and an error that is not a
    // configuration's is the renderer used wrongly.
    for error in [
        refused("Surface::configure", ConfigureSurfaceError::ZeroArea),
        RenderError {
            ty: ErrorType::Validation,
            description: "Validation Error".to_owned(),
            source: None,
        },
    ] {
        let (mut main, mut render) = worlds();
        let policy = answer(&error, &mut main, &mut render);

        assert!(matches!(policy, RenderErrorPolicy::StopRendering));
        assert!(quits(&main));
    }
}

#[test]
fn the_count_waits_for_every_window_to_show_a_frame() {
    // A window with nothing to show this frame, as one whose surface was refused, keeps the count.
    let mut render = World::new();
    render.insert_resource(SurfacesRemade(2));
    render.spawn(ExtractedWindow {
        physical_width: 64,
        physical_height: 64,
        present_mode: bevy_window::PresentMode::AutoVsync,
        desired_maximum_frame_latency: None,
        swap_chain_texture_view: None,
        swap_chain_texture: None,
        swap_chain_texture_format: None,
        swap_chain_texture_view_format: None,
        size_changed: false,
        present_mode_changed: false,
        alpha_mode: bevy_window::CompositeAlphaMode::Auto,
        needs_initial_present: false,
    });
    render.run_system_once(count_shown).unwrap();

    assert_eq!(render.resource::<SurfacesRemade>(), &SurfacesRemade(2));
}
