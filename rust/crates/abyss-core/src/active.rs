//! Disabling an entity, and everything under it with it.
//!
//! # Off with everything under it, on Bevy's marker
//!
//! Bevy disables an entity with [`Disabled`]: every query that does not ask for it skips the
//! entity, so no system updates it and the renderer never draws it (bevy_ecs 0.20.1,
//! `src/entity_disabling.rs:1-3`). But "like all disabling components, this only disables the
//! entity itself, not its children" (`:118-121`). A parent disabled that way leaves its children
//! drawn, and frozen in place: transform propagation walks down from the parents it finds, and it
//! no longer finds this one (bevy_transform 0.20.1, `src/systems.rs:335-344`).
//!
//! The engine keeps the other rule. A disabled entity takes everything under it with it, and
//! enabling it brings back only what was not disabled itself: disabled itself, as opposed to
//! disabled by a parent. A parent is disabled to hide what is under it, so the engine does that:
//!
//! - [`Disabled`] is the switch: whether this entity was disabled itself. It is Bevy's own
//!   marker, so a game or plugin that disables something Bevy's way disables it in the editor
//!   too, and the file saves it.
//! - [`DisabledByParent`] is what follows from it: on everything under a disabled entity, kept
//!   there by the engine and registered as a disabling component, so every query skips those
//!   entities as well (`World::register_disabling_component`, bevy_ecs 0.20.1,
//!   `src/world/mod.rs:339-342`). Nobody sets it and no file saves it; see [`crate::computed`].
//!
//! Bevy's own suggestion for disabling a tree is `insert_recursive`
//! (`src/entity_disabling.rs:121`). That marks every descendant as disabled itself, which is
//! exactly what this rule keeps apart: enabling the parent again could not tell which children
//! someone had disabled on purpose.
//!
//! # Kept by observers, not by a system
//!
//! A system would fix the tree on the next frame, after a frame in which a child of a disabled
//! parent was drawn. Observers fix it as the change is made: they fire when `Disabled` or
//! `ChildOf` is inserted or removed, and queue the walk as a command, which Bevy applies as soon as
//! the change that fired them is done. The walk reads and writes the world directly rather than
//! through a query, which would not see the entities it is there to look after.

use bevy_camera::visibility::Visibility;
use bevy_ecs::change_detection::DetectChangesMut as _;
use bevy_ecs::entity_disabling::Disabled;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::lifecycle::{Insert, Remove};
use bevy_ecs::observer::On;
use bevy_ecs::prelude::{Commands, Component, Entity, World};
use bevy_ecs::reflect::ReflectComponent;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_transform::components::Transform;

use crate::computed::ReflectComputed;

/// On an entity whose parent, or anything above that, is switched off.
///
/// See the module docs. The engine keeps it; a query leaves an entity carrying it out as it does
/// one carrying [`Disabled`].
#[derive(Component, Clone, Copy, Debug, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct DisabledByParent;

/// Registers [`DisabledByParent`] as a disabling component and adds the observers that keep it.
///
/// Before the app runs anything, because a query leaves out only the disabling components that
/// were registered when its cache was built (bevy_ecs 0.20.1, `src/entity_disabling.rs:75-77`).
pub fn install(app: &mut bevy_app::App) {
    app.world_mut().register_disabling_component::<DisabledByParent>();
    app.register_type::<DisabledByParent>();

    app.add_observer(|event: On<Insert<Disabled>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| settle_below(world, entity));
    });

    // Runs before the marker goes (`lifecycle.rs:376-378`); the queued walk runs after, and sees
    // the entity as it is left.
    app.add_observer(|event: On<Remove<Disabled>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| {
            woke(world, entity);
            settle_below(world, entity);
        });
    });

    app.add_observer(|event: On<Insert<ChildOf>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| settle_tree(world, entity));
    });

    app.add_observer(|event: On<Remove<ChildOf>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| settle_tree(world, entity));
    });
}

/// Whether an entity is off as far as its children are concerned: switched off itself, or under
/// something that is. `false` for an entity that is gone.
pub fn is_off(world: &World, entity: Entity) -> bool {
    world
        .get_entity(entity)
        .is_ok_and(|found| found.contains::<Disabled>() || found.contains::<DisabledByParent>())
}

/// Brings an entity into line with its parent, and everything under it into line with it.
pub(crate) fn settle_tree(world: &mut World, entity: Entity) {
    if settle_one(world, entity) == Some(true) {
        settle_below(world, entity);
    }
}

/// Brings everything under an entity into line with it.
///
/// Depth first, with a stack rather than recursion, and only as deep as something changed: a child
/// that was already right has a subtree that is already right too.
fn settle_below(world: &mut World, root: Entity) {
    let mut pending = children_of(world, root);

    while let Some(entity) = pending.pop() {
        if settle_one(world, entity) == Some(true) {
            pending.extend(children_of(world, entity));
        }
    }
}

/// Puts [`DisabledByParent`] on an entity or takes it off, whichever its parent says.
///
/// Returns whether that changed what the entity's own children see - which it does not when the
/// entity is switched off itself, since they are under something off either way - or `None` if
/// the entity is gone.
fn settle_one(world: &mut World, entity: Entity) -> Option<bool> {
    let found = world.get_entity(entity).ok()?;
    let own = found.contains::<Disabled>();
    let had = found.contains::<DisabledByParent>();
    let parent = found.get::<ChildOf>().map(ChildOf::parent);
    let should = parent.is_some_and(|parent| is_off(world, parent));

    if had == should {
        return Some(false);
    }

    if should {
        world.entity_mut(entity).insert(DisabledByParent);
    } else {
        world.entity_mut(entity).remove::<DisabledByParent>();

        if !own {
            woke(world, entity);
        }
    }

    Some(!own)
}

/// Marks a transform and a visibility that have just come back into queries as changed, if the
/// entity is back.
///
/// Propagation only looks at a transform that changed since it last ran (bevy_transform 0.20.1,
/// `src/systems.rs:112`), and it ran without this entity for as long as it was off. A parent moved
/// while it was switched off would come back with its children where they were - so it is marked
/// changed on the way back, and the next frame puts everything under it where it now belongs.
///
/// Whether an entity is visible is worked out the same way, only for one whose `Visibility` or
/// parent changed (bevy_camera 0.20.1, `src/visibility/mod.rs:638-644`): one switched off as it was
/// made, a scene's saved so, came back on hidden for good, as `InheritedVisibility` starts.
fn woke(world: &mut World, entity: Entity) {
    if is_off(world, entity) {
        return;
    }

    if let Some(mut transform) = world.get_mut::<Transform>(entity) {
        transform.set_changed();
    }
    if let Some(mut visibility) = world.get_mut::<Visibility>(entity) {
        visibility.set_changed();
    }
}

fn children_of(world: &World, entity: Entity) -> Vec<Entity> {
    world
        .get::<Children>(entity)
        .map(|children| children.iter().copied().collect())
        .unwrap_or_default()
}

/// Has the renderer let go of a camera or a light that is switched off; see
/// [`drop_switched_off_views`] and [`drop_switched_off_lights`].
pub fn install_rendering(app: &mut bevy_app::App) {
    if let Some(render_app) = app.get_sub_app_mut(bevy_render::RenderApp) {
        render_app.add_systems(
            bevy_render::ExtractSchedule,
            (drop_switched_off_views, drop_switched_off_lights),
        );
    }
}

/// What the renderer keeps of a camera while it draws, which Bevy takes off a camera that stops
/// drawing (bevy_render 0.20.1, `src/camera.rs:512-522`), and its visible entities with them.
pub(crate) type ExtractedCameraParts = (
    bevy_render::camera::ExtractedCamera,
    bevy_render::view::ExtractedView,
    bevy_render::view::ResolvedCompositingSpace,
    bevy_render::camera::TemporalJitter,
    bevy_render::camera::MipBias,
    bevy_camera::visibility::RenderLayers,
    bevy_camera::Projection,
    bevy_render::view::NoIndirectDrawing,
    bevy_render::view::ViewUniformOffset,
    bevy_render::view::RenderVisibleEntities,
);

/// A camera switched off, itself or by a parent: what every query leaves out unless it asks for
/// the switches, which this does.
type SwitchedOffCamera = (
    bevy_ecs::query::With<bevy_camera::Camera>,
    bevy_ecs::query::Or<(bevy_ecs::query::With<Disabled>, bevy_ecs::query::With<DisabledByParent>)>,
    bevy_ecs::query::Allow<Disabled>,
    bevy_ecs::query::Allow<DisabledByParent>,
);

/// Takes what the renderer kept of each camera switched off, itself or by a parent, as Bevy takes
/// it off a camera that is not active (bevy_render 0.20.1, `src/camera.rs:546-552`).
///
/// Bevy's extraction leaves a switched-off camera out, as every query leaves out what is switched
/// off, and so never takes its view away: the render world went on with the view the camera had
/// as it was switched off, while the main world built it no shadow cascades, which the lights'
/// preparation unwraps for every view (bevy_pbr 0.20.1, `src/render/light.rs:1918-1921`). A scene
/// with a directional light casting shadows panicked the frame a camera in it was switched off.
fn drop_switched_off_views(
    mut commands: Commands,
    cameras: bevy_render::Extract<
        bevy_ecs::system::Query<&bevy_render::sync_world::RenderEntity, SwitchedOffCamera>,
    >,
) {
    for render_entity in &cameras {
        if let Ok(mut held) = commands.get_entity(render_entity.id()) {
            held.remove::<ExtractedCameraParts>();
        }
    }
}

/// What the renderer keeps of a light while it shines, which Bevy takes off a light that is not
/// visible (bevy_pbr 0.20.1, `src/render/light.rs:484`, `:616`, `:757-764`, `:910`), and the
/// visible entities of its shadow maps, which Bevy takes off a light it did not extract
/// (`:938-951`).
pub(crate) type ExtractedLightParts = (
    bevy_pbr::ExtractedDirectionalLight,
    bevy_pbr::ExtractedPointLight,
    bevy_pbr::ExtractedRectLight,
    bevy_render::view::RenderExtractedShadowMapVisibleEntities,
    bevy_render::view::RenderShadowMapVisibleEntities,
);

/// A light of any kind switched off, itself or by a parent: what every query leaves out unless it
/// asks for the switches, which this does.
type SwitchedOffLight = (
    bevy_ecs::query::Or<(
        bevy_ecs::query::With<bevy_light::DirectionalLight>,
        bevy_ecs::query::With<bevy_light::PointLight>,
        bevy_ecs::query::With<bevy_light::SpotLight>,
        bevy_ecs::query::With<bevy_light::RectLight>,
    )>,
    bevy_ecs::query::Or<(bevy_ecs::query::With<Disabled>, bevy_ecs::query::With<DisabledByParent>)>,
    bevy_ecs::query::Allow<Disabled>,
    bevy_ecs::query::Allow<DisabledByParent>,
);

/// Takes what the renderer kept of each light switched off, itself or by a parent, as Bevy takes
/// it off a light that is not visible.
///
/// Bevy's extraction leaves a switched-off light out, as every query leaves out what is switched
/// off, and so never takes the light away: the render world kept the light as it was switched
/// off. Bevy's sweep after it takes the visible entities of the shadow maps off every light it did
/// not extract (bevy_pbr 0.20.1, `src/render/light.rs:938-951`), while the lights' preparation
/// still made shadow views for the light it kept, and specializing and queuing them unwraps those
/// (`:3083-3135`). A directional, point or spot light casting shadows panicked the frame it was
/// switched off.
fn drop_switched_off_lights(
    mut commands: Commands,
    lights: bevy_render::Extract<
        bevy_ecs::system::Query<&bevy_render::sync_world::RenderEntity, SwitchedOffLight>,
    >,
) {
    for render_entity in &lights {
        if let Ok(mut held) = commands.get_entity(render_entity.id()) {
            held.remove::<ExtractedLightParts>();
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::world::AbyssWorld;
    use bevy_transform::components::GlobalTransform;

    fn spawn(world: &mut World) -> Entity {
        world.spawn(Transform::default()).id()
    }

    fn off(world: &World, entity: Entity) -> bool {
        is_off(world, entity)
    }

    /// Three deep: a root, a child and a grandchild.
    fn tree(world: &mut World) -> (Entity, Entity, Entity) {
        let root = spawn(world);
        let child = world.spawn((Transform::default(), ChildOf(root))).id();
        let grandchild = world.spawn((Transform::default(), ChildOf(child))).id();
        (root, child, grandchild)
    }

    /// Switching a parent off takes everything under it with it, and switching it on brings it all
    /// back.
    #[test]
    fn a_parent_switched_off_takes_what_is_under_it() {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let (root, child, grandchild) = tree(world);

        world.entity_mut(root).insert(Disabled);

        assert!(world.get::<DisabledByParent>(child).is_some());
        assert!(world.get::<DisabledByParent>(grandchild).is_some());
        assert!(
            world.get::<DisabledByParent>(root).is_none(),
            "the root is off itself, not by a parent"
        );

        world.entity_mut(root).remove::<Disabled>();

        assert!(!off(world, root) && !off(world, child) && !off(world, grandchild));
    }

    /// A child somebody switched off stays off when its parent comes back, and so does what is
    /// under it: off itself is kept apart from off by a parent.
    #[test]
    fn a_child_switched_off_itself_stays_off_when_its_parent_comes_back() {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let (root, child, grandchild) = tree(world);

        world.entity_mut(child).insert(Disabled);
        world.entity_mut(root).insert(Disabled);
        world.entity_mut(root).remove::<Disabled>();

        assert!(world.get::<Disabled>(child).is_some());
        assert!(world.get::<DisabledByParent>(child).is_none());
        assert!(world.get::<DisabledByParent>(grandchild).is_some());

        world.entity_mut(child).remove::<Disabled>();
        assert!(!off(world, grandchild));
    }

    /// Moved under something switched off, an entity goes off with it; moved out, it comes back.
    #[test]
    fn moving_an_entity_under_something_off_switches_it_off() {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let dark = spawn(world);
        world.entity_mut(dark).insert(Disabled);
        let (root, child, _) = tree(world);

        world.entity_mut(root).insert(ChildOf(dark));
        assert!(off(world, root) && off(world, child));

        world.entity_mut(root).remove::<ChildOf>();
        assert!(!off(world, root) && !off(world, child));

        // And spawned straight under it, which is what a scene does.
        let born = world.spawn((Transform::default(), ChildOf(dark))).id();
        assert!(world.get::<DisabledByParent>(born).is_some());
    }

    /// Nothing is left behind when a switched-off parent is despawned with its children.
    #[test]
    fn despawning_a_tree_that_is_off_is_quiet() {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let (root, child, _) = tree(world);

        world.entity_mut(root).insert(Disabled);
        world.despawn(root);

        assert!(world.get_entity(child).is_err());
    }

    /// A parent moved while it was off brings its children with it when it comes back.
    ///
    /// Propagation skips what it cannot see, and only looks at transforms that changed since it
    /// last ran, so without [`woke`] the child stayed where it was.
    #[test]
    fn a_parent_moved_while_off_brings_its_children_when_it_comes_back() {
        let mut abyss = AbyssWorld::new();
        let (root, child) = {
            let world = abyss.bevy_world_mut();
            let (root, child, _) = tree(world);
            (root, child)
        };

        abyss.app_mut().unwrap().update();
        abyss.bevy_world_mut().entity_mut(root).insert(Disabled);
        abyss.app_mut().unwrap().update();

        abyss.bevy_world_mut().get_mut::<Transform>(root).unwrap().translation.x = 5.0;
        abyss.app_mut().unwrap().update();
        abyss.app_mut().unwrap().update();

        abyss.bevy_world_mut().entity_mut(root).remove::<Disabled>();
        abyss.app_mut().unwrap().update();

        let x = abyss.bevy_world().get::<GlobalTransform>(child).unwrap().translation().x;
        assert_eq!(x, 5.0, "the child is where its parent now puts it");
    }

    /// One switched off as it was made - a scene's, saved so - is seen once switched on: Bevy works
    /// out whether an entity is visible only when its visibility or its parent changed, and never
    /// looked at this one while it was off.
    #[test]
    fn one_made_switched_off_is_visible_once_switched_on() {
        use bevy_asset::AssetApp as _;
        use bevy_camera::visibility::{InheritedVisibility, Visibility, VisibilityPlugin};

        let mut abyss = AbyssWorld::new();
        let app = abyss.app_mut().unwrap();
        app.add_plugins((bevy_asset::AssetPlugin::default(), VisibilityPlugin));
        app.init_asset::<bevy_mesh::Mesh>();
        app.init_asset::<bevy_mesh::skinning::SkinnedMeshInverseBindposes>();

        let world = abyss.bevy_world_mut();
        let root = world.spawn((Transform::default(), Visibility::Inherited)).id();
        let child = world
            .spawn((Transform::default(), Visibility::Inherited, ChildOf(root), Disabled))
            .id();
        abyss.update_bevy().unwrap();
        abyss.update_bevy().unwrap();

        abyss.bevy_world_mut().entity_mut(child).remove::<Disabled>();
        abyss.update_bevy().unwrap();

        let seen = |entity| abyss.bevy_world().get::<InheritedVisibility>(entity).unwrap().get();
        assert!(seen(root) && seen(child));
    }

    /// The engine keeps the marker, so the inspector grays it and a scene leaves it out.
    #[test]
    fn the_marker_the_engine_keeps_is_computed() {
        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let id = world.register_component::<DisabledByParent>();

        assert!(crate::computed::is_computed(world, id));
    }

    /// The cameras whose views the renderer is made to let go of are those switched off, themselves
    /// or by a parent - never one drawing; and what Bevy keeps of a camera while it draws comes off
    /// their render entities, each of its parts the one Bevy takes off a camera that stops.
    #[test]
    fn a_switched_off_camera_lets_go_of_its_view() {
        use bevy_render::sync_world::RenderEntity;

        let mut abyss = AbyssWorld::new();
        let world = abyss.bevy_world_mut();
        let mut render = World::new();
        let views: Vec<Entity> = (0..3)
            .map(|_| {
                render
                    .spawn((
                        bevy_render::camera::MipBias(1.0),
                        bevy_render::view::NoIndirectDrawing,
                    ))
                    .id()
            })
            .collect();

        let drawing =
            world.spawn((bevy_camera::Camera::default(), RenderEntity::from(views[0]))).id();
        let switched =
            world.spawn((bevy_camera::Camera::default(), RenderEntity::from(views[1]))).id();
        let parent = spawn(world);
        let under = world
            .spawn((bevy_camera::Camera::default(), RenderEntity::from(views[2]), ChildOf(parent)))
            .id();
        world.entity_mut(switched).insert(Disabled);
        world.entity_mut(parent).insert(Disabled);
        world.flush();
        assert!(off(world, under), "off by its parent");

        let mut found: Vec<Entity> = world
            .query_filtered::<&RenderEntity, SwitchedOffCamera>()
            .iter(world)
            .map(RenderEntity::id)
            .collect();
        found.sort();
        let mut wanted = vec![views[1], views[2]];
        wanted.sort();
        assert_eq!(found, wanted, "not {drawing:?}, which draws");

        for view in found {
            render.entity_mut(view).remove::<ExtractedCameraParts>();
        }
        assert!(render.get::<bevy_render::camera::MipBias>(views[0]).is_some());
        for view in &views[1..] {
            assert!(render.get::<bevy_render::camera::MipBias>(*view).is_none());
            assert!(render.get::<bevy_render::view::NoIndirectDrawing>(*view).is_none());
        }
    }

    /// The lights the renderer is made to let go of are those switched off, themselves or by a
    /// parent, of every kind - never one shining; and what Bevy keeps of a light while it shines,
    /// its shadow maps' visible entities with it, comes off their render entities.
    #[test]
    fn a_switched_off_light_lets_go_of_its_light() {
        use bevy_ecs::system::RunSystemOnce;
        use bevy_light::{DirectionalLight, PointLight, RectLight, SpotLight};
        use bevy_pbr::{ExtractedDirectionalLight, ExtractedPointLight, ExtractedRectLight};
        use bevy_render::sync_world::RenderEntity;
        use bevy_render::view::{
            RenderExtractedShadowMapVisibleEntities, RenderShadowMapVisibleEntities,
        };

        let shadows = || {
            (
                RenderExtractedShadowMapVisibleEntities::default(),
                RenderShadowMapVisibleEntities::default(),
            )
        };
        let directional = || ExtractedDirectionalLight {
            color: Default::default(),
            illuminance: 10_000.0,
            transform: GlobalTransform::IDENTITY,
            shadow_maps_enabled: true,
            contact_shadows_enabled: false,
            volumetric: false,
            affects_lightmapped_mesh_diffuse: true,
            shadow_depth_bias: 0.0,
            shadow_normal_bias: 0.0,
            cascade_shadow_config: Default::default(),
            cascades: Default::default(),
            frusta: Default::default(),
            soft_shadow_size: None,
            occlusion_culling: false,
            sun_disk_angular_size: 0.0,
            sun_disk_intensity: 0.0,
        };
        let point = |spot_light_angles| ExtractedPointLight {
            color: Default::default(),
            intensity: 1000.0,
            range: 20.0,
            radius: 0.0,
            transform: GlobalTransform::IDENTITY,
            shadow_maps_enabled: true,
            contact_shadows_enabled: false,
            shadow_depth_bias: 0.0,
            shadow_normal_bias: 0.0,
            shadow_map_near_z: 0.1,
            spot_light_angles,
            volumetric: false,
            soft_shadows_enabled: false,
            affects_lightmapped_mesh_diffuse: true,
        };
        let mut render = World::new();
        let shining = render.spawn((directional(), shadows())).id();
        let views = [
            render.spawn((directional(), shadows())).id(),
            render.spawn((point(None), shadows())).id(),
            render.spawn((point(Some((0.2, 0.4))), shadows())).id(),
            render
                .spawn(ExtractedRectLight {
                    color: Default::default(),
                    intensity: 1000.0,
                    range: 20.0,
                    width: 1.0,
                    height: 1.0,
                    transform: GlobalTransform::IDENTITY,
                })
                .id(),
        ];

        let mut app = bevy_app::App::new();
        install(&mut app);
        let world = app.world_mut();
        world.spawn((DirectionalLight::default(), RenderEntity::from(shining)));
        world.spawn((DirectionalLight::default(), RenderEntity::from(views[0]), Disabled));
        let parent = spawn(world);
        let under = world
            .spawn((PointLight::default(), RenderEntity::from(views[1]), ChildOf(parent)))
            .id();
        world.spawn((SpotLight::default(), RenderEntity::from(views[2]), Disabled));
        world.spawn((RectLight::default(), RenderEntity::from(views[3]), Disabled));
        world.entity_mut(parent).insert(Disabled);
        world.flush();
        assert!(off(world, under), "off by its parent");

        let mut main = bevy_render::MainWorld::default();
        *main = std::mem::take(app.world_mut());
        render.insert_resource(main);
        render.run_system_once(drop_switched_off_lights).unwrap();

        let shines = render.entity(shining);
        assert!(shines.contains::<ExtractedDirectionalLight>(), "it shines");
        assert!(shines.contains::<RenderShadowMapVisibleEntities>());
        for view in views {
            let held = render.entity(view);
            assert!(!held.contains::<ExtractedDirectionalLight>());
            assert!(!held.contains::<ExtractedPointLight>());
            assert!(!held.contains::<ExtractedRectLight>());
            assert!(!held.contains::<RenderExtractedShadowMapVisibleEntities>());
            assert!(!held.contains::<RenderShadowMapVisibleEntities>());
        }
    }
}
