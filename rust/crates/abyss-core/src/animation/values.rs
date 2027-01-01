//! A curve's value written into one of Bevy's values, or a plugin's, on what the curve writes to
//! (a number, a color channel, a Bevy UI length or an angle), found through reflection by the
//! names after the component's: `UiTransform.translation.x`, `BackgroundColor.a`, `Node.width`.
//!
//! # What a name finds
//!
//! The component by its name, as a condition finds one ([`super::fields`]), then a field per name
//! (a struct's by name, a tuple struct's by index) down to one of:
//!
//! - **a number**, written as its type holds it: an integer rounded, a flag on from one half;
//! - **a `Color`**, whose channel the last name gives (`r`, `g`, `b` or `a`, in sRGB from 0 to 1,
//!   as CSS writes a color), the others kept as they are;
//! - **a `Val`**, a Bevy UI length, written in the curve's unit (bevy_ui 0.20.1,
//!   `src/geometry.rs:32-40`);
//! - **a `Rot2`**, an angle in degrees, as an element's `UiTransform` rotates it;
//! - **a `Quat`**, a rotation, written whole as a clip's rotation keys make it
//!   ([`super::rotation`]): a `Transform`'s is keyed by its angles, `Transform.rotation.x`, `.y`
//!   and `.z`, which name no field of their own, or as quaternions, and never by a quaternion's
//!   components.
//!
//! A component that is a single-field tuple struct is entered without naming its `0`:
//! `BackgroundColor.a`, `TextColor.r`. And an element's `BorderColor`, one color per side, takes
//! one color by a channel alone (`BorderColor.a`), given to every side, as CSS's `border-color`
//! gives one to all four (bevy_ui 0.20.1, `src/ui_node.rs:2603-2608`).
//!
//! # What it reverts to
//!
//! The value a curve wrote over is kept ([`super::CurvesHeld`]): the value there when it first
//! wrote, and again whenever something else has written it since (a stylesheet state or
//! transition, game code), so it is always what would be there without the clip. Once no clip
//! writes it, that value is restored, unless something else wrote it after the clip did.

use core::any::TypeId;

use bevy_color::{Alpha, Color, Srgba};
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::World;
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent};
use bevy_math::{Quat, Rot2};
use bevy_reflect::{PartialReflect, ReflectMut, ReflectRef, TypeInfo};
#[cfg(feature = "ui")]
use bevy_ui::{BorderColor, Val};

use crate::model::animation::LengthUnit;
use crate::reflect::{self, Registered};

/// Where a curve's field is in a component: the component, the steps down to the value, and what
/// the value is.
#[derive(Clone)]
pub(crate) struct Place {
    reflect: ReflectComponent,
    /// The component's type, by its full path, as bevy_flair names the component of a property.
    #[cfg_attr(
        not(feature = "ui"),
        allow(dead_code, reason = "read for a stylesheet's properties")
    )]
    type_path: &'static str,
    steps: Vec<Step>,
    pub(crate) leaf: Leaf,
    /// The component and the steps down to the value, a color's part left out, as text: what the
    /// parts of one color share, its `0` named or not.
    pub(crate) key: String,
}

/// One step down into a value: a struct's field by its name, or a tuple struct's by its number.
#[derive(Debug, Clone, PartialEq, Eq)]
enum Step {
    Field(String),
    Index(usize),
}

/// What a field ends at.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) enum Leaf {
    /// A number, or a flag.
    Number,
    /// A part of a color.
    Color(Part),
    /// A part of every side's color of a `BorderColor`, the interface's.
    #[cfg(feature = "ui")]
    Border(Part),
    /// A length of Bevy's UI.
    #[cfg(feature = "ui")]
    Length,
    /// An angle.
    Angle,
    /// A rotation, written whole: a clip's turn, as its angles or orientations make it
    /// ([`super::rotation`]).
    Turn,
}

/// A part of a color, in sRGB.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(crate) enum Part {
    Red,
    Green,
    Blue,
    Alpha,
}

/// A value as it is held: what a curve writes over, and what it wrote.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) enum Held {
    Number(f64),
    Color(Color),
    /// A `BorderColor`'s sides: top, right, bottom and left.
    #[cfg(feature = "ui")]
    Border([Color; 4]),
    #[cfg(feature = "ui")]
    Length(Val),
    Angle(Rot2),
    Turn(Quat),
}

/// Finds the place `field` names - `Component.names.down.to.it` - in a component of Bevy's or a
/// plugin's, or says why there is none.
pub(crate) fn find(world: &World, field: &str) -> Result<Place, String> {
    let Some((name, rest)) = field.split_once('.') else {
        return Err(format!("{field} is not a field: it is a component's name and what in it"));
    };
    let component = match reflect::component_named(world, name) {
        Some(Registered::Id(id)) => id,
        Some(Registered::Unregistered(_)) => {
            return Err(format!("Nothing carries {name} yet, so a curve cannot write it"));
        }
        None => return Err(format!("No component is named {name}")),
    };
    let registry = world
        .get_resource::<AppTypeRegistry>()
        .ok_or_else(|| "The world reflects nothing".to_owned())?
        .clone();
    let registry = registry.read();
    let type_id = world
        .components()
        .get_info(component)
        .and_then(|info| info.type_id())
        .ok_or_else(|| format!("{name} has no type a curve can reach"))?;
    let registration =
        registry.get(type_id).ok_or_else(|| format!("{name} is not in Bevy's registry"))?;
    let reflect = registration
        .data::<ReflectComponent>()
        .cloned()
        .ok_or_else(|| format!("{name} is not reflected as a component"))?;
    let type_path = registration.type_info().type_path();

    let mut info: &TypeInfo = registration.type_info();
    let mut steps = Vec::new();
    let mut names = rest.split('.').peekable();

    // Every side of a border at once, by a part alone.
    #[cfg(feature = "ui")]
    if info.type_id() == TypeId::of::<BorderColor>()
        && let Some(part) = part_named(rest)
    {
        let key = name.to_owned();
        return Ok(Place { reflect, type_path, steps, leaf: Leaf::Border(part), key });
    }

    // A component that is one value is gone into without its `0`.
    if let TypeInfo::TupleStruct(tuple) = info
        && tuple.field_len() == 1
        && names.peek() != Some(&"0")
    {
        let inner = tuple.field_at(0).map(bevy_reflect::UnnamedField::type_id);
        info = inner
            .and_then(|inner| registry.get_type_info(inner))
            .ok_or_else(|| format!("{name} holds a value Bevy's registry does not describe"))?;
        steps.push(Step::Index(0));
    }

    let key = |steps: &[Step]| {
        steps.iter().fold(name.to_owned(), |key, step| match step {
            Step::Field(field) => format!("{key}.{field}"),
            Step::Index(index) => format!("{key}.{index}"),
        })
    };
    while let Some(step) = names.next() {
        if info.type_id() == TypeId::of::<Quat>() {
            return Err(format!(
                "{field}: a rotation is keyed by its angles, .x, .y and .z in degrees, or as orientations, not by a quaternion's parts"
            ));
        }
        if info.type_id() == TypeId::of::<Color>() {
            let Some(part) = part_named(step) else {
                return Err(format!("{field}: a color's part is r, g, b or a, not {step}"));
            };
            if names.next().is_some() {
                return Err(format!("{field}: nothing is under a color's part"));
            }
            let key = key(&steps);
            return Ok(Place { reflect, type_path, steps, leaf: Leaf::Color(part), key });
        }
        let inner = match info {
            TypeInfo::Struct(fields) => {
                let found = fields.field(step).ok_or_else(|| {
                    format!("{field}: {} has no field {step}", info.type_path_table().short_path())
                })?;
                steps.push(Step::Field(step.to_owned()));
                found.type_id()
            }
            TypeInfo::TupleStruct(fields) => {
                let found = step
                    .parse::<usize>()
                    .ok()
                    .and_then(|at| fields.field_at(at).map(|found| (at, found)))
                    .ok_or_else(|| {
                        format!(
                            "{field}: {} has no field {step}",
                            info.type_path_table().short_path()
                        )
                    })?;
                steps.push(Step::Index(found.0));
                found.1.type_id()
            }
            _ => {
                return Err(format!(
                    "{field}: {} has nothing a curve can go into",
                    info.type_path_table().short_path()
                ));
            }
        };
        info = registry.get_type_info(inner).ok_or_else(|| {
            format!("{field}: what is at {step} is not described in Bevy's registry")
        })?;
    }

    let leaf = match info.type_id() {
        id if id == TypeId::of::<Color>() => {
            return Err(format!("{field}: a color is written a part at a time, .r, .g, .b or .a"));
        }
        #[cfg(feature = "ui")]
        id if id == TypeId::of::<Val>() => Leaf::Length,
        id if id == TypeId::of::<Rot2>() => Leaf::Angle,
        id if id == TypeId::of::<Quat>() => Leaf::Turn,
        id if is_number(id) => Leaf::Number,
        _ => {
            return Err(format!(
                "{field} is a {}, which is not a number, a color, a length, an angle or a rotation",
                info.type_path_table().short_path()
            ));
        }
    };
    let key = key(&steps);
    Ok(Place { reflect, type_path, steps, leaf, key })
}

/// What a curve writing `field` would start from on `entity`, as a number and the unit of a length:
/// what is shown - the copy a UI document's canvas draws for an element of the draft, where it has
/// one, as its sheets style it - a color's part in sRGB, an angle in degrees, and a length the
/// layout works out read as what it was laid out at, a width or a height in pixels and anything
/// else none; a value of its material's as the material holds it ([`super::material`]). Nothing
/// where it carries no such component, or its material no such value.
///
/// # Errors
///
/// What [`find`] says of a field that is not one.
pub(crate) fn shown(
    world: &World,
    entity: Entity,
    field: &str,
) -> Result<Option<(f32, LengthUnit)>, String> {
    // A value of the material it is drawn with, as the material holds it.
    if super::material::split(field).is_some() {
        return Ok(
            super::material::shown(world, entity, field).map(|value| (value, LengthUnit::Px))
        );
    }

    // One of a rotation's angles, as the inspector reads it out of the quaternion.
    if let Some(axis) = super::rotation::angle_axis(field) {
        let place = find(world, super::rotation::ROTATION)?;
        return Ok(match place.read(world, entity) {
            Some(Held::Turn(rotation)) => {
                Some((super::rotation::to_degrees(rotation)[axis], LengthUnit::Px))
            }
            _ => None,
        });
    }

    // A game's own field, by its field table, which reflection does not reach: one of a turn's
    // angles, read out of its quaternion as a transform's are, or a number as it holds it.
    if let Some(targets) = world.get_resource::<super::CurveTargets>()
        && targets.split(field).is_some()
    {
        if let Some((turn, axis)) = targets.angle_of(field) {
            return Ok(super::game_turn(world, entity, &turn)
                .map(|rotation| (super::rotation::to_degrees(rotation)[axis], LengthUnit::Px)));
        }
        let slot = super::fields::find(world, field)?;
        #[allow(clippy::cast_possible_truncation)]
        return Ok(
            super::fields::read(world, entity, slot).map(|value| (value as f32, LengthUnit::Px))
        );
    }
    let place = find(world, field)?;
    #[cfg(feature = "ui")]
    let drawn = world
        .get_resource::<crate::ui::canvas::Canvas>()
        .and_then(|canvas| canvas.drawn_for(entity))
        .unwrap_or(entity);
    // The canvas is the interface's, which a game built without it has none of.
    #[cfg(not(feature = "ui"))]
    let drawn = entity;
    let Some(held) = place.read(world, drawn) else {
        return Ok(None);
    };
    #[allow(clippy::cast_possible_truncation)]
    let value = match (place.leaf, held) {
        (Leaf::Color(part), Held::Color(color)) => (part_of(color, part), LengthUnit::Px),
        #[cfg(feature = "ui")]
        (Leaf::Border(part), Held::Border(sides)) => (part_of(sides[0], part), LengthUnit::Px),
        (_, Held::Number(number)) => (number as f32, LengthUnit::Px),
        (_, Held::Angle(angle)) => (angle.as_degrees(), LengthUnit::Px),
        #[cfg(feature = "ui")]
        (_, Held::Length(length)) => match length {
            Val::Px(value) => (value, LengthUnit::Px),
            Val::Percent(value) => (value, LengthUnit::Percent),
            Val::Vw(value) => (value, LengthUnit::Vw),
            Val::Vh(value) => (value, LengthUnit::Vh),
            Val::VMin(value) => (value, LengthUnit::VMin),
            Val::VMax(value) => (value, LengthUnit::VMax),
            Val::Em(value) => (value, LengthUnit::Em),
            Val::Rem(value) => (value, LengthUnit::Rem),
            Val::Auto => {
                let laid = crate::ui::canvas::laid(world, entity).map(|laid| laid.size);
                let size = match (field, laid) {
                    ("Node.width", Some(size)) => size.x,
                    ("Node.height", Some(size)) => size.y,
                    _ => 0.0,
                };
                (size, LengthUnit::Px)
            }
        },
        _ => return Ok(None),
    };
    Ok(Some(value))
}

/// The part of a color a name says: `r`, `g`, `b` or `a`.
fn part_named(name: &str) -> Option<Part> {
    match name {
        "r" => Some(Part::Red),
        "g" => Some(Part::Green),
        "b" => Some(Part::Blue),
        "a" => Some(Part::Alpha),
        _ => None,
    }
}

/// `color` with `part` of it `value`, in sRGB.
fn with_part(color: Color, part: Part, value: f32) -> Color {
    let mut srgba = Srgba::from(color);
    match part {
        Part::Red => srgba.red = value,
        Part::Green => srgba.green = value,
        Part::Blue => srgba.blue = value,
        Part::Alpha => srgba.set_alpha(value),
    }
    Color::Srgba(srgba)
}

/// The value of `part` of `color`, in sRGB.
pub(crate) fn part_of(color: Color, part: Part) -> f32 {
    let srgba = Srgba::from(color);
    match part {
        Part::Red => srgba.red,
        Part::Green => srgba.green,
        Part::Blue => srgba.blue,
        Part::Alpha => srgba.alpha,
    }
}

/// Whether `id` is one of the kinds of number a curve writes.
fn is_number(id: TypeId) -> bool {
    [
        TypeId::of::<f32>(),
        TypeId::of::<f64>(),
        TypeId::of::<i8>(),
        TypeId::of::<i16>(),
        TypeId::of::<i32>(),
        TypeId::of::<i64>(),
        TypeId::of::<u8>(),
        TypeId::of::<u16>(),
        TypeId::of::<u32>(),
        TypeId::of::<u64>(),
        TypeId::of::<usize>(),
        TypeId::of::<isize>(),
        TypeId::of::<bool>(),
    ]
    .contains(&id)
}

impl Place {
    /// The component's type, by its full path.
    #[cfg(feature = "ui")]
    pub(crate) fn type_path(&self) -> &'static str {
        self.type_path
    }

    /// The steps down to the value in its component, as bevy_flair writes a property's path:
    /// `.width`, `.0`, a color's part left out; empty for the component itself.
    #[cfg(feature = "ui")]
    pub(crate) fn path(&self) -> String {
        self.steps
            .iter()
            .map(|step| match step {
                Step::Field(name) => format!(".{name}"),
                Step::Index(index) => format!(".{index}"),
            })
            .collect()
    }

    /// What the value is on `entity`; none where it carries no such component.
    pub(crate) fn read(&self, world: &World, entity: Entity) -> Option<Held> {
        let found = world.get_entity(entity).ok()?;
        let component = self.reflect.reflect(found)?;
        let mut at: &dyn PartialReflect = component.as_partial_reflect();
        for step in &self.steps {
            at = match (step, at.reflect_ref()) {
                (Step::Field(name), ReflectRef::Struct(fields)) => fields.field(name)?,
                (Step::Index(index), ReflectRef::TupleStruct(fields)) => fields.field(*index)?,
                _ => return None,
            };
        }
        held(at, self.leaf)
    }

    /// Writes `value` into it on `entity`, marking the component changed; nothing where it carries
    /// no such component, or `value` is not what the place holds.
    pub(crate) fn write(&self, world: &mut World, entity: Entity, value: Held) -> bool {
        let Ok(found) = world.get_entity_mut(entity) else {
            return false;
        };
        let Some(mut component) = self.reflect.reflect_mut(found) else {
            return false;
        };
        let mut at: &mut dyn PartialReflect = component.as_partial_reflect_mut();
        for step in &self.steps {
            let next = match (step, at.reflect_mut()) {
                (Step::Field(name), ReflectMut::Struct(fields)) => fields.field_mut(name),
                (Step::Index(index), ReflectMut::TupleStruct(fields)) => fields.field_mut(*index),
                _ => None,
            };
            let Some(next) = next else {
                return false;
            };
            at = next;
        }
        put(at, value)
    }

    /// `base` with the curve's `value` written in: a number as it is, a color's part into the
    /// color, a length in `unit` and an angle in degrees.
    pub(crate) fn with(&self, base: Held, value: f32, unit: LengthUnit) -> Held {
        // A unit is a length's, which only the interface has.
        #[cfg(not(feature = "ui"))]
        let _ = unit;
        match (self.leaf, base) {
            (Leaf::Number, _) => Held::Number(f64::from(value)),
            #[cfg(feature = "ui")]
            (Leaf::Length, _) => Held::Length(length(value, unit)),
            (Leaf::Angle, _) => Held::Angle(Rot2::degrees(value)),
            (Leaf::Color(part), Held::Color(color)) => Held::Color(with_part(color, part, value)),
            #[cfg(feature = "ui")]
            (Leaf::Border(part), Held::Border(sides)) => {
                Held::Border(sides.map(|side| with_part(side, part, value)))
            }
            #[cfg(feature = "ui")]
            (Leaf::Border(_), other) => other,
            // A rotation is no one number: it is written whole, as a clip's turns make it.
            (Leaf::Color(_) | Leaf::Turn, other) => other,
        }
    }
}

/// A length of `value` in `unit`.
#[cfg(feature = "ui")]
fn length(value: f32, unit: LengthUnit) -> Val {
    match unit {
        LengthUnit::Px => Val::Px(value),
        LengthUnit::Percent => Val::Percent(value),
        LengthUnit::Vw => Val::Vw(value),
        LengthUnit::Vh => Val::Vh(value),
        LengthUnit::VMin => Val::VMin(value),
        LengthUnit::VMax => Val::VMax(value),
        LengthUnit::Em => Val::Em(value),
        LengthUnit::Rem => Val::Rem(value),
    }
}

/// The value at `at` as a place ending at `leaf` holds it.
fn held(at: &dyn PartialReflect, leaf: Leaf) -> Option<Held> {
    match leaf {
        Leaf::Color(_) => at.try_downcast_ref::<Color>().copied().map(Held::Color),
        #[cfg(feature = "ui")]
        Leaf::Border(_) => at
            .try_downcast_ref::<BorderColor>()
            .map(|border| Held::Border([border.top, border.right, border.bottom, border.left])),
        #[cfg(feature = "ui")]
        Leaf::Length => at.try_downcast_ref::<Val>().copied().map(Held::Length),
        Leaf::Angle => at.try_downcast_ref::<Rot2>().copied().map(Held::Angle),
        Leaf::Turn => at.try_downcast_ref::<Quat>().copied().map(Held::Turn),
        Leaf::Number => number(at).map(Held::Number),
    }
}

/// A number, or a flag as 0 or 1, as a wide float.
#[allow(clippy::cast_precision_loss)]
fn number(at: &dyn PartialReflect) -> Option<f64> {
    macro_rules! read {
        ($($kind:ty),*) => {
            $(if let Some(value) = at.try_downcast_ref::<$kind>() {
                return Some(*value as f64);
            })*
        };
    }
    read!(f32, f64, i8, i16, i32, i64, u8, u16, u32, u64, usize, isize);
    at.try_downcast_ref::<bool>().map(|on| if *on { 1.0 } else { 0.0 })
}

/// Writes `value` at `at`, as what is there holds it; false where it holds something else.
#[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
fn put(at: &mut dyn PartialReflect, value: Held) -> bool {
    match value {
        Held::Color(color) => at.try_downcast_mut::<Color>().map(|held| *held = color).is_some(),
        #[cfg(feature = "ui")]
        Held::Border([top, right, bottom, left]) => at
            .try_downcast_mut::<BorderColor>()
            .map(|held| *held = BorderColor { top, right, bottom, left })
            .is_some(),
        #[cfg(feature = "ui")]
        Held::Length(length) => at.try_downcast_mut::<Val>().map(|held| *held = length).is_some(),
        Held::Angle(angle) => at.try_downcast_mut::<Rot2>().map(|held| *held = angle).is_some(),
        Held::Turn(turn) => at.try_downcast_mut::<Quat>().map(|held| *held = turn).is_some(),
        Held::Number(value) => {
            macro_rules! write {
                ($float:ty) => {
                    if let Some(held) = at.try_downcast_mut::<$float>() {
                        *held = value as $float;
                        return true;
                    }
                };
                ($($whole:ty),* ; whole) => {
                    $(if let Some(held) = at.try_downcast_mut::<$whole>() {
                        *held = value.round().clamp(<$whole>::MIN as f64, <$whole>::MAX as f64) as $whole;
                        return true;
                    })*
                };
            }
            write!(f32);
            write!(f64);
            write!(i8, i16, i32, i64, u8, u16, u32, u64, usize, isize; whole);
            at.try_downcast_mut::<bool>().map(|held| *held = value >= 0.5).is_some()
        }
    }
}

#[cfg(test)]
mod tests;
