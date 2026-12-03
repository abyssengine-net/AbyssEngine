//! Which scene an entity is in, and the scene itself, as an entity.
//!
//! # A scene is an entity
//!
//! A number would have nowhere to keep what a scene is (its file, its name, how far its load has
//! got), and nothing could ask the world which scenes exist. An entity has both: [`Scene`] and
//! Bevy's `Name` on it say what it is, and a system finds every scene with a query, like anything
//! else.
//!
//! # Membership is a relationship, and Bevy keeps the list
//!
//! Each entity in a scene carries [`InScene`], naming the scene's entity, and the scene's entity
//! carries [`SceneEntities`], the list of them, kept by Bevy's relationship hooks as `Children` is
//! kept from `ChildOf` (bevy_ecs 0.20.1, `src/hierarchy.rs:105` and `:148`). A list the loader
//! kept would go stale as soon as a game spawned into the scene or despawned from it; this one
//! cannot, since the marker on each entity is the only thing anyone writes.
//!
//! The relationship is `linked_spawn`, like `Children`: despawning the scene's entity despawns
//! everything in it (`src/relationship/mod.rs:332-336`), which is what unloading is.
//!
//! # A child is in its parent's scene
//!
//! A hierarchy does not cross scenes: unloading despawns what is in the scene, and a despawned
//! parent takes its children, so a child outside its parent's scene would go with it anyway. The
//! engine keeps the rule with observers, as [`crate::active`] keeps its own: an entity parented
//! to another takes that one's scene, or none; an entity moved to a scene takes its descendants
//! along; and only a root entity can be moved. Unparented, an entity stays in the scene it was
//! in.
//!
//! # In no scene
//!
//! An entity without [`InScene`] belongs to no scene, and no unload takes it. What a game spawns
//! is in none unless it says which.
//!
//! # A loading scene
//!
//! A scene is built a slice at a time, so no frame pays for all of it, and none of it may be seen
//! until all of it is there: a game finding half a level, or a room drawn without its walls, would
//! be worse than either. So a scene can be loading ([`SceneLoading`] on its entity), and
//! everything in it then carries [`Loading`], a disabling component like
//! [`crate::active::DisabledByParent`]: every query skips an entity carrying it, as it skips one
//! carrying Bevy's `Disabled` (bevy_ecs 0.20.1, `src/entity_disabling.rs:1-3`), so no system
//! updates it and the renderer never draws it.
//!
//! It is not `Disabled` itself, which is the scene's own switch: something the scene disabled
//! stays disabled when it is shown, since showing removes only the loader's marker.
//!
//! The rule is kept where an entity's scene is written, so it holds whoever puts the entity there:
//! anything in a loading scene is loading (spawned into it, moved into it or parented under
//! something in it), and anything that leaves one is not. [`set_loading`] switches a whole scene
//! at once, and [`show`] shows part of it ahead of the rest. An unload switches the scene back to
//! loading first, so everything going is gone from every query at once, unless the game asked
//! for a gradual unload; either way it is despawned a slice at a time, in reverse
//! [`sort_by_tree`] order.
//!
//! [`Loading`] is stored in the tables, like `Disabled`, although Bevy would store a marker added
//! and removed this often in a sparse set: a C# query passes over a whole table carrying a
//! disabling component (`crate::chunk`), and a sparse-set marker is in no table. So showing a
//! scene moves each of its entities to another table once, as enabling each would.

use bevy_app::App;
use bevy_ecs::change_detection::DetectChangesMut as _;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::lifecycle::{Insert, Remove};
use bevy_ecs::name::Name;
use bevy_ecs::observer::On;
use bevy_ecs::prelude::{Commands, Component, World};
use bevy_ecs::reflect::{ReflectComponent, ReflectFromWorld};
use bevy_ecs::world::FromWorld;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;

use crate::computed::ReflectComputed;
use crate::error::{AbyssError, AbyssResult};
use crate::order::RootOrder;

/// On the entity that stands for a scene. What it is called is Bevy's `Name` on the same entity.
#[derive(Component, Clone, Debug, Default, PartialEq, Eq, Reflect)]
#[reflect(Component, Default, Clone, PartialEq, Debug)]
pub struct Scene {
    /// The file it was read from or last written to, as whoever loaded or saved it gave it; empty
    /// for a scene never saved.
    pub path: String,
}

/// On every entity in a scene: which one.
///
/// Written only through [`move_to`] and the commands built on it, which keep a child in its
/// parent's scene; Bevy's hooks put the entity in [`SceneEntities`] on the scene as it is written.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq, Reflect)]
#[reflect(Component, PartialEq, Debug, FromWorld, Clone)]
#[relationship(relationship_target = SceneEntities)]
pub struct InScene(#[entities] pub Entity);

impl InScene {
    /// The scene's entity.
    pub fn scene(&self) -> Entity {
        self.0
    }
}

/// What Bevy's reflection makes before it applies a kept value over it, as `ChildOf` does
/// (bevy_ecs 0.20.1, `src/hierarchy.rs:118-124`): never a scene anybody would be put in.
impl FromWorld for InScene {
    fn from_world(_world: &mut World) -> Self {
        Self(Entity::PLACEHOLDER)
    }
}

/// On a scene's entity: everything in the scene, children included, in the order each joined it,
/// or in tree order once [`sort_by_tree`] has put it so.
///
/// Kept by Bevy from [`InScene`]; nobody writes it.
#[derive(Component, Debug, Default, PartialEq, Eq, Reflect)]
#[reflect(Component, FromWorld, Default)]
#[relationship_target(relationship = InScene, linked_spawn)]
pub struct SceneEntities(Vec<Entity>);

impl SceneEntities {
    /// Everything in the scene.
    pub fn entities(&self) -> &[Entity] {
        &self.0
    }
}

/// On a scene's entity while it is loading or unloading: everything in it is [`Loading`].
#[derive(Component, Clone, Copy, Debug, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct SceneLoading;

/// On an entity in a scene that is loading or unloading: left out of every query until the scene
/// is shown. See the module docs; the engine keeps it, nobody sets it and no file keeps it.
#[derive(Component, Clone, Copy, Debug, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct Loading;

/// Registers the scene's components, [`Loading`] as a disabling component, and adds the observers
/// that keep a child in its parent's scene.
///
/// Before the app runs anything, because a query leaves out only the disabling components that
/// were registered when its cache was built (bevy_ecs 0.20.1, `src/entity_disabling.rs:75-77`).
pub fn install(app: &mut App) {
    app.world_mut().register_disabling_component::<Loading>();
    app.register_type::<Scene>();
    app.register_type::<InScene>();
    app.register_type::<SceneEntities>();
    app.register_type::<SceneLoading>();
    app.register_type::<Loading>();

    // Put under another: it takes that one's scene.
    app.add_observer(|event: On<Insert<ChildOf>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| follow_parent(world, entity));
    });

    // Moved to a scene, or out of every one: what is under it follows, a level at a time, since
    // each child put right fires this again for its own.
    app.add_observer(|event: On<Insert<InScene>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| settle_children(world, entity));
    });

    // Runs before the mark goes (`lifecycle.rs:376-378`); the queued walk runs after, and sees
    // the entity as it is left.
    app.add_observer(|event: On<Remove<InScene>>, mut commands: Commands| {
        let entity = event.entity;
        commands.queue(move |world: &mut World| settle_children(world, entity));
    });
}

/// Makes a scene: an entity called `name`, read from or to be written to `path`, empty with nothing
/// in it.
pub fn create(world: &mut World, name: &str, path: &str) -> Entity {
    let scene = world.spawn((Scene { path: path.to_owned() }, Name::new(name.to_owned()))).id();

    // Last among the entities with no parent, since it was made last: what keeps scenes in the
    // order they were made in, where their indices would not once one is used twice. It cannot be
    // refused - the scene is there, has no parent and is not the engine's.
    let _ = crate::order::order_roots(world, &[scene]);
    scene
}

/// Makes a scene at an id reserved for it earlier, loading or not; see [`create`].
///
/// What lets a game ask for a scene from a system, while nothing may be spawned, and be told which
/// it is at once: the id is reserved as it asks, as a spawn's are (`crate::command::reserve`), and
/// the scene is made there when the loader next runs.
///
/// # Errors
///
/// [`AbyssError::MalformedEntityId`] for an id that is no entity's, and
/// [`AbyssError::EntityAlreadyExists`] for one already spawned at.
pub fn create_at(
    world: &mut World,
    entity: Entity,
    name: &str,
    path: &str,
    loading: bool,
) -> AbyssResult<Entity> {
    match world.entities().get(entity) {
        Err(_) => return Err(AbyssError::MalformedEntityId(entity.to_bits())),
        Ok(Some(_)) => return Err(AbyssError::EntityAlreadyExists(entity.to_bits())),
        Ok(None) => {}
    }

    let made = (Scene { path: path.to_owned() }, Name::new(name.to_owned()));
    let mut scene = world
        .spawn_at(entity, made)
        .map_err(|_| AbyssError::EntityAlreadyExists(entity.to_bits()))?;

    if loading {
        scene.insert(SceneLoading);
    }

    let _ = crate::order::order_roots(world, &[entity]);
    Ok(entity)
}

/// Whether a scene is loading: everything in it left out of every query until it is shown.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn is_loading(world: &World, scene: Entity) -> AbyssResult<bool> {
    let found = world
        .get_entity(scene)
        .ok()
        .filter(|found| found.contains::<Scene>())
        .ok_or(AbyssError::NotAScene(scene.to_bits()))?;

    Ok(found.contains::<SceneLoading>())
}

/// Switches a scene to loading, or shows it: everything in it at once. Returns how many entities
/// were in it.
///
/// Loading, everything in it is left out of every query, and so is whatever is put in it after.
/// Shown, the loader's marker comes off everything in it - and only that, so what the scene
/// switched off stays off - and each entity's components are marked added, since every system ran
/// without these and Bevy's look only at what was added or changed since they last ran: a scene
/// shown would otherwise be drawn where nothing had placed it, or not at all (see [`mark`]).
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn set_loading(world: &mut World, scene: Entity, loading: bool) -> AbyssResult<usize> {
    let members = entities_in(world, scene)?;

    if loading {
        world.entity_mut(scene).insert(SceneLoading);
    } else {
        world.entity_mut(scene).remove::<SceneLoading>();
    }

    for &member in &members {
        mark(world, member, loading);
    }

    Ok(members.len())
}

/// Whether an entity is a scene.
pub fn is_scene(world: &World, entity: Entity) -> bool {
    world.get_entity(entity).is_ok_and(|found| found.contains::<Scene>())
}

/// The scene an entity is in; `None` for one in no scene, or one that is gone.
pub fn scene_of(world: &World, entity: Entity) -> Option<Entity> {
    world.get::<InScene>(entity).map(InScene::scene)
}

/// Everything in a scene, children included, in the order each joined it, or in tree order once
/// [`sort_by_tree`] has put it so.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn entities_in(world: &World, scene: Entity) -> AbyssResult<Vec<Entity>> {
    let found = world.get_entity(scene).map_err(|_| AbyssError::NotAScene(scene.to_bits()))?;

    if !found.contains::<Scene>() {
        return Err(AbyssError::NotAScene(scene.to_bits()));
    }

    Ok(found.get::<SceneEntities>().map(|kept| kept.entities().to_vec()).unwrap_or_default())
}

/// Every scene there is, in the order of the entities with no parent: the order each was made in,
/// unless something put them in another.
///
/// Found among the tables that hold a [`Scene`], rather than among every entity with no parent:
/// the loader asks every frame, and a level of a hundred thousand entities made walking all of them
/// a couple of milliseconds a frame, loading or not. In the tables, so a scene is found whatever
/// marker leaves it out of queries.
pub fn scenes(world: &World) -> Vec<Entity> {
    let Some(scene) = world.component_id::<Scene>() else {
        return Vec::new();
    };

    let mut found: Vec<(u32, u32, Entity)> = world
        .archetypes()
        .iter()
        .filter(|archetype| archetype.contains(scene))
        .flat_map(|archetype| archetype.entities().iter().map(|entity| entity.id()))
        .map(|entity| world.entity(entity))
        .map(|found| {
            let order = found.get::<RootOrder>().map_or(u32::MAX, |order| order.index);
            (order, found.id().index().index(), found.id())
        })
        .collect();

    found.sort_unstable_by_key(|&(order, index, _)| (order, index));
    found.into_iter().map(|(_, _, entity)| entity).collect()
}

/// The file a scene was read from or last written to; empty for one never saved.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn path_of(world: &World, scene: Entity) -> AbyssResult<&str> {
    world
        .get::<Scene>(scene)
        .map(|found| found.path.as_str())
        .ok_or(AbyssError::NotAScene(scene.to_bits()))
}

/// Says a scene was written to `path`, and calls it `name` from now on.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn saved_as(world: &mut World, scene: Entity, name: &str, path: &str) -> AbyssResult<()> {
    let mut found = world
        .get_entity_mut(scene)
        .ok()
        .filter(|found| found.contains::<Scene>())
        .ok_or(AbyssError::NotAScene(scene.to_bits()))?;

    found.insert((Scene { path: path.to_owned() }, Name::new(name.to_owned())));
    Ok(())
}

/// Puts an entity, and everything under it, in `scene`, or in none for `None`.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone; [`AbyssError::NotAScene`] for a
/// scene that is not one; [`AbyssError::InvalidSceneMove`] for a child, which is in its parent's
/// scene, and for a scene, which is in none.
pub fn move_to(world: &mut World, entity: Entity, scene: Option<Entity>) -> AbyssResult<()> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    if found.contains::<Scene>() {
        return Err(AbyssError::InvalidSceneMove(format!(
            "entity {} is a scene, and a scene is in none",
            entity.to_bits()
        )));
    }

    if found.contains::<ChildOf>() {
        return Err(AbyssError::InvalidSceneMove(format!(
            "entity {} is a child, and a child is in its parent's scene; move the entity at the \
             top of it",
            entity.to_bits()
        )));
    }

    if let Some(scene) = scene
        && !is_scene(world, scene)
    {
        return Err(AbyssError::NotAScene(scene.to_bits()));
    }

    put(world, entity, scene);
    Ok(())
}

/// Shows some entities of a loading scene ahead of the rest of it: what lets a big scene be shown
/// over several frames, a few at a time. Returns how many were shown, ancestors included.
///
/// **Never a child before its parent**: a child shown under a parent still loading would be passed
/// over by transform propagation, which marks the way down from a changed transform only through
/// entities it can see and walks down only from those (bevy_transform 0.20.1,
/// `src/systems.rs:137-151` and `:335-344`), and so be drawn where nothing had placed it. So an
/// entity whose parent is still loading has its parent shown first, and that one's, from the top
/// down: whatever order they are given in, nothing shows under something hidden. Each comes back as
/// [`set_loading`] brings an entity back - the loader's marker off, and its components marked
/// added - and the scene stays loading, so whatever is put in it after is
/// loading still; showing the scene shows what is left.
///
/// What is gone, or shown already, is passed over.
pub fn show(world: &mut World, entities: &[Entity]) -> usize {
    let mut shown = 0;
    let mut hidden = Vec::new();

    for &entity in entities {
        let mut next = Some(entity);
        while let Some(found) = next.filter(|&found| world.get::<Loading>(found).is_some()) {
            hidden.push(found);
            next = world.get::<ChildOf>(found).map(ChildOf::parent);
        }

        while let Some(found) = hidden.pop() {
            mark(world, found, false);
            shown += 1;
        }
    }

    shown
}

/// Puts a scene's list of what is in it in tree order - each entity before everything under it,
/// children in their order, the entities with no parent in theirs - and returns it.
///
/// The list is otherwise in the order each joined the scene, which is nobody's choice: a load
/// spawns its entities a kind at a time. Read backwards, tree order is everything under an entity
/// before it, and the last of its siblings first - so despawning in it takes each entity off the
/// end of its scene's list and its parent's, where Bevy looks first, and each from its place alone
/// (bevy_ecs 0.20.1, `src/relationship/relationship_source_collection.rs:156-165`). Taken from the
/// front, as joined, every despawn moved the whole of the list behind it: two seconds, measured,
/// for a hundred thousand.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn sort_by_tree(world: &mut World, scene: Entity) -> AbyssResult<Vec<Entity>> {
    let members = entities_in(world, scene)?;

    let mut roots: Vec<(u32, u32, Entity)> = members
        .iter()
        .map(|&entity| world.entity(entity))
        .filter(|found| !found.contains::<ChildOf>())
        .map(|found| {
            let order = found.get::<RootOrder>().map_or(u32::MAX, |order| order.index);
            (order, found.id().index().index(), found.id())
        })
        .collect();
    roots.sort_unstable_by_key(|&(order, index, _)| (order, index));

    let mut ordered = Vec::with_capacity(members.len());
    let mut pending: Vec<Entity> = roots.into_iter().rev().map(|(_, _, entity)| entity).collect();

    while let Some(entity) = pending.pop() {
        ordered.push(entity);
        if let Some(children) = world.get::<Children>(entity) {
            pending.extend(children.iter().rev());
        }
    }

    // A child is in its parent's scene, so the walk from the scene's own roots finds all of it.
    // Should a change not yet settled leave one out, it keeps its place after the rest.
    if ordered.len() != members.len() {
        let found: std::collections::HashSet<Entity> = ordered.iter().copied().collect();
        ordered.extend(members.iter().copied().filter(|entity| !found.contains(entity)));
    }

    if let Some(mut kept) = world.get_mut::<SceneEntities>(scene) {
        kept.0.clone_from(&ordered);
    }

    Ok(ordered)
}

/// Unloads a scene: despawns it, and with it everything in it. Returns how many entities were in
/// it.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn unload(world: &mut World, scene: Entity) -> AbyssResult<usize> {
    let count = entities_in(world, scene)?.len();
    world.despawn(scene);
    Ok(count)
}

/// Brings an entity into its parent's scene, and with it everything under it.
fn follow_parent(world: &mut World, entity: Entity) {
    let Some(parent) = world.get::<ChildOf>(entity).map(ChildOf::parent) else {
        return;
    };

    let wanted = scene_of(world, parent);
    put(world, entity, wanted);
}

/// Brings an entity's children into its scene. Each one that changes fires the observer again, so
/// a whole tree is settled a level at a time and no deeper than something changed.
fn settle_children(world: &mut World, entity: Entity) {
    let Ok(found) = world.get_entity(entity) else {
        return;
    };

    let wanted = found.get::<InScene>().map(InScene::scene);
    let children: Vec<Entity> = found
        .get::<Children>()
        .map(|children| children.iter().copied().collect())
        .unwrap_or_default();

    for child in children {
        put(world, child, wanted);
    }
}

/// Writes one entity's scene, if it is not that already, and with it whether it is loading: as
/// the scene is.
fn put(world: &mut World, entity: Entity, wanted: Option<Entity>) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };

    if found.get::<InScene>().map(InScene::scene) == wanted {
        return;
    }

    match wanted {
        Some(scene) => {
            found.insert(InScene(scene));
        }
        None => {
            found.remove::<InScene>();
        }
    }

    let loading = wanted.is_some_and(|scene| world.get::<SceneLoading>(scene).is_some());
    mark(world, entity, loading);
}

/// Puts the loader's marker on an entity or takes it off, and as it comes back, marks each of its
/// components added, as if it were spawned then.
///
/// **Since Bevy looks only at what was added or changed** since a system last ran, and no system
/// saw the entity while it was loading: a scene built over more frames than one comes back with
/// what each was given older than every system's last look. Unwoken, propagation never placed it
/// (it places an entity whose transform changed) and visibility never saw it (only when its
/// `Visibility` or its parent changed, bevy_camera 0.20.1, `src/visibility/mod.rs:638-644`): a
/// hundred thousand pyramids came back in place and every one of them hidden, as
/// `InheritedVisibility` starts. A camera was never set up for what it draws into (only when it was
/// added or its projection changed, bevy_render 0.20.1, `src/camera.rs:390-395`), and the window
/// showed its clear color alone; and a sprite was never given its quad (only when its `Sprite` was
/// added, bevy_sprite_render 0.20.1, `src/sprite_mesh/mod.rs:61-80`), and drew nothing. Every
/// component, then, rather than these: any system of Bevy's or a game's may wait for one.
///
/// An immutable component keeps its ticks: Bevy gives no mutable access to one, even to mark it
/// (bevy_ecs 0.20.1, `src/world/unsafe_world_cell.rs:1179-1182`).
fn mark(world: &mut World, entity: Entity, loading: bool) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };

    if found.contains::<Loading>() == loading {
        return;
    }

    if loading {
        found.insert(Loading);
        return;
    }

    found.remove::<Loading>();

    // By index, so no list is made for each of a hundred thousand entities shown.
    for index in 0..found.archetype().components().len() {
        let component = found.archetype().components()[index];
        if let Ok(mut value) = found.get_mut_by_id(component) {
            value.set_added();
        }
    }
}

#[cfg(test)]
mod tests;
