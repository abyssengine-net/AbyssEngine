//! An element drawn translucent with everything under it, as CSS's `opacity` draws one: a
//! [`UiOpacity`], set by a stylesheet, the Inspector or code, and animated by a transition or
//! `@keyframes` like any number.
//!
//! Neither Bevy's UI nor bevy_flair has one (bevy_ui 0.19.1; bevy_flair_core 0.8.1,
//! `src/impls.rs:240-353`), so the engine draws it itself, as the render world receives what to
//! draw. What each element under one is faded by, the product of the opacities above it, is
//! computed once a frame after layout ([`Faded`]). Bevy gives its UI renderer each thing it draws
//! as a color and the entity it belongs to (bevy_ui_render 0.19.1, `src/lib.rs:327-374`,
//! `src/box_shadow.rs:186-204`, `src/ui_texture_slice_pipeline.rs:193-213`), and the engine
//! multiplies the alpha of each belonging to a faded element as Bevy extracted it: backgrounds,
//! images, borders and outlines, text with its shadows and decorations, box shadows and sliced
//! images. A gradient's colors are kept in a module Bevy does not make public (`src/lib.rs:11`),
//! so they are faded in the main world for the moment Bevy reads them and restored at once
//! ([`fade_gradients`], [`unfade_gradients`]): nothing but the gradients' extraction sees them
//! faded.
//!
//! A UI element drawn with a material running a game's shader is drawn as its shader says.
//!
//! An element at zero opacity is still there: it is laid out and clickable, as on the web. To
//! hide one, as when a panel closes, also set its `visibility` (see [`super::visibility`]).

use bevy_color::{Alpha, LinearRgba};
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::prelude::*;
use bevy_flair::core::ComponentProperties;
use bevy_reflect::{Reflect, std_traits::ReflectDefault};

/// How see-through an element is drawn, and everything under it: 1 as it is, 0 not at all. An
/// element under another with one is faded by both, multiplied. Its CSS name is `opacity`.
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct UiOpacity {
    /// From 0, not drawn at all, to 1, drawn as it is.
    pub opacity: f32,
}

impl Default for UiOpacity {
    fn default() -> Self {
        Self { opacity: 1.0 }
    }
}

/// What each element drawn see-through is faded by, of every element under a [`UiOpacity`] below
/// 1: its own and those above it, multiplied. Elements drawn as they are are not in it.
#[derive(Resource, Default, Debug)]
pub(crate) struct Faded(pub(crate) EntityHashMap<f32>);

/// Registers [`UiOpacity`] with bevy_flair, by its CSS name, and finds what is faded, once a
/// frame's styles are applied.
///
/// An element no rule gives an opacity is at 1, as on the web: flair's unset value for it is its
/// initial one, not none. Without that a keyframe that says only where it starts, `from { opacity:
/// 0 }`, had no end to reach and was dropped, and a rule that stops fading an element had nothing
/// to go back to over its transition (bevy_flair_style 0.8.1, `src/animations/keyframes.rs`,
/// `src/components/properties.rs`). So each element a sheet styles has one.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, PropertyRegistry, PropertyValue,
        RegisterComponentPropertiesExt,
    };

    app.register_type::<UiOpacity>();
    app.register_component_properties::<UiOpacity>();
    let name = PropertyCanonicalName::new(
        <UiOpacity as bevy_reflect::TypePath>::type_path(),
        PropertyPath::parse(".opacity"),
    );
    app.world_mut()
        .resource_mut::<PropertyRegistry>()
        .set_unset_value(name.clone(), PropertyValue::Initial);
    app.world().resource::<CssPropertyRegistry>().register_property("opacity", name);
    app.init_resource::<Faded>();
    // Last: once the frame's styles and layout are in, whatever runs after layout.
    app.add_systems(bevy_app::Last, find_faded);
}

/// Fades what Bevy has extracted of each faded element, as the render world is given it.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    use bevy_render::{ExtractSchedule, RenderApp};
    use bevy_ui_render::RenderUiSystems;

    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.init_resource::<HeldGradients>();
    render.add_systems(
        ExtractSchedule,
        (
            fade_extracted
                .after(RenderUiSystems::ExtractBoxShadows)
                .after(RenderUiSystems::ExtractTextureSlice)
                .after(RenderUiSystems::ExtractDebug),
            fade_gradients.before(RenderUiSystems::ExtractGradient),
            unfade_gradients.after(RenderUiSystems::ExtractGradient),
        ),
    );
}

/// Finds what each element under a [`UiOpacity`] below 1 is faded by: from each such element with
/// none above it, down its tree, each element's own multiplied in.
///
/// Bevy keeps what it extracted of an element until one of its components changes, and extracts it
/// again then (bevy_ui_render 0.20.1, `src/lib.rs:437-480`, `src/box_shadow.rs:226-235`). So each
/// element faded, and each faded no more, is marked changed by its `ComputedNode`, which each of
/// those extractions watches: extracted again as it is, to be faded again, or drawn as it is.
pub(crate) fn find_faded(
    mut faded: ResMut<Faded>,
    opacities: Query<(Entity, &UiOpacity)>,
    own: Query<&UiOpacity>,
    parents: Query<&ChildOf>,
    children: Query<&Children>,
    mut extracted: Query<&mut bevy_ui::ComputedNode>,
) {
    if faded.0.is_empty() && opacities.iter().all(|(_, opacity)| opacity.opacity >= 1.0) {
        return;
    }
    let before: Vec<Entity> = faded.0.keys().copied().collect();
    faded.0.clear();
    let below_one = |entity: Entity| own.get(entity).is_ok_and(|opacity| opacity.opacity < 1.0);
    for (top, opacity) in &opacities {
        if opacity.opacity >= 1.0 || parents.iter_ancestors(top).any(below_one) {
            continue;
        }
        let mut stack = vec![(top, 1.0f32)];
        while let Some((at, above)) = stack.pop() {
            let mine = own.get(at).map_or(1.0, |opacity| opacity.opacity.clamp(0.0, 1.0));
            let alpha = above * mine;
            faded.0.insert(at, alpha);
            if let Ok(under) = children.get(at) {
                stack.extend(under.iter().map(|child| (child, alpha)));
            }
        }
    }
    for entity in before.into_iter().chain(faded.0.keys().copied()) {
        if let Ok(mut node) = extracted.get_mut(entity) {
            node.set_changed();
        }
    }
}

/// A color faded by `alpha`.
fn fade(color: &mut LinearRgba, alpha: f32) {
    color.set_alpha(color.alpha() * alpha);
}

/// Multiplies the alpha of each thing Bevy has extracted to draw of a faded element.
pub(crate) fn fade_extracted(
    faded: bevy_render::Extract<Res<Faded>>,
    mut nodes: ResMut<bevy_ui_render::ExtractedUiNodes>,
    mut shadows: ResMut<bevy_ui_render::box_shadow::ExtractedBoxShadows>,
    mut slices: ResMut<bevy_ui_render::ui_texture_slice_pipeline::ExtractedUiTextureSlices>,
) {
    if !faded.0.is_empty() {
        fade_drawn(&faded.0, &mut nodes, &mut shadows, &mut slices);
    }
}

/// Multiplies the alpha of each thing extracted to draw of an element `faded` holds by what it
/// holds for it.
pub(crate) fn fade_drawn(
    faded: &EntityHashMap<f32>,
    nodes: &mut bevy_ui_render::ExtractedUiNodes,
    shadows: &mut bevy_ui_render::box_shadow::ExtractedBoxShadows,
    slices: &mut bevy_ui_render::ui_texture_slice_pipeline::ExtractedUiTextureSlices,
) {
    let of = |entity: &bevy_render::sync_world::MainEntity| faded.get(&entity.id()).copied();
    for (main, (_, extracted)) in &mut nodes.uinodes {
        let Some(alpha) = of(main) else {
            continue;
        };
        for node in extracted.values_mut() {
            match &mut node.item {
                bevy_ui_render::ExtractedUiItem::Node { color, .. } => fade(color, alpha),
                bevy_ui_render::ExtractedUiItem::Glyphs { glyphs } => {
                    for glyph in glyphs {
                        fade(&mut glyph.color, alpha);
                    }
                }
            }
        }
    }
    for (main, (_, extracted)) in &mut shadows.box_shadows {
        if let Some(alpha) = of(main) {
            for shadow in extracted.values_mut() {
                fade(&mut shadow.color, alpha);
            }
        }
    }
    for (main, (_, extracted)) in &mut slices.slices {
        if let Some(alpha) = of(main) {
            for slice in extracted.values_mut() {
                fade(&mut slice.color, alpha);
            }
        }
    }
}

/// An element's gradients as they were before they were faded, to be given back.
type Kept = (Entity, Option<bevy_ui::BackgroundGradient>, Option<bevy_ui::BorderGradient>);

/// The gradients faded in the main world for Bevy to extract, as they were, to be given back.
#[derive(Resource, Default)]
pub(crate) struct HeldGradients(Vec<Kept>);

/// Fades the gradients of each faded element in the main world, keeping them as they were, for
/// Bevy's extraction of gradients, which runs next.
pub(crate) fn fade_gradients(
    mut main: ResMut<bevy_render::MainWorld>,
    mut held: ResMut<HeldGradients>,
) {
    held.0 = fade_gradients_of(&mut main);
}

/// Gives each gradient faded for Bevy's extraction back as it was.
pub(crate) fn unfade_gradients(
    mut main: ResMut<bevy_render::MainWorld>,
    mut held: ResMut<HeldGradients>,
) {
    give_gradients_back(&mut main, held.0.drain(..));
}

/// Fades the gradients of each element `world`'s [`Faded`] holds, unseen by change detection, and
/// says what each was.
pub(crate) fn fade_gradients_of(world: &mut World) -> Vec<Kept> {
    let mut held = Vec::new();
    let Some(faded) = world.get_resource::<Faded>() else {
        return held;
    };
    let faded: Vec<(Entity, f32)> =
        faded.0.iter().map(|(entity, alpha)| (*entity, *alpha)).collect();
    for (entity, alpha) in faded {
        let Ok(mut element) = world.get_entity_mut(entity) else {
            continue;
        };
        let background = element.get_mut::<bevy_ui::BackgroundGradient>().map(|mut gradient| {
            let kept = gradient.clone();
            fade_stops(&mut gradient.bypass_change_detection().0, alpha);
            kept
        });
        let border = element.get_mut::<bevy_ui::BorderGradient>().map(|mut gradient| {
            let kept = gradient.clone();
            fade_stops(&mut gradient.bypass_change_detection().0, alpha);
            kept
        });
        if background.is_some() || border.is_some() {
            held.push((entity, background, border));
        }
    }
    held
}

/// Gives each gradient `held` kept back as it was, unseen by change detection.
pub(crate) fn give_gradients_back(world: &mut World, held: impl IntoIterator<Item = Kept>) {
    for (entity, background, border) in held {
        let Ok(mut element) = world.get_entity_mut(entity) else {
            continue;
        };
        if let (Some(kept), Some(mut gradient)) =
            (background, element.get_mut::<bevy_ui::BackgroundGradient>())
        {
            *gradient.bypass_change_detection() = kept;
        }
        if let (Some(kept), Some(mut gradient)) =
            (border, element.get_mut::<bevy_ui::BorderGradient>())
        {
            *gradient.bypass_change_detection() = kept;
        }
    }
}

/// Each color stop of `gradients` faded by `alpha`.
pub(crate) fn fade_stops(gradients: &mut [bevy_ui::Gradient], alpha: f32) {
    let faded = |color: &mut bevy_color::Color| color.set_alpha(color.alpha() * alpha);
    for gradient in gradients {
        match gradient {
            bevy_ui::Gradient::Linear(linear) => {
                linear.stops.iter_mut().for_each(|stop| faded(&mut stop.color));
            }
            bevy_ui::Gradient::Radial(radial) => {
                radial.stops.iter_mut().for_each(|stop| faded(&mut stop.color));
            }
            bevy_ui::Gradient::Conic(conic) => {
                conic.stops.iter_mut().for_each(|stop| faded(&mut stop.color));
            }
        }
    }
}

#[cfg(test)]
mod tests;
