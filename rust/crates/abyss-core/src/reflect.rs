//! Field tables for components this repository did not write.
//!
//! # The half of the problem `describe_layout!` does not solve
//!
//! [`crate::layout`] establishes the contract: a component reports where its fields are and C#
//! reads them there, so a `#[repr(Rust)]` layout never has to be guessed. What it does not
//! establish is where the table comes from for a type nobody here can edit: a
//! [`crate::describe_layout!`] is written in this repository, and a third-party plugin's components
//! have none. Asking every plugin author for one is no answer, nor is a `#[repr(C)]` twin of each.
//!
//! `bevy_reflect` closes it. A Bevy plugin's components already derive `Reflect` — the ecosystem
//! expects it, because that is what makes a type inspectable and serializable — so the field names
//! are already there. The offsets are not, but they can be *recovered*: take a value, ask
//! reflection for a reference to each field, and subtract the value's address from the field's.
//!
//! That works because a derived `Struct::field_at` hands back a reference to the field in place.
//! Bevy 0.19.1 generates the body from `FieldAccessors`, whose `fields_ref` is documented as "the
//! referenced field accessors, such as `&self.foo`"
//! (`bevy_reflect_derive-0.19.1/src/struct_utility.rs:11`, consumed at
//! `bevy_reflect_derive-0.19.1/src/impls/structs.rs:97`). A reference to a copy would make every
//! offset here nonsense, so this is the invariant the module rests on and the reason it is written
//! down rather than assumed.
//!
//! # Nothing downstream changes
//!
//! The engine's contract was deliberately drawn at the *table*, not at how a table is produced, and
//! this is the payoff: a component registered through here reaches C# down the identical path as
//! one with a hand-written `describe_layout!`. No new FFI entry point, no new managed type, no
//! branch anywhere asking which kind it is.
//!
//! # A table describes what it can describe
//!
//! A field whose type is not one of [`FieldKind`]'s primitives is **left out** rather than
//! reported with a kind that would misread it. A `Handle<Mesh>`, a `String`, an enum: none of those
//! is a number at a byte offset, and there is nothing honest to say about them through this
//! interface. An `Entity` is the one exception, described as `FieldKind::Entity` so a C# system can
//! read a parent, and never written; a component holding one still counts as partly described, as
//! no scene keeps the number. So a table can be partial, and a partial table is the useful outcome —
//! an inspector showing the four floats of a material and skipping its texture handle is right,
//! where refusing to describe the material at all would not be. An enum is the one of those kept
//! another way, whole and by name, through [`crate::choice`].
//!
//! Fields a type marked `#[reflect(ignore)]` are absent for the same reason one level up: Bevy's
//! derive skips them, so reflection never offers them here.
//!
//! # What reflection cannot see into
//!
//! A type marked `#[reflect(opaque)]` offers no fields at all, though it may hold a plain number a
//! person sets. The few of Bevy's that a scene and an inspector need are measured here instead,
//! each public field by `offset_of!`, which is where a derived accessor would have pointed: a 3D
//! camera's `Exposure`, its EV100 (bevy_camera 0.19.1, `src/camera.rs:229-235`).
//!
//! # What it costs
//!
//! Building a table needs an **instance**, because offsets are recovered from addresses and there
//! is no address without a value. [`fields_of`] requires `Default` for that reason, which the
//! `offset_of!` path does not, and that is why the engine's own plain components still use it.
//! [`registered_fields`] mostly does not need one — it borrows a value some entity already holds —
//! and needs a default only to describe a component nothing carries yet.
//!
//! Tables are built once per type and interned, so the walk happens at registration and never in a
//! frame.
//!
//! # Every component Bevy's registry knows, with nobody naming it
//!
//! [`fields_of`] is generic, so somebody has to name the type — and a list of names in the engine
//! is exactly what a plugin's components are never on. The registry is how that list goes away.
//! The world's `AppTypeRegistry` holds every type that derives `Reflect`, filled at startup by
//! Bevy's own automatic registration (bevy_app 0.19.1, `src/app.rs:115-119`), so a component id
//! is enough: its `TypeId` finds a registration, and the registration can produce a value to
//! measure. That is [`registered_fields`], and it asks for a value in the order that runs the
//! least of somebody else's code:
//!
//! - **One already stored**, borrowed where it sits through the registration's `ReflectFromPtr`.
//!   An inspector only ever asks about a component some entity carries, so this is the ordinary
//!   case, it needs no `Default` at all, and it constructs nothing.
//! - **Otherwise the type's default**, if it registered one with `#[reflect(Default)]` — which is
//!   how a component can be described by name before anything carries it.
//! - **Or, for `ChildOf`, a parent of `Entity::PLACEHOLDER`**: Bevy registers it with `FromWorld`
//!   and no `Default` (bevy_ecs 0.19.1, `src/hierarchy.rs:98,121-126`), and a system that reads
//!   parents is built before any entity has one.
//!
//! A value borrowed from storage and a default describe the same table, because a table is about
//! the type rather than the value: a field that is an enum or a list is left out whichever variant
//! or length this one happens to have.
//!
//! A name works the same way. [`component_named`] finds a registration by the short name Bevy
//! gives it, or by the full type path when two types share a short one, and it takes only what
//! the ecosystem marks as a component — `#[reflect(Component)]`, which is what Bevy's own scene
//! tooling goes by — and not a resource, which in Bevy 0.19 registers as a component too
//! (`ReflectResource::insert_dependencies`, bevy_ecs 0.19.1, `src/reflect/resource.rs:38-40`).
//!
//! # A table is bounded by the component it describes
//!
//! A derived accessor hands back a reference into the value, which is the invariant above. A
//! hand-written `Reflect` is not bound by it, and one that answered with a field living behind a
//! pointer would produce an "offset" that is the distance to the heap. Every table is therefore
//! cut to the fields that end inside the component, because a table is what the write gate in
//! [`crate::inspect`] trusts: a field outside the row would be a write outside the row.

use core::any::TypeId;
use core::ffi::CStr;
use std::collections::HashMap;
use std::ffi::CString;
use std::sync::{Mutex, OnceLock};

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent, ReflectResource};
use bevy_ecs::world::World;
use bevy_reflect::array::Array;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_reflect::{
    PartialReflect, Reflect, ReflectFromPtr, ReflectRef, TypeInfo, TypeRegistration,
};

use crate::layout::{FieldDescriptor, FieldKind};

/// One field recovered from reflection, before it is interned.
///
/// The owned counterpart of [`FieldDescriptor`]: a reflected name is built at runtime, and nesting
/// means some names (`offset.x`) do not exist as a literal anywhere.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ReflectedField {
    /// The field's name, dotted through any nesting.
    pub name: String,
    /// Byte offset from the start of the value, recovered by subtracting addresses.
    pub offset: u32,
    /// What kind of value it holds.
    pub kind: FieldKind,
    /// How many of them: 1 for a scalar, `N` for an `[T; N]`.
    pub count: u32,
}

/// Recovers a field table from any reflected value.
///
/// Nested structs are **flattened** with dotted names, so a Bevy `Transform` describes
/// `translation.x` rather than a `translation` of three floats. That is one rule instead of two:
/// the alternative — collapsing a homogeneous nested struct into a single `count = 3` field — has
/// to decide what counts as homogeneous enough, and an inspector wants the per-axis name anyway.
///
/// Arrays keep their shape, because an array's elements have no names of their own: `[u32; 2]` is
/// one field with `count = 2`, exactly as `describe_layout!` would report it.
pub fn describe(value: &dyn PartialReflect) -> Vec<ReflectedField> {
    describe_all(value).0
}

/// [`describe`], and whether the table and the component's enums hold everything reflection
/// offered.
///
/// `false` when something was left out — a list, a handle, a string, an enum that can hold an
/// entity — which is what a scene needs to know to say that it kept part of a component and not
/// all of it. An enum is not in the table and is not left out: [`crate::choice`] keeps it whole. A
/// field marked `#[reflect(ignore)]` is invisible here and does not count: reflection never offers
/// it.
pub fn describe_all(value: &dyn PartialReflect) -> (Vec<ReflectedField>, bool) {
    let (fields, left) = describe_leaving(value);
    (fields, left.is_empty())
}

/// [`describe`], and the path of each part the table and the component's enums leave out, the
/// outermost that was: a list's own, not its items'.
fn describe_leaving(value: &dyn PartialReflect) -> (Vec<ReflectedField>, Vec<String>) {
    let mut fields = Vec::new();
    let mut left = Vec::new();
    walk(value, address_of(value), "", &mut fields, &mut left);
    (fields, left)
}

/// The interned field table for a component type, built once per process.
///
/// Returns `&'static` because that is what [`crate::world::EngineComponent`] holds and what the
/// FFI hands out: the name pointers C# reads have to outlive the call, and the table is immutable
/// metadata about a type, so interning it is the shape of the thing rather than a leak dressed up.
/// One entry per type ever registered, bounded by the number of component types in the program.
pub fn fields_of<T: Reflect + Default>() -> &'static [FieldDescriptor] {
    let key = TypeId::of::<T>();

    if let Some(table) = cached(key) {
        return table.fields;
    }

    // Built outside the lock: `T::default()` is the caller's code and could do anything, including
    // panic, and holding a lock across it would poison the cache for every other type.
    let (fields, complete) = describe_all(&T::default());
    intern_table(key, fields, complete, size_of::<T>()).fields
}

/// The field table for a component with a Rust type, found through the world's type registry.
///
/// `None` when the component has no Rust type — one declared from C# carries its own table — when
/// the registry has never heard of the type, or when there is nothing to measure: no value stored
/// anywhere and no default registered. See the module docs for the order values are asked for.
///
/// Built once per type and interned, like [`fields_of`], and in the same cache: the two can only
/// ever produce the same table for the same type.
pub fn registered_fields(
    world: &World,
    component: ComponentId,
) -> Option<&'static [FieldDescriptor]> {
    registered_table(world, component).map(|table| table.fields)
}

/// Whether a registered component's table holds everything reflection offered of it; see
/// [`describe_all`]. `None` where [`registered_fields`] has no table either.
pub fn registered_is_complete(world: &World, component: ComponentId) -> Option<bool> {
    registered_table(world, component).map(|table| table.complete)
}

/// Whether the registry can make a value of the component: it is marked
/// `#[reflect(Component, Default)]`, which is what [`insert_default`] needs.
pub fn has_default(world: &World, component: ComponentId) -> bool {
    let Some(type_id) = world.components().get_info(component).and_then(|info| info.type_id())
    else {
        return false;
    };

    world.get_resource::<AppTypeRegistry>().is_some_and(|registry| {
        registry.read().get(type_id).is_some_and(|registration| {
            registration.data::<ReflectComponent>().is_some()
                && registration.data::<ReflectDefault>().is_some()
        })
    })
}

fn registered_table(world: &World, component: ComponentId) -> Option<Table> {
    let info = world.components().get_info(component)?;
    let type_id = info.type_id()?;

    if let Some(table) = cached(type_id) {
        return Some(table);
    }

    if let Some(fields) = opaque_fields(type_id) {
        return Some(intern_table(type_id, fields, true, info.layout().size()));
    }

    let registry = world.get_resource::<AppTypeRegistry>()?.read();
    let registration = registry.get(type_id)?;

    let (fields, left) = measured(world, component, registration)?;

    // What the walk left out is left out unless it is kept another way, as a sprite's image is
    // (`crate::choice::represented`). The enums were not counted by the walk; one that is not kept
    // as a choice — an asset handle, an entity inside a variant — is part of the component the
    // table and the choices leave out.
    let typed = registration.type_info();
    let complete = left.iter().all(|path| crate::choice::represented(typed, path))
        && crate::choice::keeps_every_enum(typed, &registry);

    Some(intern_table(type_id, fields, complete, info.layout().size()))
}

/// A component's fields from a value of it, in the order the module docs give, never the cache:
/// one stored, a placeholder parent for `ChildOf`, or the type's default.
fn measured(
    world: &World,
    component: ComponentId,
    registration: &TypeRegistration,
) -> Option<(Vec<ReflectedField>, Vec<String>)> {
    Some(match stored_value(world, component, registration) {
        Some(value) => describe_leaving(value.as_partial_reflect()),
        None if registration.type_id() == TypeId::of::<ChildOf>() => {
            describe_leaving(&ChildOf(Entity::PLACEHOLDER))
        }
        None => {
            describe_leaving(registration.data::<ReflectDefault>()?.default().as_partial_reflect())
        }
    })
}

/// Borrows one value of the component from wherever the world keeps one, if anything carries it.
fn stored_value<'w>(
    world: &'w World,
    component: ComponentId,
    registration: &TypeRegistration,
) -> Option<&'w dyn Reflect> {
    let from_ptr = registration.data::<ReflectFromPtr>()?;

    // The registration was found by this component's type, so these agree by construction; the
    // check is the one `ReflectFromPtr::as_reflect` names as how to meet its contract.
    if from_ptr.type_id() != registration.type_id() {
        return None;
    }

    let entity = world
        .archetypes()
        .iter()
        .filter(|archetype| archetype.contains(component))
        .find_map(|archetype| archetype.entities().first())?
        .id();

    let value = world.get_entity(entity).ok()?.get_by_id(component).ok()?;

    // Only a pointer, read below (bevy_reflect 0.20.1, `src/type_registry.rs:970-993`).
    let reflected = (from_ptr.raw_pointer_cast())(value.as_ptr().cast_mut().cast::<()>());
    // SAFETY: `value` points at a live value of `component`, whose Rust type is the one
    // `registration` describes — it was looked up by that component's `TypeId` — and `from_ptr`
    // was checked above to be for that type, as the cast asks. The borrow is `world`'s, which
    // outlives the table built from it.
    Some(unsafe { &*reflected.cast_const() })
}

/// A component type the registry can make a value of.
pub struct Makeable {
    /// The type.
    pub type_id: TypeId,
    /// Its short type path — `DirectionalLight`.
    pub short: &'static str,
    /// Its full type path, which finds it when the short one is shared.
    pub full: &'static str,
    /// The crate it comes from — `bevy_light` — or empty.
    pub module: &'static str,
}

/// Every component type the registry can make a value of: marked `#[reflect(Component, Default)]`,
/// which is what [`insert_default`] needs, and not a resource.
///
/// Bevy's own and every plugin's, whether or not this world has registered it as a component yet:
/// the registry is filled from every `#[derive(Reflect)]` in the program (see `CREDITS.md` on
/// `reflect_auto_register`).
pub fn makeable(world: &World) -> Vec<Makeable> {
    let Some(registry) = world.get_resource::<AppTypeRegistry>() else {
        return Vec::new();
    };

    registry
        .read()
        .iter()
        .filter(|registration| {
            registration.data::<ReflectComponent>().is_some()
                && registration.data::<ReflectDefault>().is_some()
                && registration.data::<ReflectResource>().is_none()
        })
        .map(|registration| {
            let path = registration.type_info().type_path_table();
            Makeable {
                type_id: registration.type_id(),
                short: path.short_path(),
                full: path.path(),
                module: path.crate_name().unwrap_or_default(),
            }
        })
        .collect()
}

/// What a name finds in the type registry.
pub enum Registered {
    /// A component this world has already given an id.
    Id(ComponentId),
    /// A component type the registry knows and this world has not registered yet; registering it
    /// is the caller's decision, because it needs the world mutably.
    Unregistered(ReflectComponent),
}

/// Finds a component type by name in the world's type registry.
///
/// The short name first — `DirectionalLight` — and then the full type path, which is the only name
/// that finds a type whose short one is shared: the registry refuses to guess between them
/// (bevy_reflect 0.19.1, `src/type_registry.rs:460-471`). Only types marked
/// `#[reflect(Component)]`, and not resources; see the module docs.
pub fn component_named(world: &World, name: &str) -> Option<Registered> {
    let registry = world.get_resource::<AppTypeRegistry>()?.read();
    let registration = registration_named(&registry, name)?;

    if registration.data::<ReflectResource>().is_some() {
        return None;
    }

    let reflect = registration.data::<ReflectComponent>()?;

    Some(match world.components().get_id(registration.type_id()) {
        Some(id) => Registered::Id(id),
        None => Registered::Unregistered(reflect.clone()),
    })
}

/// The type a name finds in the registry, as [`component_named`] finds it, whether this world has
/// registered it or not: what tells whether a short name finds a given type again.
pub fn type_named(world: &World, name: &str) -> Option<TypeId> {
    let registry = world.get_resource::<AppTypeRegistry>()?.read();
    registration_named(&registry, name).map(TypeRegistration::type_id)
}

/// The short name, then the full type path, then the type [`PREFERRED`] says for a shared short name.
fn registration_named<'a>(
    registry: &'a bevy_reflect::TypeRegistry,
    name: &str,
) -> Option<&'a TypeRegistration> {
    registry.get_with_short_type_path(name).or_else(|| registry.get_with_type_path(name)).or_else(
        || {
            let (_, path) = PREFERRED.iter().find(|(short, _)| *short == name)?;
            registry.get_with_type_path(path)
        },
    )
}

/// Short names two types share, of which the engine uses one, and which it is: a document's
/// `Button` is the unstyled control (bevy_ui_widgets 0.19.1, `src/button.rs:22-35`), not the older
/// marker of the same name (bevy_ui 0.19.1, `src/widget/button.rs:8-9`), which nothing uses; and a
/// camera's `Skybox` is the engine's, not Bevy's (bevy_light 0.20.1, `src/probe.rs:235`), which the
/// engine works out from it (`crate::skybox`).
const PREFERRED: &[(&str, &str)] =
    &[("Button", "bevy_ui_widgets::button::Button"), ("Skybox", "abyss_core::skybox::Skybox")];

/// The full type path of a component the registry would find by name, or `None`.
///
/// What a component is written down as when its short name finds something else.
pub fn full_name(world: &World, component: ComponentId) -> Option<String> {
    let type_id = world.components().get_info(component)?.type_id()?;
    let registry = world.get_resource::<AppTypeRegistry>()?.read();
    let registration = registry.get(type_id)?;

    let findable = registration.data::<ReflectComponent>().is_some()
        && registration.data::<ReflectResource>().is_none();

    findable.then(|| registration.type_info().type_path().to_string())
}

/// Puts the component on an entity with the value its type makes by default.
///
/// `Ok(false)` if the entity already carries one, which is left as it is: a default replacing
/// something a person set is a loss nobody asked for.
///
/// # Errors
///
/// [`crate::AbyssError::ComponentHasNoDefault`] when the type is not one the registry can make —
/// it needs `#[reflect(Component, Default)]` — and [`crate::AbyssError::EntityNotFound`] when the
/// entity is gone.
pub fn insert_default(
    world: &mut World,
    entity: bevy_ecs::entity::Entity,
    component: ComponentId,
) -> crate::AbyssResult<bool> {
    use crate::AbyssError;

    let no_default = || AbyssError::ComponentHasNoDefault(component.index() as u32);

    let type_id = world
        .components()
        .get_info(component)
        .ok_or(AbyssError::ComponentNotRegistered(component.index() as u32))?
        .type_id()
        .ok_or_else(no_default)?;

    // Cloned out, because inserting needs the world mutably and the registry is a resource in it.
    // It is an `Arc` around a lock, so this is a reference count rather than a copy.
    let registry = world.get_resource::<AppTypeRegistry>().ok_or_else(no_default)?.clone();
    let registry = registry.read();
    let registration = registry.get(type_id).ok_or_else(no_default)?;
    let reflect = registration.data::<ReflectComponent>().ok_or_else(no_default)?;
    let value = registration.data::<ReflectDefault>().ok_or_else(no_default)?.default();

    let mut target =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

    if target.contains_id(component) {
        return Ok(false);
    }

    // The same call Bevy's scene loading makes, so whatever the type requires comes with it — a
    // light brings the transform and visibility it cannot be drawn without.
    reflect.insert(&mut target, value.as_partial_reflect(), &registry);
    Ok(true)
}

/// One type's interned table, and whether it holds everything reflection offered.
#[derive(Clone, Copy)]
struct Table {
    fields: &'static [FieldDescriptor],
    complete: bool,
}

fn cached(key: TypeId) -> Option<Table> {
    cache().lock().expect("field-table cache").get(&key).copied()
}

/// Interns a recovered table, keeping only the fields that end inside a value `size` bytes long.
/// The table of one of Bevy's types reflection cannot see into; see the module's notes.
fn opaque_fields(type_id: TypeId) -> Option<Vec<ReflectedField>> {
    (type_id == TypeId::of::<bevy_camera::Exposure>()).then(|| {
        vec![ReflectedField {
            name: "ev100".into(),
            offset: core::mem::offset_of!(bevy_camera::Exposure, ev100) as u32,
            kind: FieldKind::F32,
            count: 1,
        }]
    })
}

fn intern_table(key: TypeId, fields: Vec<ReflectedField>, complete: bool, size: usize) -> Table {
    let offered = fields.len();

    let table: Vec<FieldDescriptor> = fields
        .into_iter()
        .filter(|field| {
            let end =
                u64::from(field.offset) + u64::from(field.kind.size()) * u64::from(field.count);
            end <= size as u64
        })
        .map(|field| FieldDescriptor {
            name: intern_name(&field.name),
            offset: field.offset,
            kind: field.kind,
            count: field.count,
        })
        .collect();

    // A field cut for running past the row is a field the table does not hold.
    let complete = complete && table.len() == offered;
    let interned = Table { fields: Box::leak(table.into_boxed_slice()), complete };

    // Two threads registering the same type at once both build a table; they are equal, so keeping
    // whichever arrived first is correct and the other is a few dozen bytes that never come back.
    *cache().lock().expect("field-table cache").entry(key).or_insert(interned)
}

fn cache() -> &'static Mutex<HashMap<TypeId, Table>> {
    static CACHE: OnceLock<Mutex<HashMap<TypeId, Table>>> = OnceLock::new();
    CACHE.get_or_init(Mutex::default)
}

/// Interns a field name so its bytes outlive every call that hands the pointer out.
///
/// **Interned rather than leaked per call, because the other direction needs it.** A field table
/// recovered by reflection is built once per type, so leaking each name would have been fine; a
/// table declared by a scripting language arrives on every registration, and a thousand worlds
/// registering the same component would otherwise leak a thousand copies of the same string. The
/// cache bounds it by the number of *distinct* names in the program.
///
/// Returns `None` for a name with an interior NUL, which a name from Rust cannot have and a name
/// from across the boundary can.
pub(crate) fn try_intern_name(name: &str) -> Option<&'static CStr> {
    let cache = names();

    if let Some(found) = cache.lock().expect("field-name cache").get(name) {
        return Some(found);
    }

    let owned = CString::new(name).ok()?;
    let leaked: &'static CStr = Box::leak(owned.into_boxed_c_str());

    // Two threads interning the same name both leak one; they are equal, so keeping whichever
    // arrived first is correct and the other is a few bytes that never come back.
    Some(*cache.lock().expect("field-name cache").entry(name.to_owned()).or_insert(leaked))
}

fn intern_name(name: &str) -> &'static CStr {
    try_intern_name(name).expect("a Rust field name cannot contain a NUL")
}

fn names() -> &'static Mutex<HashMap<String, &'static CStr>> {
    static NAMES: OnceLock<Mutex<HashMap<String, &'static CStr>>> = OnceLock::new();
    NAMES.get_or_init(Mutex::default)
}

/// Walks one value, appending everything describable beneath it, and reports whether that was
/// everything, each part it was not put in `left` by its path.
///
/// `base` stays the address of the *component*, never of the nested value being walked, so every
/// offset that comes out is relative to the start of the row C# will be indexing.
fn walk(
    value: &dyn PartialReflect,
    base: usize,
    path: &str,
    out: &mut Vec<ReflectedField>,
    left: &mut Vec<String>,
) -> bool {
    // A struct or a tuple says what is left out of its fields, field by field; anything else is kept
    // or left out whole, by its own path.
    let kept = match value.reflect_ref() {
        ReflectRef::Struct(structure) => {
            let mut complete = true;
            for index in 0..structure.field_len() {
                let (Some(name), Some(field)) =
                    (structure.name_at(index), structure.field_at(index))
                else {
                    left.push(join(path, &index.to_string()));
                    complete = false;
                    continue;
                };
                complete &= walk(field, base, &join(path, name), out, left);
            }
            return complete;
        }
        ReflectRef::TupleStruct(tuple) => {
            let mut complete = true;
            for index in 0..tuple.field_len() {
                let at = join(path, &index.to_string());
                match tuple.field(index) {
                    Some(field) => complete &= walk(field, base, &at, out, left),
                    None => {
                        left.push(at);
                        complete = false;
                    }
                }
            }
            return complete;
        }
        ReflectRef::Tuple(tuple) => {
            let mut complete = true;
            for index in 0..tuple.field_len() {
                let at = join(path, &index.to_string());
                match tuple.field(index) {
                    Some(field) => complete &= walk(field, base, &at, out, left),
                    None => {
                        left.push(at);
                        complete = false;
                    }
                }
            }
            return complete;
        }
        ReflectRef::Array(array) => match array_field(array, base) {
            Some((offset, kind, count)) => {
                out.push(ReflectedField { name: path.to_string(), offset, kind, count });
                kept(kind)
            }
            // An empty array holds nothing to leave out.
            None => array.is_empty(),
        },
        // Not a number at a fixed offset, so not in the table — and not counted as left out here:
        // an enum is kept whole, by name, through `crate::choice`, and whether this one is is a
        // question about its type that needs the registry, which `registered_table` asks.
        ReflectRef::Enum(_) => true,
        // Opaque values — every primitive is one — plus lists, maps and sets, none of which is a
        // number at a fixed offset. `scalar_kind` accepts the first group and rejects the rest,
        // which is the whole filter.
        _ => {
            if let Some(kind) = scalar_kind(value)
                && let Some(offset) = offset_within(value, base)
            {
                out.push(ReflectedField { name: path.to_string(), offset, kind, count: 1 });
                kept(kind)
            } else {
                // Text is kept whole, as an enum is, through `crate::choice`, and so is a list of
                // enums, of points or of a grid's tracks; whether its items can be written down is
                // asked of its type with the registry, as an enum's is.
                value.try_downcast_ref::<String>().is_some()
                    || matches!(
                        value.get_represented_type_info(),
                        Some(TypeInfo::List(list)) if crate::choice::kept_whole(list)
                    )
            }
        }
    };

    if !kept {
        left.push(path.to_string());
    }
    kept
}

/// Describes an array as one field, if its elements are primitives packed the way C# will read
/// them.
///
/// The contiguity check is not ceremony. C# walks an `[T; N]` field as `N` values
/// `size_of::<T>()` apart, so a layout where that is untrue would be read wrong, and this is the
/// one place that can notice. An array of anything that is not a primitive is skipped rather than
/// flattened per element: `[Vec3; 8]` as twenty-four dotted names helps nobody.
fn array_field(array: &dyn Array, base: usize) -> Option<(u32, FieldKind, u32)> {
    let first = array.get(0)?;
    let kind = scalar_kind(first)?;
    let start = address_of(first);
    let stride = kind.size() as usize;

    for index in 1..array.len() {
        let element = array.get(index)?;
        if scalar_kind(element)? != kind || address_of(element) != start + index * stride {
            return None;
        }
    }

    Some((offset_within(first, base)?, kind, array.len() as u32))
}

/// Whether a field of `kind` is all there is to keep of it: an entity is described so C# can read
/// it, but no scene keeps the number, so a component holding one is still one only partly kept.
fn kept(kind: FieldKind) -> bool {
    kind != FieldKind::Entity
}

/// The [`FieldKind`] for a value, if it is one of the primitives the boundary can carry: every
/// fixed-width integer up to 64 bits, both floats and a boolean. A `u128` and a `char` have no
/// kind, so a field of either is left out.
fn scalar_kind(value: &dyn PartialReflect) -> Option<FieldKind> {
    let id = value.get_represented_type_info()?.type_id();

    Some(match id {
        id if id == TypeId::of::<f32>() => FieldKind::F32,
        id if id == TypeId::of::<f64>() => FieldKind::F64,
        id if id == TypeId::of::<i32>() => FieldKind::I32,
        id if id == TypeId::of::<u32>() => FieldKind::U32,
        id if id == TypeId::of::<i64>() => FieldKind::I64,
        id if id == TypeId::of::<u64>() => FieldKind::U64,
        id if id == TypeId::of::<u8>() => FieldKind::U8,
        id if id == TypeId::of::<i8>() => FieldKind::I8,
        id if id == TypeId::of::<i16>() => FieldKind::I16,
        id if id == TypeId::of::<u16>() => FieldKind::U16,
        id if id == TypeId::of::<bool>() => FieldKind::Bool,
        // Read by C# as the number it knows an entity by, and never written; see `FieldKind::Entity`.
        id if id == TypeId::of::<Entity>() => FieldKind::Entity,
        // The pointer-sized pair is one of the fixed widths under another name, and which one is
        // the target's: a camera's `order` is an `isize`, and without these it went unsaved.
        id if id == TypeId::of::<isize>() => sized(true),
        id if id == TypeId::of::<usize>() => sized(false),
        _ => return None,
    })
}

/// The fixed-width kind a pointer-sized integer is on this target: `isize` is an `i64` on a 64-bit
/// one and an `i32` on a 32-bit one, the same size and alignment either way.
const fn sized(signed: bool) -> FieldKind {
    match (size_of::<usize>(), signed) {
        (8, true) => FieldKind::I64,
        (8, false) => FieldKind::U64,
        (_, true) => FieldKind::I32,
        (_, false) => FieldKind::U32,
    }
}

/// Where a reflected value sits relative to the component that contains it.
///
/// `None` if it somehow sits outside, which cannot happen for a derived accessor and is checked
/// anyway: a missing field is a better outcome than a negative difference wrapping into a `u32`.
fn offset_within(value: &dyn PartialReflect, base: usize) -> Option<u32> {
    u32::try_from(address_of(value).checked_sub(base)?).ok()
}

/// The address of a reflected value, discarding the vtable half of the reference.
fn address_of(value: &dyn PartialReflect) -> usize {
    core::ptr::from_ref(value).cast::<u8>() as usize
}

/// The path of `name` inside a value at `path`, dotted; `name` alone at the root.
pub(crate) fn join(path: &str, name: &str) -> String {
    if path.is_empty() { name.to_string() } else { format!("{path}.{name}") }
}

#[cfg(test)]
mod tests {
    use bevy_reflect::Reflect;

    use super::*;
    use crate::layout::DescribedLayout;

    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    struct Inner {
        x: f32,
        y: f32,
    }

    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    struct Outer {
        flag: bool,
        inner: Inner,
        weight: f64,
        channels: [u32; 3],
        label: String,
    }

    fn field<'a>(fields: &'a [ReflectedField], name: &str) -> &'a ReflectedField {
        fields.iter().find(|f| f.name == name).unwrap_or_else(|| {
            panic!("no field {name}; got {:?}", fields.iter().map(|f| &f.name).collect::<Vec<_>>())
        })
    }

    /// The claim the whole module rests on, checked against the only thing that can settle it.
    ///
    /// `LayoutProbe` derives `Reflect` *and* has a `describe_layout!`, so the same type has two
    /// independently produced tables: one from `offset_of!`, which is correct by construction, and
    /// one recovered from addresses here. They describe the same bytes of the same type, so
    /// anything but equality means this module is wrong.
    #[test]
    fn recovered_offsets_agree_with_offset_of() {
        let recovered = describe(&crate::engine::LayoutProbe::default());
        let declared = crate::engine::LayoutProbe::fields();

        assert_eq!(recovered.len(), declared.len());

        for (recovered, declared) in recovered.iter().zip(declared) {
            assert_eq!(recovered.name, declared.name.to_str().unwrap());
            assert_eq!(recovered.offset, declared.offset, "{} moved", recovered.name);
            assert_eq!(recovered.kind, declared.kind);
            assert_eq!(recovered.count, declared.count);
        }

        // And the probe is only worth having if the compiler really did reorder it.
        assert_ne!(field(&recovered, "flag").offset, 0);
    }

    #[test]
    fn a_nested_struct_is_flattened_with_dotted_names() {
        let fields = describe(&Outer::default());

        assert_eq!(field(&fields, "inner.x").kind, FieldKind::F32);
        assert_eq!(field(&fields, "inner.y").kind, FieldKind::F32);
        assert_eq!(field(&fields, "inner.y").offset, field(&fields, "inner.x").offset + 4);
        assert_eq!(field(&fields, "inner.x").count, 1);
    }

    #[test]
    fn an_array_stays_one_field_with_a_count() {
        let fields = describe(&Outer::default());
        let channels = field(&fields, "channels");

        assert_eq!(channels.kind, FieldKind::U32);
        assert_eq!(channels.count, 3);
    }

    /// A partial table is the intended outcome, not a failure. `String` is not a number at an
    /// offset, so there is nothing to say about it here — and saying nothing has to leave the
    /// other four fields describable.
    #[test]
    fn a_field_the_boundary_cannot_carry_is_left_out_rather_than_guessed() {
        let fields = describe(&Outer::default());
        let names: Vec<&str> = fields.iter().map(|f| f.name.as_str()).collect();

        assert!(!names.contains(&"label"), "got {names:?}");
        assert_eq!(names, ["flag", "inner.x", "inner.y", "weight", "channels"]);
    }

    /// A pointer-sized integer is described as the fixed width it is on this target: a camera's
    /// `order` is an `isize`, and it is what decides which of two cameras draws on top.
    #[test]
    fn a_pointer_sized_integer_is_the_width_it_is_here() {
        let camera = bevy_camera::Camera { order: -3, ..Default::default() };
        let fields = describe(&camera);
        let order = fields.iter().find(|field| field.name == "order").expect("described");

        assert_eq!(order.kind.size() as usize, size_of::<isize>());
        assert_eq!(order.offset as usize, core::mem::offset_of!(bevy_camera::Camera, order));
        assert_eq!(
            order.kind,
            if size_of::<isize>() == 8 { FieldKind::I64 } else { FieldKind::I32 }
        );
    }

    /// Every recovered offset has to land inside the type, or C# would read past the row.
    #[test]
    fn every_offset_is_inside_the_value() {
        let size = size_of::<Outer>() as u32;

        for field in describe(&Outer::default()) {
            let end = field.offset + field.kind.size() * field.count;
            assert!(end <= size, "{} runs to {end} of {size}", field.name);
        }
    }

    /// A table says when it left something out, and nesting does not hide it; text is not left out,
    /// being kept whole as an enum is.
    #[test]
    fn a_table_knows_whether_it_holds_everything() {
        let (_, whole) = describe_all(&Inner::default());
        let (fields, outer) = describe_all(&Outer::default());
        let (listed, left) = describe_all(&Listed::default());

        assert!(whole, "two floats");
        assert!(outer, "the label is a string, kept whole");
        assert_eq!(fields.len(), 5, "and the label is not in the table");
        assert!(!left, "a list is left out");
        assert_eq!(listed.len(), 1, "beside the float, still there");
    }

    /// An entity is described where it sits, as the number C# reads, and the table says it is not
    /// everything: a field the boundary only reads leaves the component to be written whole by
    /// nobody.
    #[test]
    fn an_entity_is_described_and_leaves_the_table_partial() {
        let parent = Entity::from_raw_u32(7).expect("an index");
        let (fields, complete) = describe_all(&bevy_ecs::hierarchy::ChildOf(parent));

        assert_eq!(fields.len(), 1);
        assert_eq!((fields[0].name.as_str(), fields[0].offset), ("0", 0));
        assert_eq!((fields[0].kind, fields[0].count), (FieldKind::Entity, 1));
        assert!(!complete, "an entity is read, never written");

        let (fields, complete) = describe_all(&Aimed::default());
        assert_eq!(field(&fields, "target").kind, FieldKind::Entity);
        assert_eq!(field(&fields, "target").offset as usize, core::mem::offset_of!(Aimed, target));
        assert_eq!(field(&fields, "weight").kind, FieldKind::F32);
        assert!(!complete);
    }

    /// `ChildOf` is measured before anything holds one, from a placeholder parent: Bevy registers it
    /// with `FromWorld` and no `Default`, and what reads parents is built before any entity has one.
    /// Asked of `measured` rather than of the table, which is cached for the whole process.
    #[test]
    fn a_parent_is_measured_with_none_stored() {
        let mut world = crate::world::AbyssWorld::new();
        let bevy = world.bevy_world_mut();
        let component = bevy.register_component::<ChildOf>();
        let mut held = bevy.query::<&ChildOf>();
        assert_eq!(held.iter(bevy).count(), 0, "nothing holds one");
        let registry = bevy.resource::<AppTypeRegistry>().clone();
        let registry = registry.read();
        let registration = registry.get(TypeId::of::<ChildOf>()).expect("registered");
        assert!(registration.data::<ReflectDefault>().is_none(), "Bevy's has no default");

        let (fields, left) = measured(bevy, component, registration).expect("measured");
        assert_eq!(
            (fields.len(), fields[0].kind, left.as_slice()),
            (1, FieldKind::Entity, ["0".to_string()].as_slice())
        );
    }

    #[derive(Reflect, Debug, Clone, Copy, PartialEq)]
    struct Aimed {
        weight: f32,
        target: Entity,
    }

    impl Default for Aimed {
        fn default() -> Self {
            Self { weight: 1.0, target: Entity::PLACEHOLDER }
        }
    }

    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    struct Listed {
        items: Vec<u32>,
        weight: f32,
    }

    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    struct Tupled(u8, f64);

    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    struct Small {
        step: i8,
        depth: i16,
        span: u16,
        steps: [i16; 3],
    }

    /// An `i8`, an `i16` and a `u16` are each described as its own kind, an array of one too.
    #[test]
    fn small_whole_numbers_are_described_as_their_kinds() {
        let value = Small::default();
        let fields = describe(&value);
        let base = &raw const value as usize;

        assert_eq!(field(&fields, "step").kind, FieldKind::I8);
        assert_eq!(field(&fields, "depth").kind, FieldKind::I16);
        assert_eq!(field(&fields, "span").kind, FieldKind::U16);
        assert_eq!(
            (field(&fields, "steps").kind, field(&fields, "steps").count),
            (FieldKind::I16, 3)
        );
        assert_eq!(field(&fields, "depth").offset as usize, &raw const value.depth as usize - base);
        assert_eq!(field(&fields, "span").offset as usize, &raw const value.span as usize - base);
    }

    #[test]
    fn a_tuple_struct_names_its_fields_by_position() {
        let fields = describe(&Tupled::default());

        assert_eq!(field(&fields, "0").kind, FieldKind::U8);
        assert_eq!(field(&fields, "1").kind, FieldKind::F64);
        assert_eq!(field(&fields, "1").offset % 8, 0);
    }

    #[test]
    fn a_table_is_interned_so_the_walk_happens_once() {
        let first = fields_of::<crate::engine::ReflectProbe>();
        let second = fields_of::<crate::engine::ReflectProbe>();

        assert!(core::ptr::eq(first, second), "the second call rebuilt the table");
        assert!(!first.is_empty());
    }
}
