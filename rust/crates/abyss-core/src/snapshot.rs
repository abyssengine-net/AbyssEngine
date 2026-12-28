//! What a world's entities hold, kept to be restored, which is what Stop does after Play.
//!
//! After Stop a person sees the scene as it was: the same entities, still selected, with their
//! edits still undoable. So this puts values back onto the entities that held them instead of
//! despawning the scene and loading it again: an entity id is what the editor's selection,
//! hierarchy, undo history and panels refer to, and a reload would give every entity a new one,
//! losing the selection, folding every row, and aiming the history at entities that no longer
//! exist. A scene file is not the right copy either: it keeps what a person made and omits what
//! Bevy computes, and cannot hold what has no file representation, where this holds everything
//! that can be copied.
//!
//! # How a value is kept
//!
//! Three ways, by component; the first two are how the engine keeps one component for undoing
//! Remove Component (`AbyssWorld::take_components`), applied to a whole world:
//!
//! - Through Bevy's reflection, for every component registered with `ReflectComponent` (Bevy's and
//!   plugins'): copied by its own type where reflection can clone it, else kept in reflection's
//!   dynamic form, and either applied back as Bevy's scene writer applies a value
//!   (bevy_world_serialization 0.20.1, `src/dynamic_world.rs:100-156`), so an asset handle stays a
//!   handle and an entity inside a value is remapped.
//! - As bytes, for a component with nothing to drop and no reflection: every C#-declared component,
//!   plain data by the boundary's rule, and the engine's own `#[repr(C)]` ones. With nothing to
//!   drop, it owns nothing a copy could duplicate.
//! - Not at all, for anything else, reported by name in [`Snapshot::unkept`]: a value that owns
//!   something and cannot be reflected cannot be copied without breaking its ownership. Components
//!   Bevy computes (`crate::computed`) are not reported, since Bevy recreates them.
//!
//! Left out on purpose: what Bevy marks as not to be cloned, such as the render-world mirror entity
//! (`ComponentCloneBehavior::Ignore`, which Bevy's scene writer skips too), and the hierarchy,
//! which is restored separately.
//!
//! # What Stop restores
//!
//! Every entity that was there is there again with every value it had and nothing it gained; every
//! entity that appeared since is gone; and one that was removed returns with a new id, since Bevy
//! uses each id once, which [`Restored::respawned`] reports. Nothing the engine made for itself is
//! touched (a window opened during play stays open), nor is a game's UI, whose documents it shows
//! and removes itself. The hierarchy is restored as it was, sibling order included, by taking the
//! kept entities out and putting each back under its parent in order, only if something moved;
//! `Children` cannot simply be applied, since Bevy's reflection applies a list element by element
//! and never shortens it, so a parent that gained a child would keep it. Only what changed is
//! written, since a write marks a value changed, which transform propagation, the renderer and
//! game systems react to: a scene of four hundred entities of which a game moved ten costs ten
//! writes.
//!
//! # A game's resources
//!
//! Stop restores resources too (a score, a level): changed values are written back, resources the
//! game created are removed, and removed ones restored, kept the same three ways and reported in
//! [`Snapshot::unkept`] when they cannot be. Only the game's, since Bevy's clock, windows and
//! renderer, the editor's camera and the game's schedules are resources too. A resource is the
//! game's when it is declared from C#, which only games do, or when its Rust type comes from a
//! crate that names one of the game's plugins (`abyss_sample_orbit::Turns`), as
//! [`crate::game::crates`] lists. So a resource of a Bevy type is Bevy's even when a game's plugin
//! brought it (`Messages<T>`, `Time<T>`), as is one declared in another crate the game uses, and
//! neither is restored. Registration time would not work instead: a game system's `Res<Time>`
//! registers Bevy's clock the first time the game's schedule runs, in a world without a clock.
//!
//! One of Bevy's is the game's all the same: the clear color, which a game sets through the
//! engine (`AbyssWorld::set_clear_color`) and nothing else in a world changes. The editor's Game
//! and Scene views show it behind the scene, so a game's last sky would stay there after Stop.
//!
//! # Assets
//!
//! A game that creates and keeps a material during play has made something Stop must remove, and
//! one that releases the scene's own has released something Stop must restore. So the snapshot
//! records which asset ids the world held, with a handle to each so none goes during play, and
//! restoring holds exactly those again: what the game made and still held is released, going once
//! nothing holds it (the entities it was on are back as they were), and what it released is held
//! again. See `crate::asset::held`.
//!
//! # Delete and Duplicate
//!
//! [`Taken`] is the same keeping for one entity and its descendants, which undoing the hierarchy's
//! Delete restores: every value, kept the same three ways, and their structure, after which they
//! are despawned. A Bevy world has nowhere outside it to keep an entity, so they return with new
//! ids, like entities restored at Stop, which [`Taken::put_back`] reports. [`Taken::keep`], the
//! same keeping without the despawn, is what Duplicate copies: restored while the original exists,
//! it is a copy of it and its descendants, and an entity reference inside a value pointing inside
//! the kept set points inside the copy, while one pointing outside keeps its target.

use core::alloc::Layout;

use bevy_ecs::component::{ComponentCloneBehavior, ComponentId};
use bevy_ecs::entity::{Entity, EntityHashMap, EntityHashSet, EntityMapper};
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent};
use bevy_ecs::relationship::{RelationshipAccessor, RelationshipHookMode};
use bevy_ecs::world::{EntityRef, World, WorldId};
use bevy_reflect::{PartialReflect, Reflect, TypeRegistry};

use crate::world::entity_of;
use crate::{AbyssError, AbyssResult};

/// What a world's entities held at one moment; see the module documentation.
pub struct Snapshot {
    world: WorldId,
    entities: Vec<Kept>,
    resources: Vec<KeptResource>,
    /// The module paths whose types are the game's: see [`is_games`].
    games: Vec<String>,
    except: EntityHashSet,
    unkept: Vec<String>,
    restored: Restored,
    /// What the world held otherwise when it was last asked, by the world that took it; see
    /// [`AbyssWorld::snapshot_changed`](crate::world::AbyssWorld::snapshot_changed).
    changed: Option<String>,
    /// Which asset ids the world held, kept beside the entities by the world that took it.
    assets: Option<crate::asset::AssetHolds>,
    /// What every material the world held was, kept for Play alone; see
    /// [`AbyssWorld::snapshot_for_play`](crate::world::AbyssWorld::snapshot_for_play).
    materials: Option<crate::asset::MaterialCopies>,
}

/// One of the game's resources, as it was.
struct KeptResource {
    component: ComponentId,
    /// Its value; nothing if it is one that cannot be kept, which `unkept` names.
    value: Option<Value>,
}

/// One entity, as it was.
struct Kept {
    entity: Entity,
    /// Every component it carried, which is how what it gained since is found.
    components: Vec<ComponentId>,
    values: Vec<Value>,
    parent: Option<Entity>,
    children: Vec<Entity>,
}

/// One component's value, as it was.
enum Value {
    Reflected {
        reflect: ReflectComponent,
        value: Box<dyn PartialReflect>,
    },
    Bytes {
        component: ComponentId,
        bytes: Vec<u8>,
        /// The texts it holds, held while it is kept; see [`crate::text`].
        _texts: Option<crate::text::Pinned>,
    },
    /// A list's items, whose header is the entity's own and is made again; see [`crate::list`].
    List {
        component: ComponentId,
        items: Vec<u8>,
        /// The texts its items hold, held while it is kept.
        _texts: Option<crate::text::Pinned>,
    },
}

/// What putting a snapshot back did.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Restored {
    /// Entities that had gone and are back, as `(was, is)`: a new id for an old entity.
    pub respawned: Vec<(Entity, Entity)>,
    /// How many entities that appeared after the snapshot were despawned.
    pub despawned: u32,
}

impl Snapshot {
    /// Keeps what every entity in a world holds, except the engine's own and the ones named.
    ///
    /// `except` is for what a caller drives itself - an editor's camera, which it moves every
    /// frame and points at whichever window its Scene panel is in. Putting that back would put it
    /// back pointing at a window the panel has since left.
    ///
    /// `games` names the modules whose types are the game's, by path - a game's crates, which
    /// [`crate::game::crates`] lists - and so which resources it keeps; see the module's *A game's
    /// resources*.
    pub fn take(world: &World, except: &[Entity], games: &[&str]) -> Self {
        let except: EntityHashSet = except.iter().copied().collect();
        let games: Vec<String> = games.iter().map(|&game| game.to_owned()).collect();
        let registry = world.get_resource::<AppTypeRegistry>().cloned();
        let registry = registry.as_ref().map(|registry| registry.read());
        let hierarchy = Hierarchy::of(world);

        let mut unkept = Vec::new();
        let mut entities: Vec<Kept> = kept_in(world, &except)
            .map(|found| keep(world, found, registry.as_deref(), hierarchy, &mut unkept))
            .collect();
        entities.sort_unstable_by_key(|kept| kept.entity.index());

        // Only what holds a value. A resource whose value was taken away keeps the entity it was
        // held on, marked as a resource's, for the next value to go on (see `restore_resources`);
        // kept as if it held one, a value given it while the game played would be left there.
        let mut resources: Vec<KeptResource> = world
            .resource_entities()
            .iter()
            .filter(|&(component, entity)| world.entity(entity).contains_id(component))
            .filter(|&(component, _)| is_games(world, component, &games))
            .map(|(component, entity)| KeptResource {
                component,
                value: value_of(
                    world,
                    world.entity(entity),
                    component,
                    registry.as_deref(),
                    &mut unkept,
                ),
            })
            .collect();
        resources.sort_unstable_by_key(|kept| kept.component);

        unkept.sort_unstable();
        unkept.dedup();

        Self {
            world: world.id(),
            entities,
            resources,
            games,
            except,
            unkept,
            restored: Restored::default(),
            changed: None,
            assets: None,
            materials: None,
        }
    }

    /// How many entities it holds.
    pub fn len(&self) -> usize {
        self.entities.len()
    }

    /// How many of the game's resources it holds the values of.
    pub fn resources(&self) -> usize {
        self.resources.iter().filter(|kept| kept.value.is_some()).count()
    }

    /// Whether it holds none.
    pub fn is_empty(&self) -> bool {
        self.entities.is_empty()
    }

    /// The components on its entities whose values it could not keep, by name, once each. A
    /// restore leaves what they hold as it is then.
    pub fn unkept(&self) -> &[String] {
        &self.unkept
    }

    /// What the last restore did; nothing, before one.
    pub fn restored(&self) -> &Restored {
        &self.restored
    }

    /// What it holds, what its last restore did and what the world last held otherwise, as JSON
    /// for the boundary: `{"entities":8,"resources":1,"unkept":[],"respawned":[[was,is]],
    /// "despawned":2,"changed":"Transform on 5v1"}`, entities as their bits and `changed` null
    /// where the world held the same or was not asked.
    pub fn report_json(&self) -> String {
        let respawned: Vec<[u64; 2]> =
            self.restored.respawned.iter().map(|(was, is)| [was.to_bits(), is.to_bits()]).collect();

        serde_json::json!({
            "entities": self.entities.len(),
            "resources": self.resources(),
            "unkept": self.unkept,
            "respawned": respawned,
            "despawned": self.restored.despawned,
            "changed": self.changed,
        })
        .to_string()
    }

    /// Puts every entity back as it was; see the module documentation.
    ///
    /// # Errors
    ///
    /// [`AbyssError::SnapshotOfAnotherWorld`] if it was taken of a different world, whose
    /// entities and component ids mean nothing in this one.
    pub fn restore(&mut self, world: &mut World) -> AbyssResult<&Restored> {
        if world.id() != self.world {
            return Err(AbyssError::SnapshotOfAnotherWorld);
        }

        let registry = world.get_resource::<AppTypeRegistry>().cloned();
        let registry = registry.as_ref().map(|registry| registry.read());
        let hierarchy = Hierarchy::of(world);

        let kept: EntityHashSet = self.entities.iter().map(|kept| kept.entity).collect();
        let newcomers: Vec<Entity> = kept_in(world, &self.except)
            .map(|found| found.id())
            .filter(|entity| !kept.contains(entity))
            .collect();
        let despawned = newcomers.len() as u32;
        let newcomers: EntityHashSet = newcomers.into_iter().collect();

        // Out from under anything about to be despawned first, since despawning takes an entity's
        // children with it - and a kept entity somebody put under a new one is still a kept one.
        for kept in &self.entities {
            let parent = world.get::<ChildOf>(kept.entity).map(ChildOf::parent);
            if parent.is_some_and(|parent| newcomers.contains(&parent)) {
                world.entity_mut(kept.entity).remove::<ChildOf>();
            }
        }

        for &entity in &newcomers {
            // One may already have gone with its parent.
            let _ = world.try_despawn(entity);
        }

        let mut respawned = EntityHashMap::default();
        for kept in &self.entities {
            if world.get_entity(kept.entity).is_err() {
                respawned.insert(kept.entity, world.spawn_empty().id());
            }
        }

        for kept in &self.entities {
            let target = respawned.get(&kept.entity).copied().unwrap_or(kept.entity);
            let returned = respawned.contains_key(&kept.entity);

            if !returned {
                forget_gains(world, kept, hierarchy);
            }

            for value in &kept.values {
                put_back(world, target, value, returned, registry.as_deref(), &respawned);
            }
        }

        rebuild_hierarchy(world, &self.entities, &respawned);
        restore_resources(world, &self.resources, &self.games, registry.as_deref());

        let mut pairs: Vec<(Entity, Entity)> = respawned.into_iter().collect();
        pairs.sort_unstable_by_key(|(was, _)| was.index());
        self.restored = Restored { respawned: pairs, despawned };

        Ok(&self.restored)
    }

    /// The first thing a world holds otherwise than this kept it, said in a few words; nothing
    /// where it holds the same: the same entities, each with the same components and values, in
    /// the same hierarchy in the same order, and the game's resources the same. What tells an
    /// editor whether a command it ran changed anything.
    ///
    /// A value is the same where reflection says it is equal, as a restore asks before writing one
    /// back; where reflection cannot say, where it reads the same. What it could not keep is not
    /// asked about, nor is a world it was not taken of, which holds otherwise by every measure.
    pub fn changed(&self, world: &World) -> Option<String> {
        if world.id() != self.world {
            return Some("another world".to_owned());
        }

        let mut now: Vec<EntityRef<'_>> = kept_in(world, &self.except).collect();
        if now.len() != self.entities.len() {
            return Some(format!(
                "entities: {}, where there were {}",
                now.len(),
                self.entities.len()
            ));
        }
        now.sort_unstable_by_key(|found| found.id().index());

        for (found, kept) in now.iter().zip(&self.entities) {
            if let Some(changed) = entity_changed(world, *found, kept) {
                return Some(changed);
            }
        }

        resources_changed(world, &self.resources, &self.games)
    }
}

/// What of one entity is otherwise than it was kept, if anything; see [`Snapshot::changed`].
fn entity_changed(world: &World, found: EntityRef<'_>, kept: &Kept) -> Option<String> {
    if found.id() != kept.entity {
        return Some(format!("{} in place of {}", found.id(), kept.entity));
    }

    let mut components: Vec<ComponentId> = found.archetype().components().to_vec();
    components.sort_unstable();
    if components != kept.components {
        return Some(format!("what {} carries", kept.entity));
    }

    let children = found.get::<Children>().map_or(&[][..], |now| &now[..]);
    if found.get::<ChildOf>().map(ChildOf::parent) != kept.parent || children != &kept.children[..]
    {
        return Some(format!("where {} is in the hierarchy", kept.entity));
    }

    kept.values
        .iter()
        .find(|value| !same(found, value))
        .map(|value| format!("{} on {}", name_of(world, value), kept.entity))
}

/// What of the game's resources is otherwise than it was kept, if anything; see
/// [`Snapshot::changed`].
fn resources_changed(
    world: &World,
    resources: &[KeptResource],
    games: &[String],
) -> Option<String> {
    let mut now: Vec<ComponentId> = world
        .resource_entities()
        .iter()
        .filter(|&(component, entity)| world.entity(entity).contains_id(component))
        .filter(|&(component, _)| is_games(world, component, games))
        .map(|(component, _)| component)
        .collect();
    now.sort_unstable();
    if !now.iter().eq(resources.iter().map(|kept| &kept.component)) {
        return Some("which of the game's resources there are".to_owned());
    }

    resources.iter().find_map(|kept| {
        let value = kept.value.as_ref()?;
        let entity = world.resource_entities().get(kept.component)?;
        (!same(world.entity(entity), value)).then(|| name_of(world, value))
    })
}

/// Whether what an entity holds now is a value as it was kept.
fn same(found: EntityRef<'_>, value: &Value) -> bool {
    match value {
        Value::Reflected { reflect, value } => reflect.reflect(found).is_some_and(|now| {
            now.reflect_partial_eq(value.as_partial_reflect()).unwrap_or_else(|| {
                format!("{now:?}") == format!("{:?}", value.as_partial_reflect())
            })
        }),
        Value::Bytes { component, bytes, .. } => found.get_by_id(*component).is_ok_and(|now| {
            // SAFETY: the pointer is to a live value of this component, which is as long as the
            // bytes read from one when it was kept, and nothing writes to the world while `found`
            // borrows it.
            unsafe { core::slice::from_raw_parts(now.as_ptr(), bytes.len()) == &bytes[..] }
        }),
        Value::List { component, items, .. } => found.get_by_id(*component).is_ok_and(|now| {
            // SAFETY: kept as a list, whose value is a header.
            unsafe { now.deref::<crate::list::ListHeader>() }.items() == &items[..]
        }),
    }
}

/// What a kept value is of, by its component's short name.
fn name_of(world: &World, value: &Value) -> String {
    let component = match value {
        Value::Reflected { value, .. } => {
            return value.get_represented_type_info().map_or_else(
                || value.reflect_short_type_path().to_owned(),
                |info| info.type_path_table().short_path().to_owned(),
            );
        }
        Value::Bytes { component, .. } | Value::List { component, .. } => *component,
    };

    world
        .components()
        .get_info(component)
        .map_or_else(|| "a component".to_owned(), |info| info.name().shortname().to_string())
}

/// One entity and everything under it, taken out of a world and kept to be put back; see the
/// module's *What a delete keeps*.
pub struct Taken {
    world: WorldId,
    /// The entity taken first, then what is under it, each before its children.
    entities: Vec<Kept>,
    unkept: Vec<String>,
}

impl Taken {
    /// Keeps `root` and everything under it, and despawns them. Returns where `root` was, which
    /// is where putting it back puts it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is not there, and
    /// [`AbyssError::InvalidPlacement`] for the engine's own, which nobody takes out of the world.
    /// Nothing is taken then.
    pub fn take(world: &mut World, root: Entity) -> AbyssResult<(Self, crate::order::Placement)> {
        let (taken, was) = Self::keep(world, root)?;

        // What is under it goes with it: a parent's children are spawned linked to it.
        world.despawn(root);

        Ok((taken, was))
    }

    /// Keeps `root` and everything under it as [`take`](Self::take) does, and leaves them where
    /// they are: what [`put_back`](Self::put_back) then spawns is a copy of them; see the module's
    /// *What a duplicate copies*. Returns where `root` is.
    ///
    /// # Errors
    ///
    /// As [`take`](Self::take): the engine's own is not kept, nor copied.
    pub fn keep(world: &World, root: Entity) -> AbyssResult<(Self, crate::order::Placement)> {
        let found =
            world.get_entity(root).map_err(|_| AbyssError::EntityNotFound(root.to_bits()))?;
        if crate::inspect::is_engine(&found) {
            return Err(AbyssError::InvalidPlacement(format!(
                "entity {} is the engine's own, which nobody takes out of the world or copies",
                root.to_bits()
            )));
        }

        let was = crate::order::placement(world, root)
            .ok_or(AbyssError::EntityNotFound(root.to_bits()))?;

        let registry = world.get_resource::<AppTypeRegistry>().cloned();
        let hierarchy = Hierarchy::of(world);
        let mut unkept = Vec::new();
        let mut entities = Vec::new();

        {
            let registry = registry.as_ref().map(|registry| registry.read());
            let mut stack = vec![root];

            while let Some(entity) = stack.pop() {
                let Ok(found) = world.get_entity(entity) else {
                    continue;
                };

                let kept = keep(world, found, registry.as_deref(), hierarchy, &mut unkept);
                stack.extend(kept.children.iter().rev());
                entities.push(kept);
            }
        }

        unkept.sort_unstable();
        unkept.dedup();

        Ok((Self { world: world.id(), entities, unkept }, was))
    }

    /// Spawns each again, with every value it had, and what was under what under it again, in the
    /// order it was; the first, which was taken, has no parent, which is the caller's to give it.
    /// An entity inside one value that was taken with it is the one it is now.
    ///
    /// Keeps what it holds, so what is put back and taken again can be put back again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::SnapshotOfAnotherWorld`] if it was taken from a different world.
    pub fn put_back(&self, world: &mut World) -> AbyssResult<Vec<(Entity, Entity)>> {
        if world.id() != self.world {
            return Err(AbyssError::SnapshotOfAnotherWorld);
        }

        let registry = world.get_resource::<AppTypeRegistry>().cloned();
        let registry = registry.as_ref().map(|registry| registry.read());

        let mut respawned = EntityHashMap::default();
        for kept in &self.entities {
            respawned.insert(kept.entity, world.spawn_empty().id());
        }

        for kept in &self.entities {
            let target = respawned[&kept.entity];
            for value in &kept.values {
                put_back(world, target, value, true, registry.as_deref(), &respawned);
            }
        }

        for kept in &self.entities {
            let parent = respawned[&kept.entity];
            for child in &kept.children {
                if let Some(&child) = respawned.get(child) {
                    world.entity_mut(child).insert(ChildOf(parent));
                }
            }
        }

        // Switched off by a parent it has not been given back yet: giving it one settles it again.
        if let Some(first) = self.entities.first() {
            crate::active::settle_tree(world, respawned[&first.entity]);
        }

        Ok(self.entities.iter().map(|kept| (kept.entity, respawned[&kept.entity])).collect())
    }

    /// How many entities it holds.
    pub fn len(&self) -> usize {
        self.entities.len()
    }

    /// Whether it holds none, which it never does.
    pub fn is_empty(&self) -> bool {
        self.entities.is_empty()
    }

    /// The components on its entities whose values it could not keep, by name, once each: they do
    /// not come back.
    pub fn unkept(&self) -> &[String] {
        &self.unkept
    }

    /// Every component its entities carried, once each, in order: what a caller that names
    /// components by id needs to know it holds.
    pub fn components(&self) -> Vec<ComponentId> {
        let mut all: Vec<ComponentId> =
            self.entities.iter().flat_map(|kept| kept.components.iter().copied()).collect();
        all.sort_unstable();
        all.dedup();
        all
    }

    /// What it holds, as JSON for the boundary: `{"unkept":["Owning"],"components":[3,17]}`.
    pub fn report_json(&self) -> String {
        let components: Vec<usize> =
            self.components().into_iter().map(ComponentId::index).collect();
        serde_json::json!({ "unkept": self.unkept, "components": components }).to_string()
    }
}

/// The ids of `ChildOf` and `Children` in one world, which are kept apart from everything else.
#[derive(Clone, Copy)]
struct Hierarchy {
    child_of: Option<ComponentId>,
    children: Option<ComponentId>,
}

impl Hierarchy {
    fn of(world: &World) -> Self {
        Self {
            child_of: world.component_id::<ChildOf>(),
            children: world.component_id::<Children>(),
        }
    }

    fn contains(self, component: ComponentId) -> bool {
        self.child_of == Some(component) || self.children == Some(component)
    }
}

/// Every entity a snapshot is about: all of them but the engine's own, a game's interface and
/// those named.
///
/// A document's entities are its interface's to make and take away (`crate::ui`): shown as a
/// preview while the game is edited, kept as the game plays, and taken away as it stops, so a
/// snapshot neither keeps nor despawns them.
fn kept_in<'w>(world: &'w World, except: &EntityHashSet) -> impl Iterator<Item = EntityRef<'w>> {
    world.iter_entities().filter(move |found| {
        !except.contains(&found.id())
            && !crate::inspect::is_engine(found)
            && !found.contains::<crate::ui::DocumentPart>()
    })
}

/// What one entity holds, kept.
fn keep(
    world: &World,
    found: EntityRef<'_>,
    registry: Option<&TypeRegistry>,
    hierarchy: Hierarchy,
    unkept: &mut Vec<String>,
) -> Kept {
    let mut components: Vec<ComponentId> = found.archetype().components().to_vec();
    components.sort_unstable();

    // Put back each after what it requires, which is there then with its own value rather than
    // made up to be written over. Bevy keeps what one requires with what that requires in turn
    // (bevy_ecs 0.20.1, `src/component/required.rs:126-134`), so one requires more than anything
    // it requires. A camera's render graph requires nothing and comes before the camera, which
    // Bevy says is missing one as a camera arrives without (bevy_render 0.20.1,
    // `src/camera.rs:120-125`): what a game despawned came back on Stop saying so.
    let mut order = components.clone();
    order.sort_by_key(|&component| {
        world
            .components()
            .get_info(component)
            .map_or(0, |info| info.required_components().iter_ids().count())
    });

    let mut values = Vec::new();

    for &component in &order {
        let Some(info) = world.components().get_info(component) else {
            continue;
        };

        // Nor what bevy_flair keeps of an element's styles, which it makes again as the element is
        // given what it styles, and refuses to be given twice: a type name put back over the one an
        // element's `Text` gave it panics (bevy_flair_style 0.8.1, `src/components.rs:385-397`).
        if hierarchy.contains(component)
            || matches!(info.clone_behavior(), ComponentCloneBehavior::Ignore)
            || matches!(
                info.relationship_accessor(),
                Some(RelationshipAccessor::RelationshipTarget { .. })
            )
            || crate::computed::is_flairs(&info.name().to_string())
        {
            continue;
        }

        if let Some(value) = value_of(world, found, component, registry, unkept) {
            values.push(value);
        }
    }

    Kept {
        entity: found.id(),
        components,
        values,
        parent: found.get::<ChildOf>().map(ChildOf::parent),
        children: found.get::<Children>().map(|children| children.to_vec()).unwrap_or_default(),
    }
}

/// One component's value on one entity, kept the first of the three ways the module's *How a value
/// is kept* lists that it can be; nothing, and its name in `unkept`, if none of them can.
fn value_of(
    world: &World,
    found: EntityRef<'_>,
    component: ComponentId,
    registry: Option<&TypeRegistry>,
    unkept: &mut Vec<String>,
) -> Option<Value> {
    let info = world.components().get_info(component)?;

    let reflected = info
        .type_id()
        .and_then(|type_id| registry?.get(type_id))
        .and_then(|registration| registration.data::<ReflectComponent>());

    if let Some(reflect) = reflected {
        let value = reflect.reflect(found)?;
        return Some(Value::Reflected { reflect: reflect.clone(), value: copy_of(value)? });
    }

    // Before a value with nothing to drop, which a list is not: its header owns its items.
    if crate::list::is_list(world, component) {
        let items = crate::list::header(world, found.id(), component).ok()?.items().to_vec();
        let _texts = crate::text::pin_in_items(world, component, &items);
        return Some(Value::List { component, items, _texts });
    }

    if info.drop().is_none() {
        let size = info.layout().size();
        let value = found.get_by_id(component).ok()?;
        // SAFETY: the pointer is to a live value of this component, which is `size` bytes long,
        // and nothing writes to the world while `found` borrows it.
        let bytes = unsafe { core::slice::from_raw_parts(value.as_ptr(), size) };
        let _texts = crate::text::pin_in(world, component, bytes);
        return Some(Value::Bytes { component, bytes: bytes.to_vec(), _texts });
    }

    // What Bevy works out is not worth a word when it cannot be copied: Bevy makes it again, as a
    // scene that leaves it out relies on too (`crate::computed`). A camera's `Clusters` is the one
    // there is, which every camera a scene brings carries.
    if !crate::computed::is_computed(world, component) {
        unkept.push(info.name().shortname().to_string());
    }

    None
}

/// A copy of a reflected value: of its own type where reflection can clone it, and otherwise in
/// the dynamic form reflection describes any value with - a type with a field reflection is told
/// to ignore has no clone. Both are what putting a value back takes: applying one writes it field
/// by field, and inserting one makes a value of the type from it first
/// (`from_reflect_with_fallback`, bevy_ecs 0.20.1, `src/reflect/mod.rs:92-108`). None where neither
/// can be made: Bevy 0.20 refuses a dynamic copy of a value with a field it cannot copy.
fn copy_of(value: &dyn Reflect) -> Option<Box<dyn PartialReflect>> {
    match value.reflect_clone() {
        Ok(copy) => Some(copy.into_partial_reflect()),
        Err(_) => value.to_dynamic().ok(),
    }
}

/// Takes off whatever a kept entity gained since, bar the hierarchy, which is rebuilt.
fn forget_gains(world: &mut World, kept: &Kept, hierarchy: Hierarchy) {
    let Ok(found) = world.get_entity(kept.entity) else {
        return;
    };

    let gained: Vec<ComponentId> = found
        .archetype()
        .components()
        .iter()
        .copied()
        .filter(|component| kept.components.binary_search(component).is_err())
        .filter(|&component| !hierarchy.contains(component))
        .collect();

    if !gained.is_empty() {
        world.entity_mut(kept.entity).remove_by_ids(&gained);
    }
}

/// Maps an entity that went and came back to its new id, and every other to itself - the engine's
/// own included, which a camera's target window is.
struct Respawned<'a>(&'a EntityHashMap<Entity>);

impl EntityMapper for Respawned<'_> {
    fn get_mapped(&mut self, source: Entity) -> Entity {
        self.0.get(&source).copied().unwrap_or(source)
    }

    fn set_mapped(&mut self, _source: Entity, _target: Entity) {}
}

/// Puts one value back, unless it is what is there already.
fn put_back(
    world: &mut World,
    entity: Entity,
    value: &Value,
    returned: bool,
    registry: Option<&TypeRegistry>,
    respawned: &EntityHashMap<Entity>,
) {
    match value {
        Value::Reflected { reflect, value } => {
            let Some(registry) = registry else {
                return;
            };

            if !returned
                && reflect
                    .reflect(world.entity(entity))
                    .and_then(|now| now.reflect_partial_eq(value.as_partial_reflect()))
                    == Some(true)
            {
                return;
            }

            // Hooks run: a relationship other than the hierarchy has to be recorded on its target
            // as it is put back, since its target's list was not kept.
            reflect.apply_or_insert_mapped(
                &mut world.entity_mut(entity),
                value.as_partial_reflect(),
                registry,
                &mut Respawned(respawned),
                RelationshipHookMode::Run,
            );
        }
        Value::Bytes { component, bytes, .. } => put_bytes(world, entity, *component, bytes),
        Value::List { component, items, .. } => put_list(world, entity, *component, items),
    }
}

/// Gives an entity's list the items it held, or a list of them to an entity that lost it.
fn put_list(world: &mut World, entity: Entity, component: ComponentId, items: &[u8]) {
    if let Ok(now) = crate::list::header_mut(world, entity, component) {
        if now.items() != items {
            // Items read out of a list of the same component, so whole ones.
            let _ = now.set(items);
        }
        return;
    }

    let Some(item) = crate::list::item_of(world, component) else {
        return;
    };
    let mut header = item.empty();
    if header.set(items).is_ok() {
        let _ = crate::list::insert(world, entity, component, header);
    }
}

/// Writes a plain value over what is there, or gives it back to an entity that lost it.
pub(crate) fn put_bytes(world: &mut World, entity: Entity, component: ComponentId, bytes: &[u8]) {
    let mut found = world.entity_mut(entity);

    if let Ok(mut current) = found.get_mut_by_id(component) {
        // SAFETY: `current` is the entity's value of this component, `bytes.len()` long because it
        // was read from a value of the same component, and nothing else can see it while it is
        // borrowed mutably here.
        let now = unsafe { core::slice::from_raw_parts(current.as_ref().as_ptr(), bytes.len()) };
        if now != bytes {
            // SAFETY: as above.
            unsafe {
                core::ptr::copy_nonoverlapping(
                    bytes.as_ptr(),
                    current.as_mut().as_ptr(),
                    bytes.len(),
                );
            }
        }
        return;
    }

    let layout: Layout = found
        .world()
        .components()
        .get_info(component)
        .map_or_else(Layout::new::<()>, |info| info.layout());
    let value = crate::world::OwnedValue::holding(layout, bytes);

    // SAFETY: `value` is a value of this component's layout holding bytes read from one, and a
    // component with nothing to drop is any bytes of its layout.
    unsafe { found.insert_by_id(component, value.owning_ptr()) };
}

/// Whether a resource is the game's; see the module's *A game's resources*.
fn is_games(world: &World, component: ComponentId, games: &[String]) -> bool {
    let Some(info) = world.components().get_info(component) else {
        return false;
    };

    // Declared from C#, which has no Rust type, and which only a game does.
    let Some(type_id) = info.type_id() else {
        return true;
    };
    if type_id == core::any::TypeId::of::<bevy_camera::ClearColor>() {
        return true;
    }

    let name = info.name().to_string();
    games
        .iter()
        .any(|game| name.strip_prefix(game.as_str()).is_some_and(|rest| rest.starts_with("::")))
}

/// Puts the game's resources back as they were: what it made since taken away, what it took away
/// given back, and what it changed written back.
fn restore_resources(
    world: &mut World,
    resources: &[KeptResource],
    games: &[String],
    registry: Option<&TypeRegistry>,
) {
    let made: Vec<ComponentId> = world
        .resource_entities()
        .iter()
        .map(|(component, _)| component)
        .filter(|component| {
            resources.binary_search_by_key(component, |kept| kept.component).is_err()
        })
        .filter(|&component| is_games(world, component, games))
        .collect();

    for component in made {
        world.remove_resource_by_id(component);
    }

    // A resource taken away keeps the entity it was held on, marked as a resource's, for the next
    // insertion to reuse (bevy_ecs 0.20.1, `src/world/mod.rs:3819-3829`), so a value goes back
    // where it was whether or not the game took it away. The entity itself does not go: Bevy
    // refuses that as it happens, its hook for the marker leaving asking for the value to be taken
    // off an entity already gone (`src/resource.rs:184-210`).
    let unmapped = EntityHashMap::default();
    for kept in resources {
        if let Some(value) = &kept.value
            && let Some(entity) = world.resource_entities().get(kept.component)
        {
            put_back(world, entity, value, false, registry, &unmapped);
        }
    }
}

/// Puts the hierarchy back as it was, sibling order included, if anything in it moved.
fn rebuild_hierarchy(world: &mut World, entities: &[Kept], respawned: &EntityHashMap<Entity>) {
    let map = |entity: Entity| respawned.get(&entity).copied().unwrap_or(entity);

    let as_it_was = entities.iter().all(|kept| {
        let found = world.entity(map(kept.entity));
        let children: Vec<Entity> = kept.children.iter().copied().map(map).collect();

        found.get::<ChildOf>().map(ChildOf::parent) == kept.parent.map(map)
            && found.get::<Children>().map_or(&[][..], |now| &now[..]) == &children[..]
    });

    if as_it_was {
        return;
    }

    for kept in entities {
        let entity = map(kept.entity);
        if world.entity(entity).contains::<ChildOf>() {
            world.entity_mut(entity).remove::<ChildOf>();
        }
    }

    // Each parent's children in the order they were in, which is the order they are put back in.
    let ours: EntityHashSet = entities.iter().map(|kept| kept.entity).collect();
    let mut placed = EntityHashSet::default();

    for kept in entities {
        for &child in kept.children.iter().filter(|&&child| ours.contains(&child)) {
            world.entity_mut(map(child)).insert(ChildOf(map(kept.entity)));
            placed.insert(child);
        }
    }

    // And any whose parent is not one of ours: the engine's, say.
    for kept in entities {
        if let Some(parent) = kept.parent.filter(|_| !placed.contains(&kept.entity))
            && world.get_entity(map(parent)).is_ok()
        {
            world.entity_mut(map(kept.entity)).insert(ChildOf(map(parent)));
        }
    }
}

impl crate::world::AbyssWorld {
    /// Keeps what every entity holds, except the engine's own and the ones named; see [`Snapshot`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id in `except` that is not one, and as
    /// [`try_bevy_world`](Self::try_bevy_world).
    pub fn snapshot(&self, except: &[u64]) -> AbyssResult<Snapshot> {
        let except =
            except.iter().map(|&bits| entity_of(bits)).collect::<AbyssResult<Vec<Entity>>>()?;

        let mut snapshot = Snapshot::take(self.try_bevy_world()?, &except, &crate::game::crates());
        snapshot.assets = Some(self.assets().holds());
        Ok(snapshot)
    }

    /// [`snapshot`](Self::snapshot), and a copy of every material the world holds besides: what an
    /// editor keeps as a game begins to play, so that what the game did to a material is put back
    /// when it stops; see `crate::asset::played`. An undo's snapshot keeps none, as no command
    /// changes a material's values.
    ///
    /// # Errors
    ///
    /// As [`snapshot`](Self::snapshot).
    pub fn snapshot_for_play(&self, except: &[u64]) -> AbyssResult<Snapshot> {
        let mut snapshot = self.snapshot(except)?;
        snapshot.materials = Some(self.assets().material_copies(self.try_bevy_world()?));
        Ok(snapshot)
    }

    /// Puts every entity back as a snapshot of this world has it, and holds the asset ids it held;
    /// see [`Snapshot::restore`] and the module's *What assets the world keeps*.
    ///
    /// # Errors
    ///
    /// As [`Snapshot::restore`] and [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn restore(&mut self, snapshot: &mut Snapshot) -> AbyssResult<Restored> {
        let restored = snapshot.restore(self.try_bevy_world_mut()?)?.clone();

        self.with_registry(|world, registry| {
            if let Some(holds) = &snapshot.assets {
                registry.restore_holds(holds);
            }
            // A material file that became another material since is drawn as it is now.
            registry.follow_replaced(world);
            // And what the game did to a material as it played is undone, its tweens of them
            // stopped first, which would go on moving the material put back.
            if let Some(copies) = &snapshot.materials {
                crate::tween::stop_every_material(world);
                // And what clips wrote into them, which would go back into the copies they made.
                crate::animation::material::forget(world);
                registry.put_back_materials(world, copies);
            }
            Ok(())
        })?;

        // Entities came and went and components with them, so every chunk pointer is stale.
        self.invalidate();
        Ok(restored)
    }

    /// Whether this world holds anything otherwise than a snapshot of it kept it, and what first,
    /// which the snapshot's report then says; see [`Snapshot::changed`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    pub fn snapshot_changed(&self, snapshot: &mut Snapshot) -> AbyssResult<bool> {
        snapshot.changed = snapshot.changed(self.try_bevy_world()?);
        Ok(snapshot.changed.is_some())
    }

    /// Takes an entity and everything under it out of the world, kept under `token` to be put
    /// back; see [`Taken`]. Returns where it was, as `(parent, before)` with zero for none, and how
    /// many entities went. Keeping under a token already used replaces what was kept there: a redo
    /// takes them again.
    ///
    /// # Errors
    ///
    /// As [`Taken::take`], and [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn take_entities(&mut self, entity: u64, token: u64) -> AbyssResult<(u64, u64, u32)> {
        let entity = entity_of(entity)?;
        let (taken, was) = Taken::take(self.try_bevy_world_mut()?, entity)?;
        let count = taken.len() as u32;

        self.taken.insert(token, taken);
        self.invalidate();

        let bits = |entity: Option<Entity>| entity.map_or(0, Entity::to_bits);
        Ok((bits(was.parent), bits(was.before), count))
    }

    /// Keeps an entity and everything under it under `token` as
    /// [`take_entities`](Self::take_entities) does, and leaves them in the world, so that putting
    /// them back makes a copy; see the module's *What a duplicate copies*. Returns what
    /// `take_entities` does.
    ///
    /// # Errors
    ///
    /// As [`take_entities`](Self::take_entities).
    pub fn keep_entities(&mut self, entity: u64, token: u64) -> AbyssResult<(u64, u64, u32)> {
        let entity = entity_of(entity)?;
        let (kept, was) = Taken::keep(self.try_bevy_world()?, entity)?;
        let count = kept.len() as u32;

        self.taken.insert(token, kept);

        let bits = |entity: Option<Entity>| entity.map_or(0, Entity::to_bits);
        Ok((bits(was.parent), bits(was.before), count))
    }

    /// Lets go of what is kept under `token`, and of the assets its values held with it. Returns
    /// whether anything was kept there.
    pub fn forget_entities(&mut self, token: u64) -> bool {
        self.taken.remove(&token).is_some()
    }

    /// Puts back what [`take_entities`](Self::take_entities) kept under `token`, each as a new
    /// entity, and keeps it for next time. Returns each as `(was, is)`, the one taken first, which
    /// has no parent until it is given one; nothing for a token nothing is kept under.
    ///
    /// # Errors
    ///
    /// As [`Taken::put_back`].
    pub fn put_back_entities(&mut self, token: u64) -> AbyssResult<Vec<(u64, u64)>> {
        let Some(taken) = self.taken.remove(&token) else {
            return Ok(Vec::new());
        };

        let back = self.try_bevy_world_mut().and_then(|world| taken.put_back(world));
        self.taken.insert(token, taken);
        let back = back?;
        self.follow_replaced_materials();

        self.invalidate();
        Ok(back.into_iter().map(|(was, is)| (was.to_bits(), is.to_bits())).collect())
    }

    /// How many entities are kept under `token`: none for a token nothing is kept under.
    pub fn taken_count(&self, token: u64) -> u32 {
        self.taken.get(&token).map_or(0, |taken| taken.len() as u32)
    }

    /// The components whose values could not be kept with what is under `token`; see
    /// [`Taken::unkept`].
    pub fn taken_unkept(&self, token: u64) -> &[String] {
        self.taken.get(&token).map_or(&[], Taken::unkept)
    }

    /// What is kept under `token`, as [`Taken::report_json`] writes it; nothing for a token nothing
    /// is kept under.
    pub fn taken_report(&self, token: u64) -> String {
        self.taken.get(&token).map_or_else(
            || serde_json::json!({ "unkept": [], "components": [] }).to_string(),
            Taken::report_json,
        )
    }
}

#[cfg(test)]
mod tests {
    use bevy_ecs::name::Name;
    use bevy_transform::components::Transform;

    use super::*;
    use crate::AbyssWorld;
    use crate::ComponentSpec;
    use crate::engine::EngineOwned;

    /// A world with a parent and two children, one carrying a component declared from C#.
    struct Scene {
        world: AbyssWorld,
        parent: Entity,
        first: Entity,
        second: Entity,
        speed: ComponentId,
    }

    fn scene() -> Scene {
        let mut world = AbyssWorld::new();
        let speed = ComponentId::new(
            world.register_component(&ComponentSpec::new("Speed", 4, 4)).unwrap() as usize,
        );

        let bevy = world.bevy_world_mut();
        let parent = bevy.spawn((Name::new("Parent"), Transform::from_xyz(1.0, 2.0, 3.0))).id();
        let first = bevy.spawn((Name::new("First"), Transform::default(), ChildOf(parent))).id();
        let second = bevy.spawn((Name::new("Second"), Transform::default(), ChildOf(parent))).id();

        let mut speed_value = crate::world::OwnedValue::holding(
            Layout::from_size_align(4, 4).unwrap(),
            &7.5_f32.to_ne_bytes(),
        );
        // SAFETY: four bytes of a registered four-byte, four-aligned plain component.
        unsafe { bevy.entity_mut(first).insert_by_id(speed, speed_value.owning_ptr()) };
        let _ = &mut speed_value;

        Scene { world, parent, first, second, speed }
    }

    fn speed_of(world: &AbyssWorld, entity: Entity, component: ComponentId) -> Option<f32> {
        let found = world.bevy_world().entity(entity);
        let value = found.get_by_id(component).ok()?;
        // SAFETY: a four-byte component written as an `f32`.
        Some(unsafe { value.as_ptr().cast::<f32>().read_unaligned() })
    }

    fn children(world: &AbyssWorld, parent: Entity) -> Vec<Entity> {
        world.bevy_world().get::<Children>(parent).map(|c| c.to_vec()).unwrap_or_default()
    }

    /// A value that cannot be copied is said by name, unless Bevy works it out: a camera's
    /// `Clusters` is neither reflected nor plain, and Bevy makes it again, so Play said so at every
    /// press for nothing once scenes brought cameras.
    #[test]
    fn what_bevy_works_out_is_not_said_when_it_cannot_be_kept() {
        #[derive(bevy_ecs::component::Component)]
        struct Owning(#[expect(dead_code, reason = "held to own something")] Vec<u8>);

        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        bevy.spawn(bevy_light::cluster::Clusters::default());
        bevy.spawn(Owning(vec![1]));

        let snapshot = world.snapshot(&[]).unwrap();
        assert_eq!(snapshot.unkept(), ["Owning"]);
    }

    #[test]
    fn values_come_back_onto_the_same_entities() {
        let Scene { mut world, parent, first, speed, .. } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();
        assert!(snapshot.unkept().is_empty(), "{:?}", snapshot.unkept());

        let bevy = world.bevy_world_mut();
        bevy.get_mut::<Transform>(parent).unwrap().translation.x = 99.0;
        bevy.entity_mut(parent).insert(Name::new("Renamed"));
        // SAFETY: the C# component is four bytes, written as an `f32`.
        unsafe {
            let mut value = bevy.entity_mut(first).into_mut_by_id(speed).unwrap();
            value.as_mut().as_ptr().cast::<f32>().write_unaligned(0.25);
        }

        let restored = world.restore(&mut snapshot).unwrap();

        assert_eq!(restored, Restored::default(), "nothing came or went");
        let bevy = world.bevy_world();
        assert_eq!(bevy.get::<Transform>(parent).unwrap().translation.x, 1.0);
        assert_eq!(bevy.get::<Name>(parent).unwrap().as_str(), "Parent");
        assert_eq!(speed_of(&world, first, speed), Some(7.5));
    }

    /// A world holds what a snapshot kept until something changes, and each kind of change is said:
    /// a value, a C# component's bytes, what an entity carries, where it is in the hierarchy, an
    /// entity that appeared, and the game's resource; put back, it holds the same again.
    #[test]
    fn a_world_holds_what_was_kept_until_something_changes() {
        let Scene { mut world, parent, first, second, speed } = scene();
        with_reflection(&mut world);
        world.bevy_world_mut().insert_resource(game::Score(3));
        let mut snapshot = Snapshot::take(world.bevy_world(), &[], &[GAME]);
        assert_eq!(snapshot.changed(world.bevy_world()), None, "nothing done yet");

        type Change = (&'static str, Box<dyn Fn(&mut World)>);
        let changes: [Change; 7] = [
            (
                "Transform on",
                Box::new(move |bevy| {
                    bevy.get_mut::<Transform>(parent).unwrap().translation.x = 9.0
                }),
            ),
            (
                "Name on",
                Box::new(move |bevy| {
                    bevy.entity_mut(second).insert(Name::new("Renamed"));
                }),
            ),
            (
                "Speed on",
                Box::new(move |bevy| {
                    // SAFETY: the C# component is four bytes, written as an `f32`.
                    unsafe {
                        let mut value = bevy.entity_mut(first).into_mut_by_id(speed).unwrap();
                        value.as_mut().as_ptr().cast::<f32>().write_unaligned(0.25);
                    }
                }),
            ),
            (
                "what",
                Box::new(move |bevy| {
                    bevy.entity_mut(first).remove_by_id(speed);
                }),
            ),
            (
                "where",
                Box::new(move |bevy| {
                    bevy.entity_mut(second).remove::<ChildOf>();
                }),
            ),
            (
                "entities",
                Box::new(|bevy| {
                    bevy.spawn(Name::new("Newcomer"));
                }),
            ),
            ("Score", Box::new(|bevy| bevy.resource_mut::<game::Score>().0 = 40)),
        ];

        for (said, change) in changes {
            change(world.bevy_world_mut());
            let changed = snapshot.changed(world.bevy_world()).unwrap_or_default();
            assert!(changed.starts_with(said), "{said}: said {changed:?}");

            world.restore(&mut snapshot).unwrap();
            assert_eq!(snapshot.changed(world.bevy_world()), None, "{said}: put back");
        }

        // A value written again as it was is no change.
        world.bevy_world_mut().get_mut::<Transform>(parent).unwrap().translation.x = 1.0;
        assert_eq!(snapshot.changed(world.bevy_world()), None);

        let other = AbyssWorld::new();
        assert_eq!(snapshot.changed(other.bevy_world()).as_deref(), Some("another world"));
    }

    #[test]
    fn what_was_gained_goes_and_what_was_lost_comes_back() {
        let Scene { mut world, parent, first, speed, .. } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();

        world.bevy_world_mut().entity_mut(first).remove_by_id(speed);
        world.bevy_world_mut().entity_mut(parent).insert(bevy_ecs::entity_disabling::Disabled);

        world.restore(&mut snapshot).unwrap();

        assert_eq!(speed_of(&world, first, speed), Some(7.5), "given back, as it was");
        assert!(
            !world.bevy_world().entity(parent).contains::<bevy_ecs::entity_disabling::Disabled>()
        );
    }

    #[test]
    fn what_appeared_goes_and_what_went_comes_back_under_its_parent_in_its_place() {
        let Scene { mut world, parent, first, second, speed } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();

        let bevy = world.bevy_world_mut();
        let bullet = bevy.spawn((Name::new("Bullet"), Transform::default())).id();
        let spark = bevy.spawn((Transform::default(), ChildOf(parent))).id();
        bevy.despawn(first);

        let restored = world.restore(&mut snapshot).unwrap();

        assert_eq!(restored.despawned, 2);
        let [(was, is)] = restored.respawned[..] else {
            panic!("one entity came back: {restored:?}");
        };
        assert_eq!(was, first);

        let bevy = world.bevy_world();
        assert!(bevy.get_entity(bullet).is_err() && bevy.get_entity(spark).is_err());
        assert_eq!(bevy.get::<Name>(is).unwrap().as_str(), "First");
        assert_eq!(speed_of(&world, is, speed), Some(7.5));
        assert_eq!(children(&world, parent), [is, second], "first again, as it was");
    }

    #[test]
    fn a_kept_entity_put_under_a_new_one_is_not_taken_with_it() {
        let Scene { mut world, parent, first, second, .. } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();

        let bevy = world.bevy_world_mut();
        let holder = bevy.spawn(Transform::default()).id();
        bevy.entity_mut(second).insert(ChildOf(holder));

        world.restore(&mut snapshot).unwrap();

        let bevy = world.bevy_world();
        assert!(bevy.get_entity(holder).is_err());
        assert!(bevy.get_entity(second).is_ok(), "the kept child survived its new parent");
        assert_eq!(children(&world, parent), [first, second]);
    }

    #[test]
    fn a_reordered_hierarchy_comes_back_in_order() {
        let Scene { mut world, parent, first, second, .. } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();

        // First out and back in, which puts it last.
        let bevy = world.bevy_world_mut();
        bevy.entity_mut(first).remove::<ChildOf>();
        bevy.entity_mut(first).insert(ChildOf(parent));
        assert_eq!(children(&world, parent), [second, first]);

        world.restore(&mut snapshot).unwrap();

        assert_eq!(children(&world, parent), [first, second]);
    }

    #[test]
    fn the_engine_s_entities_and_the_ones_named_are_left_alone() {
        let Scene { mut world, parent, .. } = scene();
        let mut snapshot = world.snapshot(&[parent.to_bits()]).unwrap();

        let bevy = world.bevy_world_mut();
        let window = bevy.spawn(EngineOwned).id();
        bevy.get_mut::<Transform>(parent).unwrap().translation.x = 99.0;

        let restored = world.restore(&mut snapshot).unwrap();

        assert_eq!(restored.despawned, 0, "the engine's new entity is the engine's");
        let bevy = world.bevy_world();
        assert!(bevy.get_entity(window).is_ok());
        assert_eq!(bevy.get::<Transform>(parent).unwrap().translation.x, 99.0);
    }

    /// A game's interface is its own: a document's entities are neither kept - so what one holds
    /// that could not be is not said - nor despawned as newcomers.
    #[test]
    fn a_document_s_entities_are_the_interface_s() {
        #[derive(bevy_ecs::component::Component)]
        struct Owning(#[allow(dead_code, reason = "held, never read")] String);

        let Scene { mut world, .. } = scene();
        let bevy = world.bevy_world_mut();
        let shown = bevy.spawn(Owning(String::new())).id();
        bevy.entity_mut(shown).insert(crate::ui::DocumentPart { root: shown });
        let mut snapshot = world.snapshot(&[]).unwrap();
        assert!(snapshot.unkept().is_empty(), "{:?}", snapshot.unkept());

        let bevy = world.bevy_world_mut();
        let later = bevy.spawn_empty().id();
        bevy.entity_mut(later).insert(crate::ui::DocumentPart { root: later });
        let restored = world.restore(&mut snapshot).unwrap();

        assert_eq!(restored.despawned, 0);
        assert!(world.bevy_world().get_entity(shown).is_ok());
        assert!(world.bevy_world().get_entity(later).is_ok());
    }

    #[test]
    fn a_snapshot_is_of_one_world() {
        let Scene { world, .. } = scene();
        let mut snapshot = world.snapshot(&[]).unwrap();

        let mut other = AbyssWorld::new();
        assert_eq!(other.restore(&mut snapshot), Err(AbyssError::SnapshotOfAnotherWorld));
    }

    /// A component that points at another entity, which Bevy maps as the value goes back.
    #[derive(bevy_ecs::component::Component, Reflect, Clone, Debug, PartialEq)]
    #[reflect(Component)]
    struct Aims(#[entities] Entity);

    /// What a delete keeps: the entity, what is under it, what each held and what points inside
    /// it, back as new entities in the order they were, and kept to be put back again.
    #[test]
    fn an_entity_taken_comes_back_with_what_is_under_it() {
        let Scene { mut world, parent, first, second, speed } = scene();
        world.bevy_world().resource::<AppTypeRegistry>().write().register::<Aims>();

        let bevy = world.bevy_world_mut();
        let under = bevy
            .spawn((Name::new("Under"), Transform::from_xyz(0.0, 5.0, 0.0), ChildOf(first)))
            .id();
        let beside = bevy.spawn((Name::new("Beside"), Transform::default(), ChildOf(first))).id();
        bevy.entity_mut(first).insert(Aims(beside));

        let taken = world.take_entities(first.to_bits(), 7).unwrap();

        assert_eq!(taken, (parent.to_bits(), second.to_bits(), 3), "where it was, and how many");
        let bevy = world.bevy_world();
        assert!([first, under, beside].iter().all(|&gone| bevy.get_entity(gone).is_err()));
        assert_eq!(children(&world, parent), [second]);

        let report: serde_json::Value = serde_json::from_str(&world.taken_report(7)).unwrap();
        let carried = report["components"].as_array().unwrap();
        assert!(carried.contains(&serde_json::json!(speed.index())), "what it carried: {report}");
        assert_eq!(report["unkept"], serde_json::json!([]));

        let back = world.put_back_entities(7).unwrap();

        let was: Vec<u64> = back.iter().map(|&(was, _)| was).collect();
        assert_eq!(was, [first, under, beside].map(Entity::to_bits), "the one taken first");
        let now = |entity: Entity| {
            let &(_, is) = back.iter().find(|&&(was, _)| was == entity.to_bits()).unwrap();
            Entity::from_bits(is)
        };
        let (first, under, beside) = (now(first), now(under), now(beside));

        let bevy = world.bevy_world();
        assert_eq!(bevy.get::<Name>(first).unwrap().as_str(), "First");
        assert_eq!(speed_of(&world, first, speed), Some(7.5));
        assert_eq!(bevy.get::<Aims>(first), Some(&Aims(beside)), "at the one it is now");
        assert_eq!(bevy.get::<Transform>(under).unwrap().translation.y, 5.0);
        assert_eq!(children(&world, first), [under, beside], "in the order they were");
        assert!(bevy.get::<ChildOf>(first).is_none(), "its parent is the caller's to give");
        assert_eq!(world.taken_count(7), 3, "kept, to be put back again");
    }

    /// A 2D camera a game despawned comes back on Stop with its render graph there as it arrives,
    /// as Bevy expects of a camera, and so does one a delete's undo puts back: what a component
    /// requires is put back before it.
    #[test]
    fn a_camera_comes_back_with_its_render_graph() {
        use bevy_camera::{Camera, Camera2d};
        use bevy_ecs::prelude::{Add, Has, On, Query, ResMut, Resource};
        use bevy_render::camera::CameraRenderGraph;

        #[derive(Resource, Default)]
        struct Arrived(Vec<bool>);

        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        // As Bevy's 2D pipeline gives one, which a world drawing nothing has not
        // (bevy_core_pipeline 0.20.1, `src/core_2d/mod.rs:52-54`).
        bevy.register_required_components_with::<Camera2d, CameraRenderGraph>(|| {
            CameraRenderGraph::new(bevy_core_pipeline::Core2d)
        });
        bevy.init_resource::<Arrived>();
        bevy.add_observer(
            |added: On<Add<Camera>>,
             cameras: Query<Has<CameraRenderGraph>>,
             mut arrived: ResMut<Arrived>| {
                arrived.0.push(cameras.get(added.entity).unwrap_or(false));
            },
        );
        let camera = bevy.spawn((Name::new("Main Camera"), Camera2d)).id();
        let mut snapshot = world.snapshot(&[]).unwrap();

        world.bevy_world_mut().despawn(camera);
        let restored = world.restore(&mut snapshot).unwrap();
        let [(_, camera)] = restored.respawned[..] else {
            panic!("the camera came back: {restored:?}");
        };
        world.take_entities(camera.to_bits(), 1).unwrap();
        world.put_back_entities(1).unwrap();

        assert_eq!(world.bevy_world().resource::<Arrived>().0, [true, true, true]);
    }

    /// The engine's own is not taken, nor an entity that is not there, and a token nothing is
    /// kept under puts nothing back.
    #[test]
    fn the_engine_s_own_is_not_taken() {
        let Scene { mut world, parent, .. } = scene();
        let window = world.bevy_world_mut().spawn(EngineOwned).id();

        assert!(matches!(
            world.take_entities(window.to_bits(), 1),
            Err(AbyssError::InvalidPlacement(_))
        ));
        assert!(world.bevy_world().get_entity(window).is_ok());

        world.bevy_world_mut().despawn(parent);
        assert_eq!(
            world.take_entities(parent.to_bits(), 1),
            Err(AbyssError::EntityNotFound(parent.to_bits()))
        );
        assert_eq!(world.put_back_entities(1), Ok(Vec::new()));
        assert_eq!(world.taken_count(1), 0);
    }

    /// What cannot be kept is said and does not come back; and one its parent switched off is on
    /// until it is given a parent that is off.
    #[test]
    fn what_cannot_be_kept_is_said_and_a_switch_is_the_new_parent_s() {
        #[derive(bevy_ecs::component::Component)]
        struct Owning(#[expect(dead_code, reason = "held to own something")] Vec<u8>);

        let Scene { mut world, parent, first, .. } = scene();
        let bevy = world.bevy_world_mut();
        bevy.entity_mut(first).insert(Owning(vec![1]));
        bevy.entity_mut(parent).insert(bevy_ecs::entity_disabling::Disabled);
        assert!(bevy.entity(first).contains::<crate::active::DisabledByParent>());

        world.take_entities(first.to_bits(), 2).unwrap();
        assert_eq!(world.taken_unkept(2), ["Owning"]);

        let back = world.put_back_entities(2).unwrap();
        let first = Entity::from_bits(back[0].1);

        let found = world.bevy_world().entity(first);
        assert!(!found.contains::<Owning>());
        assert!(!found.contains::<crate::active::DisabledByParent>(), "under nothing yet");

        world.place_entity(first.to_bits(), parent.to_bits(), 0, false).unwrap();
        assert!(
            world.bevy_world().entity(first).contains::<crate::active::DisabledByParent>(),
            "under its parent, off with it"
        );
    }

    #[test]
    fn what_is_taken_is_of_one_world() {
        let Scene { mut world, first, .. } = scene();
        let (taken, _) = Taken::take(world.bevy_world_mut(), first).unwrap();

        let mut other = AbyssWorld::new();
        assert_eq!(taken.put_back(other.bevy_world_mut()), Err(AbyssError::SnapshotOfAnotherWorld));
    }

    /// What a duplicate copies: kept where it is, and put back as a copy of it and what is under
    /// it, pointing inside the copy where it pointed inside what was kept, and where it did
    /// elsewhere; the engine's own not kept; and what is kept let go of.
    #[test]
    fn an_entity_kept_is_copied_as_it_stands() {
        let Scene { mut world, parent, first, second, speed } = scene();
        world.bevy_world().resource::<AppTypeRegistry>().write().register::<Aims>();

        let bevy = world.bevy_world_mut();
        let under = bevy
            .spawn((Name::new("Under"), Transform::from_xyz(0.0, 5.0, 0.0), ChildOf(first)))
            .id();
        bevy.entity_mut(first).insert(Aims(under));
        bevy.entity_mut(under).insert(Aims(second));
        let window = bevy.spawn(EngineOwned).id();

        let kept = world.keep_entities(first.to_bits(), 3).unwrap();

        assert_eq!(kept, (parent.to_bits(), second.to_bits(), 2), "where it is, and how many");
        assert_eq!(children(&world, parent), [first, second], "left where it is");

        let copies = world.put_back_entities(3).unwrap();

        let [(was, copy), (was_under, copy_under)] = copies[..] else {
            panic!("a copy of each: {copies:?}");
        };
        assert_eq!([was, was_under], [first, under].map(Entity::to_bits), "the one kept first");
        let (copy, copy_under) = (Entity::from_bits(copy), Entity::from_bits(copy_under));

        let bevy = world.bevy_world();
        assert_eq!(bevy.get::<Name>(copy).unwrap().as_str(), "First");
        assert_eq!(speed_of(&world, copy, speed), Some(7.5));
        assert_eq!(bevy.get::<Transform>(copy_under).unwrap().translation.y, 5.0);
        assert_eq!(bevy.get::<Aims>(copy), Some(&Aims(copy_under)), "inside the copy");
        assert_eq!(bevy.get::<Aims>(copy_under), Some(&Aims(second)), "where it did");
        assert_eq!(children(&world, copy), [copy_under]);
        assert!(bevy.get::<ChildOf>(copy).is_none(), "its parent is the caller's to give");
        assert_eq!(bevy.get::<Aims>(first), Some(&Aims(under)), "the original as it was");
        assert_eq!(children(&world, first), [under]);
        assert_eq!(children(&world, parent), [first, second]);

        assert!(world.forget_entities(3));
        assert_eq!(world.taken_count(3), 0);
        assert!(!world.forget_entities(3), "nothing left to forget");
        assert_eq!(world.put_back_entities(3), Ok(Vec::new()));

        assert!(matches!(
            world.keep_entities(window.to_bits(), 4),
            Err(AbyssError::InvalidPlacement(_))
        ));
        assert_eq!(world.taken_count(4), 0);
    }

    /// A game's own resources, declared in the module these tests tell a snapshot is the game's.
    mod game {
        use bevy_ecs::reflect::ReflectResource;
        use bevy_ecs::resource::Resource;
        use bevy_reflect::Reflect;

        /// A score, which reflection can copy.
        #[derive(Resource, Reflect, Default, Debug, PartialEq)]
        #[reflect(Resource)]
        pub struct Score(pub u32);

        /// A level, which is plain: nothing reflected and nothing to drop.
        #[derive(Resource, Debug, PartialEq)]
        pub struct Level(pub u32);

        /// The names met so far, which owns something and is not reflected.
        #[derive(Resource)]
        pub struct Met(#[expect(dead_code, reason = "held to own something")] pub Vec<String>);
    }

    /// Resources that are not the game's: the engine's, or Bevy's.
    mod engine {
        use bevy_ecs::reflect::ReflectResource;
        use bevy_ecs::resource::Resource;
        use bevy_reflect::Reflect;

        /// A clock, which reflection could copy, and which is not the game's to put back.
        #[derive(Resource, Reflect, Default, Debug, PartialEq)]
        #[reflect(Resource)]
        pub struct Clock(pub f32);

        /// Something the engine holds that cannot be copied, which is not the game's to be told of.
        #[derive(Resource)]
        pub struct Hoard(#[expect(dead_code, reason = "held to own something")] pub Vec<u8>);
    }

    /// Where the game's types are, as a game's crate name would say it.
    const GAME: &str = "abyss_core::snapshot::tests::game";

    fn with_reflection(world: &mut AbyssWorld) {
        let registry = world.bevy_world().resource::<AppTypeRegistry>().clone();
        let mut registry = registry.write();
        registry.register::<game::Score>();
        registry.register::<engine::Clock>();
    }

    #[test]
    fn a_game_s_resource_is_put_back_and_the_engine_s_are_left_alone() {
        let mut world = AbyssWorld::new();
        with_reflection(&mut world);
        let bevy = world.bevy_world_mut();
        bevy.insert_resource(game::Score(3));
        bevy.insert_resource(game::Level(1));
        bevy.insert_resource(engine::Clock(1.0));

        let mut snapshot = Snapshot::take(world.bevy_world(), &[], &[GAME]);
        assert_eq!(snapshot.resources(), 2, "the game's two, and not the engine's clock");

        // What playing did.
        let bevy = world.bevy_world_mut();
        bevy.resource_mut::<game::Score>().0 = 40;
        bevy.remove_resource::<game::Level>();
        bevy.insert_resource(game::Met(vec!["Orbit".to_owned()]));
        bevy.resource_mut::<engine::Clock>().0 = 9.0;
        bevy.insert_resource(engine::Hoard(vec![1]));

        world.restore(&mut snapshot).unwrap();

        let bevy = world.bevy_world();
        assert_eq!(bevy.resource::<game::Score>(), &game::Score(3), "written back");
        assert_eq!(bevy.get_resource::<game::Level>(), Some(&game::Level(1)), "given back");
        assert!(!bevy.contains_resource::<game::Met>(), "what the game made is taken away");
        assert_eq!(bevy.resource::<engine::Clock>(), &engine::Clock(9.0), "the engine's left");
        assert!(bevy.contains_resource::<engine::Hoard>(), "and what it made kept");
    }

    /// The clear color is Bevy's, and a game sets it as it plays: left as the game left it, the
    /// editor's views would go on showing the game's last sky after Stop.
    #[test]
    fn the_clear_color_a_game_set_is_put_back() {
        use bevy_camera::ClearColor;
        use bevy_color::Color;

        let mut world = AbyssWorld::new();
        let editing = Color::srgb(0.10, 0.12, 0.17);
        world.bevy_world_mut().insert_resource(ClearColor(editing));

        let mut snapshot = world.snapshot(&[]).unwrap();
        assert_eq!(snapshot.resources(), 1);

        world.bevy_world_mut().insert_resource(ClearColor(Color::srgb(0.6, 0.75, 1.0)));
        world.restore(&mut snapshot).unwrap();

        assert_eq!(world.bevy_world().resource::<ClearColor>().0, editing);
    }

    #[test]
    fn a_game_s_resource_that_cannot_be_kept_is_said_and_the_engine_s_are_not() {
        let mut world = AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        bevy.insert_resource(game::Met(vec!["Orbit".to_owned()]));
        bevy.insert_resource(engine::Hoard(vec![1]));

        let snapshot = Snapshot::take(world.bevy_world(), &[], &[GAME]);

        assert_eq!(snapshot.unkept(), ["Met"]);
        assert_eq!(snapshot.resources(), 0);
    }

    /// Only the module named, and not one whose path merely starts with the same letters.
    #[test]
    fn a_resource_is_the_game_s_by_the_whole_of_a_module_s_name() {
        let mut world = AbyssWorld::new();
        with_reflection(&mut world);
        world.bevy_world_mut().insert_resource(game::Score(3));

        let snapshot =
            Snapshot::take(world.bevy_world(), &[], &["abyss_core::snapshot::tests::ga"]);

        assert_eq!(snapshot.resources(), 0);
    }

    /// A resource declared from C# has no Rust type, and only a game declares one.
    #[test]
    fn a_resource_declared_from_c_sharp_is_the_game_s() {
        let mut world = AbyssWorld::new();
        let declare = |world: &mut AbyssWorld, name: &str| {
            world.register_resource(&ComponentSpec::new(name, 4, 4)).unwrap()
        };
        let (score, lives, bonus) = (
            declare(&mut world, "Score"),
            declare(&mut world, "Lives"),
            declare(&mut world, "Bonus"),
        );
        let shield = declare(&mut world, "Shield");

        let write = |world: &mut AbyssWorld, resource: u32, value: f32| {
            let id = ComponentId::new(resource as usize);
            let mut found = world.bevy_world_mut().get_resource_mut_by_id(id).unwrap();
            // SAFETY: a four-byte resource, written as an `f32`.
            unsafe { found.as_mut().as_ptr().cast::<f32>().write_unaligned(value) };
        };
        let read = |world: &AbyssWorld, resource: u32| {
            let id = ComponentId::new(resource as usize);
            let found = world.bevy_world().get_resource_by_id(id)?;
            // SAFETY: as above.
            Some(unsafe { found.as_ptr().cast::<f32>().read_unaligned() })
        };

        for (resource, value) in [(score, 3.0), (lives, 2.0), (shield, 1.0)] {
            world.insert_resource(resource).unwrap();
            write(&mut world, resource, value);
        }
        let entities = world.entity_count();

        // No crate named: what a world with no game's Rust in it is told.
        let mut snapshot = world.snapshot(&[]).unwrap();
        assert_eq!(snapshot.resources(), 3);

        write(&mut world, score, 40.0);
        world.remove_resource(lives).unwrap();
        world.insert_resource(bonus).unwrap();

        world.restore(&mut snapshot).unwrap();

        assert_eq!(read(&world, score), Some(3.0), "written back");
        assert_eq!(read(&world, lives), Some(2.0), "given back");
        assert!(world.has_resource(lives));
        assert!(!world.has_resource(bonus), "taken away");
        assert_eq!(read(&world, shield), Some(1.0), "and what nothing changed left as it was");
        assert_eq!(world.entity_count(), entities, "and counted as a resource, not an entity");
    }

    /// A resource whose value was taken away before the snapshot, and given one again after it, is
    /// one the game made: taken away again. What a plugin that keeps a resource, built at every
    /// Play, does from its second Play on.
    #[test]
    fn a_resource_given_a_value_again_is_taken_away_again() {
        let mut world = AbyssWorld::new();
        let count = world.register_resource(&ComponentSpec::new("Count", 4, 4)).unwrap();

        for round in 0..3 {
            let mut snapshot = world.snapshot(&[]).unwrap();
            assert_eq!(snapshot.resources(), 0, "round {round}: it holds nothing to keep");

            world.insert_resource(count).unwrap();
            assert!(world.has_resource(count), "round {round}: given a value, it holds it");

            world.restore(&mut snapshot).unwrap();
            assert!(!world.has_resource(count), "round {round}: and Stop takes it away");
        }
    }
}
