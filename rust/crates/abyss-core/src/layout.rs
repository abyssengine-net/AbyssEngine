//! Describing a component's fields, so C# can read them without knowing the layout.
//!
//! # The problem this exists to solve
//!
//! A component C# declares is plain data with a layout C# chose, so C# can mirror it exactly. A
//! component *Rust* declares is a different matter. Bevy's own components - and every plugin's -
//! are `#[repr(Rust)]`, which means the compiler is free to reorder fields and insert padding
//! wherever it likes. A C# struct that looks like the Rust one is relying on an accident of the
//! current compiler, and that accident can change on a Bevy upgrade, a Rust upgrade, or a
//! different optimization level. It would be a silent misread of every entity.
//!
//! Declaring `#[repr(C)]` twins of the types it needs does not scale: a renderer means meshes,
//! materials, cameras, lights and handles.
//!
//! # The answer: describe, do not assume
//!
//! A component can carry a **field table** - for each field, its name, its offset in bytes, what
//! kind of value it holds, and how many of them. C# then reads a field at the offset Rust
//! reported, rather than at the offset C# guessed. Nothing is mirrored and nothing is copied; the
//! access is still straight into Bevy's storage.
//!
//! The important property is that the table is *derived*, never written down. Every offset here
//! comes from [`core::mem::offset_of!`], so it is whatever the compiler actually chose for this
//! build. A reordered struct produces a reordered table and C# follows it.
//!
//! # Where a table comes from
//!
//! The engine's contract is the table, not how it was produced, and that is deliberate. Today
//! every table is built with `offset_of!` in the component's own [`DescribedLayout`]
//! implementation - exact, no dependencies, and a few lines per type. It is not the only possible
//! source: `bevy_reflect` can walk an arbitrary `Reflect` component's fields and the offsets can
//! be recovered by subtracting each field's address from the base, which would cover third-party
//! plugin components whose authors never heard of this engine. That path plugs into the same
//! table and would change no C# code at all, which is the reason the seam is drawn here rather
//! than one level up.
//!
//! # What it costs
//!
//! Reading one field of a component is a **strided** access: rows are whole components, so
//! consecutive values of a field are `size_of::<Component>()` apart rather than adjacent. That is
//! slower than the contiguous path C# gets for components it declared itself, and it is the
//! honest price of not owning the layout. Where the engine does own the layout - the `#[repr(C)]`
//! components in [`crate::engine`] - the contiguous path is still there and still preferred.

use core::ffi::CStr;

use crate::error::{AbyssError, AbyssResult};

/// What kind of value a field holds.
///
/// Deliberately a small set of primitives, and an entity. A field whose type is not here cannot be
/// described, which is the correct outcome: the alternative is handing C# an offset and a size it
/// has no way to interpret.
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FieldKind {
    /// 32-bit float.
    F32 = 0,
    /// 64-bit float.
    F64 = 1,
    /// Signed 32-bit integer.
    I32 = 2,
    /// Unsigned 32-bit integer.
    U32 = 3,
    /// Signed 64-bit integer.
    I64 = 4,
    /// Unsigned 64-bit integer.
    U64 = 5,
    /// A byte.
    U8 = 6,
    /// A one-byte boolean.
    Bool = 7,
    /// An entity, as its eight bytes are kept: what `Entity::to_bits` gives, the number C# knows an
    /// entity by. **Read, never written**: it is the engine's to set - a parent through the
    /// hierarchy's commands, which keep `Children` in step - and a value written raw could name no
    /// entity at all, or one the engine does not know it names. Only reflection describes one; a
    /// field table C# declares never holds one.
    Entity = 8,
    /// Signed 8-bit integer.
    I8 = 9,
    /// Signed 16-bit integer.
    I16 = 10,
    /// Unsigned 16-bit integer.
    U16 = 11,
    /// A text, by its handle: eight bytes naming a string the engine keeps. Never a number, so no
    /// curve or condition reads one, and a rebuild carries one only onto a text or a field of bytes.
    /// See [`crate::text`].
    Text = 12,
}

impl FieldKind {
    /// The kind a number names, as `kind as u32` gives it; `None` for one this build does not name.
    pub const fn from_u32(value: u32) -> Option<Self> {
        Some(match value {
            0 => Self::F32,
            1 => Self::F64,
            2 => Self::I32,
            3 => Self::U32,
            4 => Self::I64,
            5 => Self::U64,
            6 => Self::U8,
            7 => Self::Bool,
            8 => Self::Entity,
            9 => Self::I8,
            10 => Self::I16,
            11 => Self::U16,
            12 => Self::Text,
            _ => return None,
        })
    }

    /// Size of one value of this kind, in bytes.
    pub const fn size(self) -> u32 {
        match self {
            Self::U8 | Self::I8 | Self::Bool => 1,
            Self::I16 | Self::U16 => 2,
            Self::F32 | Self::I32 | Self::U32 => 4,
            Self::F64 | Self::I64 | Self::U64 | Self::Entity | Self::Text => 8,
        }
    }
}

/// One field of a component, as the engine reports it across the boundary.
#[derive(Debug, Clone, Copy)]
pub struct FieldDescriptor {
    /// The field's name, null-terminated so it can cross the FFI without copying.
    pub name: &'static CStr,
    /// Byte offset from the start of the component. Derived, never written by hand.
    pub offset: u32,
    /// What kind of value it holds.
    pub kind: FieldKind,
    /// How many of them: 1 for a scalar, `N` for an `[T; N]`.
    pub count: u32,
}

impl FieldDescriptor {
    /// Total size of the field in bytes.
    pub const fn size(&self) -> u32 {
        self.kind.size() * self.count
    }
}

/// Turns a literal byte string into a [`CStr`] at compile time.
///
/// Used by [`describe_layout!`](crate::describe_layout!). Public because the macro expands in the caller's crate, and a
/// const function keeps the expansion free of `unsafe` - a macro that made every user of it write
/// an unchecked conversion would be trading a real safety property for a nicety.
pub const fn field_name(bytes: &'static [u8]) -> &'static CStr {
    match CStr::from_bytes_with_nul(bytes) {
        Ok(name) => name,
        Err(_) => panic!("a field name contained an interior NUL"),
    }
}

/// One field of a component declared by a scripting language, before it is interned.
///
/// The owned counterpart of [`FieldDescriptor`] for the other direction: a component authored in
/// C# has no Rust type to take `offset_of!` against, so the offsets arrive across the boundary.
///
/// **They are still derived rather than written down** - just by the other compiler. The managed
/// side computes each one from the address of the field inside a real value of the struct, which
/// is the same trick [`crate::reflect`] uses on Bevy's own types and for the same reason: a
/// layout that anybody typed out by hand is a layout that goes quietly wrong the day the struct
/// changes.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct DeclaredField {
    /// The field's name, as the language that declared it spells it.
    pub name: String,
    /// Byte offset from the start of the component.
    pub offset: u32,
    /// What kind of value it holds.
    pub kind: FieldKind,
    /// How many of them: 1 for a scalar, `N` for an array.
    pub count: u32,
}

impl DeclaredField {
    /// Total size of the field in bytes, saturating rather than overflowing on a silly count.
    pub fn size(&self) -> u32 {
        self.kind.size().saturating_mul(self.count)
    }
}

/// Checks that a declared table really describes a component of `size` bytes.
///
/// **The engine cannot verify that a field is where it was said to be** - nothing on this side
/// knows the managed struct - so what it checks is the part a wrong answer makes checkable: that
/// every field lies inside the component, that none of them overlap, and that none has a
/// nonsensical count. A generator bug then fails at registration with a message naming the field,
/// rather than at some later read that quietly returns a neighboring field's bytes.
///
/// Overlap is worth rejecting even though these components are plain data and writable in whole:
/// two fields over the same bytes is not a layout, it is a mistake, and an inspector showing both
/// would show one of them changing when the other was edited.
pub fn validate_fields(fields: &[DeclaredField], size: u32) -> AbyssResult<()> {
    let mut seen: Vec<(u32, u32, &str)> = Vec::with_capacity(fields.len());

    for field in fields {
        if field.count == 0 {
            return Err(AbyssError::InvalidFieldTable(format!(
                "field `{}` says it holds no values",
                field.name
            )));
        }

        // A declared component is plain data, written whole; an entity in one could be written as
        // any number.
        if field.kind == FieldKind::Entity {
            return Err(AbyssError::InvalidFieldTable(format!(
                "field `{}` holds an entity, which only the engine's own components describe",
                field.name
            )));
        }

        let end = field.offset.checked_add(field.size()).ok_or_else(|| {
            AbyssError::InvalidFieldTable(format!("field `{}` overflows a u32", field.name))
        })?;

        if end > size {
            return Err(AbyssError::InvalidFieldTable(format!(
                "field `{}` runs to byte {end} of a {size}-byte component",
                field.name
            )));
        }

        if let Some((_, _, other)) =
            seen.iter().find(|(start, stop, _)| field.offset < *stop && *start < end)
        {
            return Err(AbyssError::InvalidFieldTable(format!(
                "fields `{}` and `{other}` cover the same bytes",
                field.name
            )));
        }

        seen.push((field.offset, end, &field.name));
    }

    Ok(())
}

/// A component that can describe its own fields.
///
/// Implemented with [`describe_layout!`](crate::describe_layout!), which is the only way that keeps offsets derived rather
/// than asserted.
pub trait DescribedLayout {
    /// The component's fields, in whatever order the compiler laid them out.
    fn fields() -> &'static [FieldDescriptor];
}

/// Implements [`DescribedLayout`] from a list of fields, deriving every offset.
///
/// The macro exists so that no offset is ever written as a literal. Field names and kinds are
/// declared; positions are taken from the compiler with [`core::mem::offset_of!`], so a struct the
/// compiler reorders produces a reordered table rather than a wrong one.
///
/// # Example
///
/// ```
/// use abyss_core::layout::{DescribedLayout, FieldKind};
/// use abyss_core::describe_layout;
///
/// struct Velocity {
///     linear: [f32; 3],
///     damping: f32,
/// }
///
/// describe_layout!(Velocity {
///     linear: FieldKind::F32 => 3,
///     damping: FieldKind::F32 => 1,
/// });
///
/// assert_eq!(Velocity::fields().len(), 2);
/// assert_eq!(Velocity::fields()[0].count, 3);
/// ```
#[macro_export]
macro_rules! describe_layout {
    ($type:ty { $($field:ident : $kind:expr => $count:expr),* $(,)? }) => {
        impl $crate::layout::DescribedLayout for $type {
            fn fields() -> &'static [$crate::layout::FieldDescriptor] {
                const FIELDS: &[$crate::layout::FieldDescriptor] = &[
                    $($crate::layout::FieldDescriptor {
                        name: $crate::layout::field_name(
                            ::core::concat!(::core::stringify!($field), "\0").as_bytes(),
                        ),
                        offset: ::core::mem::offset_of!($type, $field) as u32,
                        kind: $kind,
                        count: $count,
                    }),*
                ];
                FIELDS
            }
        }
    };
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A layout the compiler is free to rearrange, and almost certainly will: declaration order
    /// mixes alignments, and Rust sorts by alignment to save padding.
    #[allow(dead_code)]
    struct Awkward {
        flag: u8,
        scale: f64,
        tag: u8,
        weight: f32,
    }

    crate::describe_layout!(Awkward {
        flag: FieldKind::U8 => 1,
        scale: FieldKind::F64 => 1,
        tag: FieldKind::U8 => 1,
        weight: FieldKind::F32 => 1,
    });

    #[test]
    fn offsets_are_taken_from_the_compiler_not_from_declaration_order() {
        let fields = Awkward::fields();
        assert_eq!(fields.len(), 4);

        // The point of the whole module. If offsets followed declaration order, `flag` would be
        // at 0 and `scale` at 1 - which would be an unaligned f64 and is exactly what a mirrored
        // C# struct would have assumed.
        let by_name = |name: &str| {
            fields
                .iter()
                .find(|f| f.name.to_str().unwrap() == name)
                .unwrap_or_else(|| panic!("no field {name}"))
        };

        assert_eq!(by_name("scale").offset % 8, 0, "an f64 must land aligned");
        assert_ne!(
            by_name("flag").offset,
            0,
            "the compiler reordered this struct; a table that assumed declaration order would be \
             wrong, which is the failure this exists to prevent",
        );
    }

    #[test]
    fn field_names_survive_the_c_string_round_trip() {
        let names: Vec<&str> = Awkward::fields().iter().map(|f| f.name.to_str().unwrap()).collect();

        assert_eq!(names, ["flag", "scale", "tag", "weight"]);
    }

    #[test]
    fn a_field_reports_its_total_size() {
        let fields = Awkward::fields();
        let scale = fields.iter().find(|f| f.name.to_str().unwrap() == "scale").unwrap();

        assert_eq!(scale.size(), 8);
        assert_eq!(FieldKind::F32.size() * 3, 12);
    }

    fn declared(name: &str, offset: u32, kind: FieldKind, count: u32) -> DeclaredField {
        DeclaredField { name: name.into(), offset, kind, count }
    }

    /// A table that describes the component it came with is accepted, gaps and all.
    ///
    /// Padding is not an error. A managed struct has it for the same reasons a Rust one does, and
    /// a table is not obliged to account for every byte - only to stay inside them.
    #[test]
    fn a_table_that_fits_is_accepted() {
        let fields = [
            declared("linear", 0, FieldKind::F32, 3),
            // Four bytes of padding here, described by nothing.
            declared("mass", 16, FieldKind::F64, 1),
        ];

        assert!(validate_fields(&fields, 24).is_ok());
        assert!(validate_fields(&[], 8).is_ok(), "a component may describe nothing");
    }

    /// A field running past the end of the component is refused, and the message names it.
    #[test]
    fn a_field_past_the_end_is_refused() {
        let fields = [declared("linear", 4, FieldKind::F32, 3)];

        let Err(AbyssError::InvalidFieldTable(why)) = validate_fields(&fields, 8) else {
            panic!("a field running past the end must be refused");
        };

        assert!(why.contains("linear"), "the complaint has to say which field: {why}");
    }

    /// Two fields over the same bytes are refused.
    ///
    /// Not a soundness question - these components are plain data and writable whole - but two
    /// fields over one value is a mistake rather than a layout, and an inspector showing both
    /// would show one changing when the other was edited.
    #[test]
    fn overlapping_fields_are_refused() {
        let fields =
            [declared("first", 0, FieldKind::F64, 1), declared("second", 4, FieldKind::F32, 1)];

        assert!(matches!(validate_fields(&fields, 16), Err(AbyssError::InvalidFieldTable(_))));
    }

    /// Fields that merely touch are not overlapping.
    #[test]
    fn adjacent_fields_are_fine() {
        let fields =
            [declared("first", 0, FieldKind::F32, 1), declared("second", 4, FieldKind::F32, 1)];

        assert!(validate_fields(&fields, 8).is_ok());
    }

    /// Every kind is the number it is across the boundary and back, as wide as the Rust type it
    /// names, and a number past the last names none.
    #[test]
    fn every_kind_is_its_number_and_its_width() {
        let widths = [
            (FieldKind::F32, size_of::<f32>()),
            (FieldKind::F64, size_of::<f64>()),
            (FieldKind::I32, size_of::<i32>()),
            (FieldKind::U32, size_of::<u32>()),
            (FieldKind::I64, size_of::<i64>()),
            (FieldKind::U64, size_of::<u64>()),
            (FieldKind::U8, size_of::<u8>()),
            (FieldKind::Bool, size_of::<bool>()),
            (FieldKind::Entity, size_of::<u64>()),
            (FieldKind::I8, size_of::<i8>()),
            (FieldKind::I16, size_of::<i16>()),
            (FieldKind::U16, size_of::<u16>()),
            (FieldKind::Text, size_of::<u64>()),
        ];
        for (number, (kind, width)) in widths.into_iter().enumerate() {
            assert_eq!(FieldKind::from_u32(number as u32), Some(kind));
            assert_eq!(kind as u32, number as u32);
            assert_eq!(kind.size() as usize, width, "{kind:?}");
        }
        assert_eq!(FieldKind::from_u32(widths.len() as u32), None);
    }

    /// A field claiming to hold nothing is refused rather than ignored.
    #[test]
    fn a_field_of_no_values_is_refused() {
        let fields = [declared("nothing", 0, FieldKind::F32, 0)];

        assert!(matches!(validate_fields(&fields, 8), Err(AbyssError::InvalidFieldTable(_))));
    }

    /// An entity is a kind C# reads by its eight bytes and a declared table never holds: a
    /// declared component is written whole, and an entity written as any number is not one.
    #[test]
    fn an_entity_is_read_by_its_eight_bytes_and_never_declared() {
        assert_eq!(FieldKind::from_u32(8), Some(FieldKind::Entity));
        assert_eq!(FieldKind::Entity.size() as usize, size_of::<bevy_ecs::entity::Entity>());

        let fields = [declared("target", 0, FieldKind::Entity, 1)];
        let Err(AbyssError::InvalidFieldTable(why)) = validate_fields(&fields, 8) else {
            panic!("a declared entity must be refused");
        };
        assert!(why.contains("target"), "{why}");
    }

    /// A count large enough to overflow the arithmetic is refused rather than wrapping.
    #[test]
    fn an_absurd_count_is_refused() {
        let fields = [declared("huge", 0, FieldKind::F64, u32::MAX)];

        assert!(matches!(validate_fields(&fields, 8), Err(AbyssError::InvalidFieldTable(_))));
    }
}
