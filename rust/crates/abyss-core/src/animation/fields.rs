//! A game's fields read by name, as a state's condition names them: `Movement.Speed`.
//!
//! # Where a name is found
//!
//! A component declared from C# first, by the name it was declared with and the field table it
//! carries — what [`super::CurveTargets`] keeps for curves to write — and then a component with a
//! Rust type, by its short type name or its full path, and the field table reflection measures of
//! it ([`crate::reflect::registered_fields`]). A field inside a struct goes on with more names:
//! `Transform.translation.y`. Only a single value is read, not a field that is a list of them.
//!
//! # Where a value is read
//!
//! On the animator first, and then up through its parents, the nearest that carries the component:
//! a character's own components are often on the entity above the model it is an instance of. One
//! no entity there carries cannot be read, and the condition naming it does not hold.

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::World;

use super::CurveTargets;
use super::condition::Kind;
use crate::layout::{FieldDescriptor, FieldKind};
use crate::reflect::{self, Registered};

/// The most parents a value is looked for in, above the animator.
const HIGHEST: usize = 64;

/// The most component names a mistake lists.
const MOST_LISTED: usize = 12;

/// A field found: its component, where it starts in the component, and what it holds.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) struct Slot {
    pub component: ComponentId,
    pub offset: usize,
    pub kind: FieldKind,
}

impl Slot {
    /// What a condition takes it as.
    pub fn kind(&self) -> Kind {
        if self.kind == FieldKind::Bool { Kind::Bool } else { Kind::Number }
    }
}

/// Finds the field `name` names, `Component.Field`, or says why there is none: a game's component
/// by the longest name before a dot that names one, as its full name has dots of its own (see
/// [`CurveTargets`]), and any other by its name before the first.
pub(crate) fn find(world: &World, name: &str) -> Result<Slot, String> {
    if let Some(targets) = world.get_resource::<CurveTargets>()
        && let Some((component, field)) = targets.split(name)
        && let Some((id, table)) = targets.get(component)
    {
        return in_table(component, field, *id, table);
    }

    let Some((component, field)) = name.split_once('.') else {
        return Err(format!(
            "{name} is not a field: a field is a component's name and its own, as Movement.Speed"
        ));
    };

    match reflect::component_named(world, component) {
        Some(Registered::Id(id)) => match reflect::registered_fields(world, id) {
            Some(table) => in_table(component, field, id, table),
            None => Err(format!("{component} has no fields a condition can read")),
        },
        Some(Registered::Unregistered(_)) => {
            Err(format!("Nothing carries {component} yet, so its fields cannot be read"))
        }
        None => Err(no_component(world, component)),
    }
}

fn in_table(
    component: &str,
    field: &str,
    id: ComponentId,
    table: &[FieldDescriptor],
) -> Result<Slot, String> {
    let readable = |described: &&FieldDescriptor| {
        described.count == 1 && !matches!(described.kind, FieldKind::Entity | FieldKind::Text)
    };
    if let Some(found) = table
        .iter()
        .filter(readable)
        .find(|described| described.name.to_bytes() == field.as_bytes())
    {
        return Ok(Slot { component: id, offset: found.offset as usize, kind: found.kind });
    }
    let names: Vec<String> = table
        .iter()
        .filter(readable)
        .map(|described| described.name.to_string_lossy().into_owned())
        .collect();
    if names.is_empty() {
        return Err(format!("{component} has no fields a condition can read"));
    }
    Err(format!("{component} has no field called {field}. It has {}", names.join(", ")))
}

fn no_component(world: &World, component: &str) -> String {
    let mut names: Vec<&str> = world
        .get_resource::<CurveTargets>()
        .map(|targets| targets.0.keys().map(String::as_str).collect())
        .unwrap_or_default();
    names.sort_unstable();
    if names.is_empty() {
        return format!("No component is called {component}");
    }
    let more = names.len().saturating_sub(MOST_LISTED);
    names.truncate(MOST_LISTED);
    let listed = names.join(", ");
    if more > 0 {
        format!("No component is called {component}. A game's own are {listed} and {more} more")
    } else {
        format!("No component is called {component}. A game's own are {listed}")
    }
}

/// The kind of the field `name` names, or why there is none: what a condition is checked against.
pub(crate) fn kind_of(world: &World, name: &str) -> Result<Kind, String> {
    find(world, name).map(|slot| slot.kind())
}

/// The value of the field at `slot` on `animator`, or the nearest of its parents carrying its
/// component — a whole number, a flag 1 or 0 — or `None` where none does.
pub(crate) fn read(world: &World, animator: Entity, slot: Slot) -> Option<f64> {
    let mut at = Some(animator);
    for _ in 0..=HIGHEST {
        let entity = at?;
        let held = world.get_entity(entity).ok()?;
        if let Ok(component) = held.get_by_id(slot.component) {
            // SAFETY: a C# component's field table was checked against its size as it was
            // registered (`crate::layout::validate_fields`), and a Rust component's was measured
            // from a value of it (`crate::reflect::registered_fields`), so the field's bytes are
            // inside the component; a read unaligned is a read at any offset.
            let value = unsafe {
                let field = component.byte_add(slot.offset).as_ptr();
                match slot.kind {
                    FieldKind::F32 => f64::from(field.cast::<f32>().read_unaligned()),
                    FieldKind::F64 => field.cast::<f64>().read_unaligned(),
                    FieldKind::I32 => f64::from(field.cast::<i32>().read_unaligned()),
                    FieldKind::U32 => f64::from(field.cast::<u32>().read_unaligned()),
                    FieldKind::I64 => field.cast::<i64>().read_unaligned() as f64,
                    FieldKind::U64 => field.cast::<u64>().read_unaligned() as f64,
                    FieldKind::U8 => f64::from(field.read()),
                    FieldKind::I8 => f64::from(field.cast::<i8>().read()),
                    FieldKind::I16 => f64::from(field.cast::<i16>().read_unaligned()),
                    FieldKind::U16 => f64::from(field.cast::<u16>().read_unaligned()),
                    FieldKind::Bool => f64::from(u8::from(field.read() != 0)),
                    // An entity and a text are no number a condition compares; `in_table` finds
                    // none.
                    FieldKind::Entity | FieldKind::Text => return None,
                }
            };
            return Some(value);
        }
        at = held.get::<ChildOf>().map(ChildOf::parent);
    }
    None
}

/// Every field a condition can read, `Component.Field`, and whether each is true or false rather
/// than a number: a game's C# components' first, then each Rust component the world has given an
/// id to whose type the registry knows, each list in the order of its names.
pub(crate) fn readable(world: &World) -> Vec<(String, Kind)> {
    let mut out = Vec::new();
    let mut declared: Vec<(&String, &super::CurveTarget)> = world
        .get_resource::<CurveTargets>()
        .map(|targets| targets.0.iter().collect())
        .unwrap_or_default();
    declared.sort_by(|a, b| a.0.cmp(b.0));
    for (component, (_, table)) in &declared {
        push_table(&mut out, component, table);
    }

    let mut native: Vec<(String, &'static [FieldDescriptor])> = Vec::new();
    for (id, info) in world.components().iter_registered() {
        let name = info.name();
        let short = name.shortname().to_string();
        if declared.iter().any(|(component, _)| **component == short) {
            continue;
        }
        if !matches!(reflect::component_named(world, &short), Some(Registered::Id(named)) if named == id)
        {
            continue;
        }
        if let Some(table) = reflect::registered_fields(world, id) {
            native.push((short, table));
        }
    }
    native.sort_by(|a, b| a.0.cmp(&b.0));
    for (component, table) in &native {
        push_table(&mut out, component, table);
    }
    out
}

fn push_table(out: &mut Vec<(String, Kind)>, component: &str, table: &[FieldDescriptor]) {
    for described in table.iter().filter(|described| {
        described.count == 1 && !matches!(described.kind, FieldKind::Entity | FieldKind::Text)
    }) {
        let kind = if described.kind == FieldKind::Bool { Kind::Bool } else { Kind::Number };
        out.push((format!("{component}.{}", described.name.to_string_lossy()), kind));
    }
}

/// The component a field's path names, `Abyss.Orbit.Wobble` in `Abyss.Orbit.Wobble.Speed`: a game's
/// by the longest name that names one (see [`CurveTargets::split`]), any other by its first word.
pub(crate) fn component_of<'a>(world: &World, name: &'a str) -> &'a str {
    world
        .get_resource::<CurveTargets>()
        .and_then(|targets| targets.split(name))
        .or_else(|| name.split_once('.'))
        .map_or(name, |(component, _)| component)
}
