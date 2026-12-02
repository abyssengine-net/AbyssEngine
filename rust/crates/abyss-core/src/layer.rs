//! The project's 32 layers: the one an entity is on, and the ones a camera draws.
//!
//! # A layer, and a camera's mask of them
//!
//! An entity is on one of a project's 32 layers ([`EntityLayer`]), Default unless set otherwise,
//! which Project Settings' Layers page names; a camera draws the layers in its [`CullingMask`],
//! all of them unless set otherwise. What a layer means beyond that (which collide in Physics 2D,
//! which a ray hits) is up to what reads it.
//!
//! # Drawn by Bevy's render layers, past the engine's own
//!
//! Each maps to Bevy's `RenderLayers`, which the engine computes every frame one changes, and for
//! anything that has none yet (what a scene loaded in the background brought, once shown):
//! Default is Bevy's layer 0, where an entity without layers is; layer `n` of the others is Bevy's
//! `FIRST_RENDER_LAYER + n`, clear of the layers the engine draws its own things on (2 to 6, and
//! 16 up for the editor's windows; `crate::paint`, `crate::preview`, `crate::scene_grid`,
//! `crate::ui`). So a scene saves its entities' layers and its cameras' masks, and leaves the
//! render layers out ([`crate::computed`]).
//!
//! What sees every layer: the engine's camera (the editor's Scene panel, which picks, outlines and
//! moves what it draws), the engine's light, and every game light without render layers of its
//! own: Bevy lights only what a light's layers share with the camera's (bevy_pbr 0.20.1,
//! `src/render/light.rs:1763-1776`), and a camera not drawing Default would otherwise be dark.

use bevy_app::{App, PostUpdate};
use bevy_camera::Camera;
use bevy_camera::visibility::{RenderLayers, VisibilitySystems};
use bevy_ecs::prelude::*;
use bevy_light::{DirectionalLight, PointLight, SpotLight};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::engine::EngineOwned;
use crate::hint::LayerMaskRef;

/// How many layers a project has.
pub const LAYERS: u8 = 32;

/// The layer an entity is on unless it says otherwise.
pub const DEFAULT: u8 = 0;

/// Every layer, as a camera's mask.
pub const EVERYTHING: u32 = u32::MAX;

/// Where Bevy's render layers for the project's layers start: layer `n`, past Default, is Bevy's
/// `FIRST_RENDER_LAYER + n`; see [`crate::render_layers::FIRST_PROJECT`].
pub const FIRST_RENDER_LAYER: usize = crate::render_layers::FIRST_PROJECT;

/// The layer an entity is on, of the project's 32: Default, zero, unless it says otherwise.
#[derive(Component, Reflect, Default, Clone, Copy, PartialEq, Eq, Debug)]
#[reflect(Component, Default, PartialEq)]
pub struct EntityLayer {
    /// Which layer, from 0, Default, to 31.
    pub layer: u8,
}

/// The layers a camera draws, a bit each: every one unless it says otherwise.
#[derive(Component, Reflect, Clone, Copy, PartialEq, Eq, Debug)]
#[reflect(Component, Default, PartialEq)]
pub struct CullingMask {
    /// A bit for each layer it draws: bit 0 Default, bit 31 the last.
    #[reflect(@LayerMaskRef)]
    pub mask: u32,
}

impl Default for CullingMask {
    fn default() -> Self {
        Self { mask: EVERYTHING }
    }
}

/// Bevy's render layer the project's layer `layer` is drawn on.
#[must_use]
pub fn render_layer(layer: u8) -> usize {
    if layer == DEFAULT { 0 } else { FIRST_RENDER_LAYER + usize::from(layer % LAYERS) }
}

/// Bevy's render layers for an entity on `layer`.
#[must_use]
pub fn render_layers_of(layer: u8) -> RenderLayers {
    // Not `RenderLayers::layer`, which as a `const fn` takes only the first 64.
    RenderLayers::from_layers(&[render_layer(layer)])
}

/// Bevy's render layers for a camera drawing `mask`: none of them for no layer at all.
#[must_use]
pub fn render_layers_of_mask(mask: u32) -> RenderLayers {
    let layers: Vec<usize> =
        (0..LAYERS).filter(|layer| mask & (1 << layer) != 0).map(render_layer).collect();
    RenderLayers::from_layers(&layers)
}

/// Bevy's render layers for every one of the project's layers: what the engine's camera and a
/// light see.
#[must_use]
pub fn every_layer() -> RenderLayers {
    render_layers_of_mask(EVERYTHING)
}

/// What the entities of a layer, and the lights and cameras, are drawn with, worked out from their
/// layers and masks where those changed, or where they have no render layers yet: an entity's own
/// render layers its layer's, taken away when it is on none; a camera's, its mask's; a light's that
/// has none, every layer's. The engine's own are left as the engine made them.
///
/// Not by a change alone: what a scene brings while it loads is left out of every query until it is
/// shown ([`crate::scene::Loading`]), and the frames that pass meanwhile leave its layers' and
/// masks' changes behind them.
#[allow(clippy::type_complexity)]
fn follow_layers(
    mut commands: Commands,
    placed: Query<
        (Entity, &EntityLayer),
        (
            Or<(Changed<EntityLayer>, Without<RenderLayers>)>,
            Without<Camera>,
            Without<DirectionalLight>,
            Without<PointLight>,
            Without<SpotLight>,
            Without<EngineOwned>,
        ),
    >,
    mut taken: RemovedComponents<EntityLayer>,
    bare: Query<
        (),
        (
            Without<EntityLayer>,
            Without<Camera>,
            Without<DirectionalLight>,
            Without<PointLight>,
            Without<SpotLight>,
            Without<EngineOwned>,
        ),
    >,
    cameras: Query<
        (Entity, &CullingMask),
        (Or<(Changed<CullingMask>, Without<RenderLayers>)>, Without<EngineOwned>),
    >,
    lights: Query<
        Entity,
        (
            Or<(With<DirectionalLight>, With<PointLight>, With<SpotLight>)>,
            Without<RenderLayers>,
            Without<EngineOwned>,
        ),
    >,
) {
    for (entity, layer) in &placed {
        commands.entity(entity).insert(render_layers_of(layer.layer));
    }
    for entity in taken.read() {
        if bare.contains(entity) {
            commands.entity(entity).try_remove::<RenderLayers>();
        }
    }
    for (entity, culling) in &cameras {
        commands.entity(entity).insert(render_layers_of_mask(culling.mask));
    }
    for entity in &lights {
        commands.entity(entity).insert(every_layer());
    }
}

/// Gives a world its layers: the components, every camera a mask of them - every layer, unless it
/// says otherwise - and what keeps Bevy's render layers as they say, before Bevy works out what
/// each camera sees. Called as the world is made, before any camera is.
pub fn install(app: &mut App) {
    app.register_type::<EntityLayer>()
        .register_type::<CullingMask>()
        .register_required_components::<Camera, CullingMask>()
        .add_systems(
            PostUpdate,
            // After what of the engine's has the whole world, which comes before transforms are
            // placed, and before Bevy works out what each camera sees.
            follow_layers
                .after(bevy_transform::TransformSystems::Propagate)
                .before(VisibilitySystems::CheckVisibility),
        );
}

#[cfg(test)]
mod tests {
    use bevy_camera::Camera3d;
    use bevy_transform::components::Transform;

    use super::*;
    use crate::world::AbyssWorld;

    fn layers(world: &AbyssWorld, entity: Entity) -> Option<RenderLayers> {
        world.bevy_world().get::<RenderLayers>(entity).cloned()
    }

    /// Default is Bevy's layer 0 and the others are past the engine's own; a mask is each layer it
    /// has, none for nothing.
    #[test]
    fn a_layer_is_a_render_layer_past_the_engines_own() {
        assert_eq!(render_layer(DEFAULT), 0);
        assert_eq!(render_layer(1), 65);
        assert_eq!(render_layer(31), 95);
        assert_eq!(render_layers_of_mask(0b101), RenderLayers::from_layers(&[0, 66]));
        assert_eq!(render_layers_of_mask(0), RenderLayers::none());
        assert!(every_layer().intersects(&render_layers_of(31)));
        assert!(every_layer().intersects(&RenderLayers::layer(0)));
        assert!(!every_layer().intersects(&RenderLayers::layer(2)), "the editor's own");
    }

    /// An entity on a layer is drawn on its render layer, and on Default again when it is on none;
    /// a camera draws every layer until its mask says otherwise; a light lights every layer; and
    /// the engine's own are left as they are.
    #[test]
    fn layers_and_masks_are_drawn_as_they_say() {
        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        let entity = bevy.spawn((Transform::IDENTITY, EntityLayer { layer: 3 })).id();
        let camera = bevy.spawn(Camera3d::default()).id();
        let light = bevy.spawn(DirectionalLight::default()).id();
        let engine = bevy.spawn((Camera3d::default(), RenderLayers::layer(2), EngineOwned)).id();
        let grid = bevy
            .spawn((
                Transform::IDENTITY,
                RenderLayers::layer(4),
                EngineOwned,
                EntityLayer { layer: 3 },
            ))
            .id();
        world.update_bevy().unwrap();

        assert_eq!(layers(&world, entity), Some(render_layers_of(3)));
        assert_eq!(world.bevy_world().get::<CullingMask>(camera), Some(&CullingMask::default()));
        assert_eq!(layers(&world, camera), Some(every_layer()));
        assert_eq!(layers(&world, light), Some(every_layer()));
        assert_eq!(layers(&world, engine), Some(RenderLayers::layer(2)));
        assert_eq!(
            layers(&world, grid),
            Some(RenderLayers::layer(4)),
            "the engine's own keep theirs"
        );

        world.bevy_world_mut().get_mut::<CullingMask>(camera).unwrap().mask = 0b1000;
        world.bevy_world_mut().entity_mut(entity).remove::<EntityLayer>();
        world.update_bevy().unwrap();
        assert_eq!(layers(&world, camera), Some(render_layers_of(3)));
        assert_eq!(layers(&world, entity), None, "on Default, as an entity with no layers is");
    }

    /// What a scene brings while it loads, left out of every query until it is shown - a camera, an
    /// entity on a layer, a light - is drawn as its layer and mask say once it is shown, however
    /// many frames went by while it loaded.
    #[test]
    fn a_scene_loaded_in_the_background_is_drawn_as_its_layers_say() {
        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        let level = crate::scene::create(bevy, "level", "");
        crate::scene::set_loading(bevy, level, true).unwrap();
        let entity = bevy.spawn((Transform::IDENTITY, EntityLayer { layer: 3 })).id();
        let camera = bevy.spawn((Camera3d::default(), CullingMask { mask: 0b1001 })).id();
        let light = bevy.spawn(DirectionalLight::default()).id();
        for made in [entity, camera, light] {
            crate::scene::move_to(bevy, made, Some(level)).unwrap();
        }
        for _ in 0..3 {
            world.update_bevy().unwrap();
        }
        assert_eq!(layers(&world, camera), None, "nothing of it is seen while it loads");

        crate::scene::set_loading(world.bevy_world_mut(), level, false).unwrap();
        world.update_bevy().unwrap();
        assert_eq!(layers(&world, entity), Some(render_layers_of(3)));
        assert_eq!(layers(&world, camera), Some(render_layers_of_mask(0b1001)));
        assert_eq!(layers(&world, light), Some(every_layer()));
    }
}
