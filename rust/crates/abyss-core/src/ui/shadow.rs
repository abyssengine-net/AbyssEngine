//! A box shadow with no blur drawn with a smooth edge, as an element's own edge is drawn.
//!
//! Bevy smooths an element's background and border over about a pixel (bevy_ui_render 0.20.1,
//! `src/ui.wesl:185-189`), but draws a shadow with no blur as a step (`src/box_shadow.wesl:98`, its
//! blur at least a hundredth of a pixel), so a hard shadow - a button's pressed edge,
//! `box-shadow: 0px 10px 0px` - had stairs round its corners. The camera's anti-aliasing reaches no
//! UI, which is drawn over it. So a shadow Bevy has extracted with less blur than [`EDGE`] is drawn
//! with that much, the quad it is drawn on grown to hold it.

use bevy_ecs::prelude::*;
use bevy_math::Vec2;
use bevy_ui_render::box_shadow::ExtractedBoxShadows;

/// The blur, in the screen's pixels, a shadow's edge is smoothed over at least: what makes its
/// edge as soft as an element's own.
pub(crate) const EDGE: f32 = 0.45;

/// Smooths the edge of each hard shadow, as the render world is given it.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    use bevy_render::{ExtractSchedule, RenderApp};
    use bevy_ui_render::RenderUiSystems;

    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.add_systems(ExtractSchedule, smooth_extracted.after(RenderUiSystems::ExtractBoxShadows));
}

fn smooth_extracted(mut shadows: ResMut<ExtractedBoxShadows>) {
    smooth(&mut shadows);
}

/// Gives each shadow with less blur than [`EDGE`] that much, and the room round it Bevy gives a
/// shadow's blur: three times it each side (bevy_ui_render 0.20.1, `src/box_shadow.rs:364`).
///
/// Bevy keeps a shadow it extracted until its element changes (bevy_ui_render 0.20.1,
/// `src/box_shadow.rs:201-208`), so a shadow is met again frames after: one smoothed has its blur
/// at [`EDGE`] already, and is left as it is.
pub(crate) fn smooth(shadows: &mut ExtractedBoxShadows) {
    for shadow in shadows.box_shadows.values_mut().flat_map(|(_, extracted)| extracted.values_mut())
    {
        if shadow.blur_radius < EDGE {
            shadow.bounds += Vec2::splat(6.0 * (EDGE - shadow.blur_radius));
            shadow.blur_radius = EDGE;
        }
    }
}

#[cfg(test)]
mod tests;
