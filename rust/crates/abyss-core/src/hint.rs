//! What a Rust component and its fields say about themselves: how the inspector shows the fields,
//! and what the fields and the component were called before.
//!
//! # The C# attributes, the Bevy way
//!
//! A component declared from C# says it with attributes - `[Range]`, `[Tooltip]`,
//! `[HideInInspector]` and `[FormerlySerializedAs]` (`Abyss.Core.FieldHint`). A Rust component says
//! it with attributes of the same names, written as Bevy's custom attributes, which reflection
//! keeps with the field they are on (bevy_reflect 0.20.1, `src/attributes.rs:12-37`):
//!
//! ```
//! use abyss_core::hint::{FormerlySerializedAs, HideInInspector, Range, Tooltip};
//! # use bevy_ecs::{component::Component, reflect::ReflectComponent};
//! # use bevy_reflect::{Reflect, std_traits::ReflectDefault};
//!
//! #[derive(Component, Reflect, Default)]
//! #[reflect(Component, Default)]
//! struct Orbit {
//!     #[reflect(@Range(0.0, 10.0))]
//!     #[reflect(@Tooltip("How fast it goes round, in radians a second."))]
//!     speed: f32,
//!     #[reflect(@FormerlySerializedAs("distance"))]
//!     radius: f32,
//!     #[reflect(@HideInInspector)]
//!     turns: u32,
//! }
//! ```
//!
//! A game's plugin reaches them from `abyss_ffi`.
//!
//! # More attributes
//!
//! - `ColorUsage(alpha, hdr)`, on a field holding Bevy's `Color`: whether the picker shows alpha,
//!   and whether it is HDR, picked with an intensity that takes it past 1. An emission color is
//!   `#[reflect(@ColorUsage(false, true))]`. C# components hold no colors yet, so it has no C#
//!   twin.
//! - `AssetRef(kind)`, on a field of two `u64`s holding a file's identity (its first and last eight
//!   bytes): the Inspector shows a slot that accepts files of that kind, and a scene writes the
//!   file with its path beside its identity, like a C# `PrefabRef` field.
//!   `#[reflect(@AssetRef("audio"))]` names a sound clip, `"prefab"` a prefab or model,
//!   `"controller"` an animator controller, `"ui"` a UI document, and `"file"` a file read as it
//!   is, as a C# `FileRef` names one.
//! - `FileKind(ending)`, beside `AssetRef("file")`: the ending of the files its slot takes, its dot
//!   included, as a C# `FileKind` attribute says it. A Terrain's file is
//!   `#[reflect(@AssetRef("file"), @FileKind(".abyterrain"))]`.
//! - `EntitySlot`, on a `u64` field holding an entity's bits (`Entity::to_bits`), 0 for none, like
//!   a C# `EntityRef` field: the Inspector shows a slot that accepts an entity dragged from the
//!   hierarchy or picked from a list, a scene writes it by its scene identity, and the editor
//!   repoints it when the entity is recreated. Read it with `Entity::try_from_bits`, which maps 0
//!   to none.
//! - `VariantDefault(n)`, on a number inside an enum variant: its starting value when the variant
//!   is chosen, in the Inspector or by a scene that writes only part of it, where the type's
//!   default would be wrong. A sphere's radius is `#[reflect(@VariantDefault(1.0))]`, so a chosen
//!   sphere is a unit across, not a point. A C# field starts at its initializer, and a struct's
//!   fields at its `Default`, so neither needs it (see [`crate::choice`]).
//!
//! On a field of the wrong type, each is logged and ignored.
//!
//! # Read like a C# field's
//!
//! The engine reports them (`hints_of`), and the C# side keeps them as a C# attribute's hints, so
//! everything reading a C# field's hints reads a Rust field's the same way. In the Inspector, a
//! ranged number is a slider kept inside the range, a tooltip shows when hovering the field's name,
//! and a hidden field is left out of the Normal view but shown in Debug. In scenes: a game's Rust
//! loads once, when the editor starts, so two builds of a Rust component never meet in one editor,
//! and an old name appears only in a scene or prefab written before the rename, where it is read by
//! the C# rule: a name the component still has wins, and an old one counts only when the file does
//! not also name its successor.
//!
//! A struct inside a component is flattened into dotted names (`crate::reflect`), and an attribute
//! can be on either level. Hiding the component's `center` hides everything inside it, and a
//! tooltip there is the row's. An old name on `center` renames everything inside, and one on the
//! struct's `x` renames that part under the struct's current name (`center.left` is now
//! `center.x`), the same shape as a C# component's hints. A field holding an enum can have a
//! tooltip, be hidden and have an old name; its path is where `crate::choice` finds the enum.
//!
//! A C# component's hints are checked at registration, and invalid ones refused there. A Rust
//! type's attributes are read only here, at run time, so invalid ones are logged and ignored, for
//! the same reasons: a range on a non-number, one whose ends are not two numbers in ascending
//! order, or one on an integer field with no integer inside it; and an old name that is empty or
//! starts or ends with a dot.
//!
//! # A component renamed
//!
//! On the type rather than a field, `@FormerlySerializedAs` gives the component's former name, as a
//! C# component does with `[FormerlySerializedAs]` on its struct:
//!
//! ```
//! # use abyss_core::hint::FormerlySerializedAs;
//! # use bevy_ecs::{component::Component, reflect::ReflectComponent};
//! # use bevy_reflect::{Reflect, std_traits::ReflectDefault};
//! #[derive(Component, Reflect, Default)]
//! #[reflect(Component, Default, @FormerlySerializedAs("Orbit"))]
//! struct Circling {
//!     speed: f32,
//! }
//! ```
//!
//! Scenes name components by name, so a scene or prefab written before the rename names a component
//! nothing is called now. It is found by its former name ([`formerly_named`]), by the same rule as
//! a field's: a current name wins.
//!
//! # One of each per field
//!
//! Bevy keeps one custom attribute of each type per field: "Attributes are stored by their
//! [`TypeId`]. Because of this, there can only be one attribute per type"
//! (`src/attributes.rs:17-18`), and a second "will overwrite any existing attribute of the same
//! type" (`:46`). A field needs only one range, tooltip and marker. An old name is the one case
//! where a C# field can give several: a Rust field gives one, and of two `@FormerlySerializedAs` on
//! a field only the last is kept. A field renamed a second time names the name its files hold,
//! which is the one before this rename once every scene and prefab has been saved again.

use core::any::TypeId;
use std::collections::HashMap;
use std::sync::{Arc, Mutex, OnceLock};

use bevy_color::Color;
use bevy_ecs::component::ComponentId;
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent, ReflectResource};
use bevy_ecs::world::World;
use bevy_reflect::attributes::CustomAttributes;
use bevy_reflect::{Reflect, TypeInfo};

use crate::reflect::{Registered, join};

/// How deep a type is followed looking for hints, before giving up.
///
/// The bound [`crate::choice`] follows a type to, for the reason it gives: a recursive type would
/// otherwise be followed forever.
const MAXIMUM_DEPTH: usize = 8;

/// The two ends a number's slider goes between, as a C# field's `[Range(min, max)]`:
/// `#[reflect(@Range(0.0, 10.0))]`. See the module docs.
///
/// On a whole-number field the slider stops at the whole numbers inside it, as it does for a C#
/// field.
#[derive(Reflect, Debug, Clone, Copy, PartialEq)]
pub struct Range(pub f64, pub f64);

/// What to say when the pointer rests on a field's name, as a C# field's `[Tooltip]`:
/// `#[reflect(@Tooltip("How far from the center, in meters."))]`. See the module docs.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct Tooltip(pub &'static str);

/// Leaves a field out of the inspector's Normal view, as a C# field's `[HideInInspector]`:
/// `#[reflect(@HideInInspector)]`. Debug still shows it, and a scene still keeps it.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct HideInInspector;

/// What a field of a Rust component was called before, as a C# field's `[FormerlySerializedAs]`:
/// `#[reflect(@FormerlySerializedAs("distance"))]`. See the module docs.
///
/// The name is as the field would be written in a scene then, below the struct the field is in:
/// `"distance"`, not `"center.distance"`. It may itself be dotted, for a field that was inside a
/// struct and is not now.
///
/// **On the component itself** it is what the component was called:
/// `#[reflect(Component, Default, @FormerlySerializedAs("Orbit"))]` on a type renamed from `Orbit`,
/// the name a scene or a prefab written before the rename holds it under. See
/// [`formerly_named`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct FormerlySerializedAs(pub &'static str);

/// How a color is shown: whether its alpha is picked, and whether it is an HDR color, picked with
/// an intensity that takes its light past 1. `#[reflect((false, true))]` on a field holding Bevy's
/// [`Color`] is an emission's color. See the module docs.
///
/// Without it a color's alpha is picked and it is not HDR; a color holding light past 1 is
/// picked as an HDR one whatever it says, so nothing it holds is cut.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct ColorUsage(pub bool, pub bool);

/// What kind of file a field of two `u64`s names by its identity: `"audio"`, a sound clip,
/// `"prefab"`, a prefab or a model, `"controller"`, an animator controller, `"ui"`, a UI
/// document, `"rendertexture"`, a render texture, `"video"`, a video, or `"file"`, a file read as
/// it is. `#[reflect(@AssetRef("audio"))]`. See the module docs.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct AssetRef(pub &'static str);

/// The kinds of file [`AssetRef`] can name.
pub const ASSET_KINDS: [&str; 7] =
    ["audio", "prefab", "controller", "ui", "rendertexture", "video", "file"];

/// The ending of the files a field naming a `"file"` by its identity takes, its dot included:
/// `#[reflect(@AssetRef("file"), @FileKind(".abyterrain"))]`. See the module docs.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct FileKind(pub &'static str);

/// A `u64` field that names a bus of the game's mix by its identity, which the inspector shows as a
/// list of the buses by their names: an Audio Source's Output. `#[reflect(@AudioBusRef)]`. See
/// [`crate::audio::bus`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct AudioBusRef;

/// A `u64` field that names an input action of the game's by its identity, 0 for none, which the
/// inspector shows as a list of the actions by their paths: a Look Control's Look Action.
/// `#[reflect(@InputActionRef)]`. See [`crate::input::actions`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct InputActionRef;

/// A `u32` field that names a sorting layer of the project's by its identity, which the inspector
/// shows as a list of the layers by their names: a sprite's Sorting Layer.
/// `#[reflect(@SortingLayerRef)]`. See [`crate::sprite::SortingLayers`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct SortingLayerRef;

/// A `u64` field that names an entity by its bits, 0 for none, which the inspector shows as a slot
/// an entity is dragged onto and a scene keeps by the entity's identity in it, as a C# `EntityRef`
/// field: a camera's Target. `#[reflect(@EntitySlot)]`. See the module docs.
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct EntitySlot;

/// What a number inside an enum's variant starts as when the variant is chosen, in place of what
/// its type makes by default: `#[reflect(@VariantDefault(1.0))]` on a sphere's radius, so a sphere
/// picked is a unit across and not a point. Cast to the field's own kind of number. See the module
/// docs and [`crate::choice`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq)]
pub struct VariantDefault(pub f64);

/// A `u32` field that is a mask of the project's 32 layers, a bit each, which the inspector shows
/// as a list of the layers by their names to tick, under Nothing and Everything: a camera's Culling
/// Mask. `#[reflect(@LayerMaskRef)]`. See [`crate::layer`].
#[derive(Reflect, Debug, Clone, Copy, PartialEq, Eq)]
pub struct LayerMaskRef;

/// What one field of a component says about itself.
#[derive(Debug, Clone, PartialEq, Default)]
pub struct FieldHint {
    /// The field as it is now, dotted through any nesting, as a scene writes it.
    pub field: String,
    /// The slider's ends, from [`Range`].
    pub range: Option<(f64, f64)>,
    /// What to say when the pointer rests on it, from [`Tooltip`].
    pub tooltip: Option<&'static str>,
    /// Whether the Normal view leaves it out, from [`HideInInspector`].
    pub hidden: bool,
    /// What a scene written before a rename calls it, dotted the same way, from
    /// [`FormerlySerializedAs`].
    pub was: Option<String>,
    /// Whether its alpha is picked, and whether it is HDR, from [`ColorUsage`].
    pub color: Option<(bool, bool)>,
    /// What kind of file it names by its identity, from [`AssetRef`].
    pub asset: Option<&'static str>,
    /// The ending of the files it takes, for a field naming a `"file"`, from [`FileKind`].
    pub file_kind: Option<&'static str>,
    /// Whether it names a bus of the mix by its identity, from [`AudioBusRef`].
    pub bus: bool,
    /// Whether it names an input action by its identity, from [`InputActionRef`].
    pub action: bool,
    /// Whether it names a sorting layer by its identity, from [`SortingLayerRef`].
    pub sorting_layer: bool,
    /// Whether it is a mask of the project's layers, from [`LayerMaskRef`].
    pub layer_mask: bool,
    /// Whether it names an entity by its bits, from [`EntitySlot`].
    pub entity: bool,
}

impl FieldHint {
    fn says_anything(&self) -> bool {
        self.range.is_some()
            || self.tooltip.is_some()
            || self.hidden
            || self.was.is_some()
            || self.color.is_some()
            || self.asset.is_some()
            || self.file_kind.is_some()
            || self.bus
            || self.action
            || self.sorting_layer
            || self.layer_mask
            || self.entity
    }
}

/// What a component's fields say about themselves, found through its type: outermost first, in
/// the order the fields are declared, one entry a field that says anything.
///
/// Empty for a component Bevy's registry cannot reach, and for one declared from C#, which says
/// all of it on its own side. What cannot be right is said in the log and left out; see the module
/// docs.
///
/// Built once per type and kept, as field tables are.
pub fn hints_of(world: &World, component: ComponentId) -> Arc<[FieldHint]> {
    let Some(type_id) = world.components().get_info(component).and_then(|info| info.type_id())
    else {
        return Arc::from([]);
    };

    if let Some(found) = cache().lock().expect("hint cache").get(&type_id) {
        return found.clone();
    }

    let Some(registry) = world.get_resource::<AppTypeRegistry>() else {
        return Arc::from([]);
    };
    let registry = registry.read();

    let Some(registration) = registry.get(type_id) else {
        return Arc::from([]);
    };

    let info = registration.type_info();
    let mut found = Vec::new();
    find(info, info, "", 0, &mut found);

    // Two threads describing the same type at once both build it; they are equal, so keeping
    // whichever arrived first is correct.
    cache().lock().expect("hint cache").entry(type_id).or_insert(found.into()).clone()
}

/// [`hints_of`]' answer as JSON - `[{"field": "speed", "range": [0.0, 10.0], "tooltip": "..."}]`,
/// with `"hidden": true` and `"was": "..."` where a field says them - which is how it crosses the
/// boundary.
pub fn hints_json(hints: &[FieldHint]) -> String {
    let entries: Vec<serde_json::Value> = hints
        .iter()
        .map(|hint| {
            let mut entry = serde_json::Map::new();
            entry.insert("field".into(), hint.field.clone().into());
            if let Some((min, max)) = hint.range {
                entry.insert("range".into(), serde_json::json!([min, max]));
            }
            if let Some(tooltip) = hint.tooltip {
                entry.insert("tooltip".into(), tooltip.into());
            }
            if hint.hidden {
                entry.insert("hidden".into(), true.into());
            }
            if let Some(was) = &hint.was {
                entry.insert("was".into(), was.clone().into());
            }
            if let Some((alpha, hdr)) = hint.color {
                entry.insert("color".into(), serde_json::json!({ "alpha": alpha, "hdr": hdr }));
            }
            if let Some(kind) = hint.asset {
                entry.insert("asset".into(), kind.into());
            }
            if let Some(ending) = hint.file_kind {
                entry.insert("fileKind".into(), ending.into());
            }
            if hint.bus {
                entry.insert("bus".into(), true.into());
            }
            if hint.action {
                entry.insert("action".into(), true.into());
            }
            if hint.sorting_layer {
                entry.insert("sortingLayer".into(), true.into());
            }
            if hint.layer_mask {
                entry.insert("layerMask".into(), true.into());
            }
            if hint.entity {
                entry.insert("entity".into(), true.into());
            }
            serde_json::Value::Object(entry)
        })
        .collect();

    serde_json::Value::Array(entries).to_string()
}

/// Every component the registry knows that says it was called `name` before: a type renamed, saying
/// `#[reflect(@FormerlySerializedAs("..."))]` on itself rather than on a field.
///
/// **What a scene looks for when no component has a name it holds**, as it looks a field up by the
/// name it had: a file written before the rename names the component as it was. A name a
/// component has now comes first, so this is asked only once nothing answers to the name; and
/// several answers are the caller's to refuse, since nothing says which was meant.
///
/// A struct, a tuple struct or an enum can say it, which are the types a derive gives custom
/// attributes to (bevy_reflect_derive 0.20.1, `src/container_attributes.rs:228-229`;
/// bevy_reflect 0.20.1, `src/structs.rs:207`, `src/tuple_struct.rs:152`,
/// `src/enums/enum_trait.rs:264`). Only components, and not resources, as
/// [`crate::reflect::component_named`] finds them. An empty name finds nothing, since no file names
/// a component by nothing.
pub fn formerly_named(world: &World, name: &str) -> Vec<Registered> {
    let Some(registry) = world.get_resource::<AppTypeRegistry>() else {
        return Vec::new();
    };
    let registry = registry.read();

    let mut found: Vec<(&'static str, Registered)> = registry
        .iter()
        .filter(|registration| registration.data::<ReflectResource>().is_none())
        .filter(|registration| {
            let attributes = match registration.type_info() {
                TypeInfo::Struct(info) => info.custom_attributes(),
                TypeInfo::TupleStruct(info) => info.custom_attributes(),
                TypeInfo::Enum(info) => info.custom_attributes(),
                _ => return false,
            };

            attributes
                .get::<FormerlySerializedAs>()
                .is_some_and(|FormerlySerializedAs(was)| !was.is_empty() && *was == name)
        })
        .filter_map(|registration| {
            let reflect = registration.data::<ReflectComponent>()?;
            let found = match world.components().get_id(registration.type_id()) {
                Some(id) => Registered::Id(id),
                None => Registered::Unregistered(reflect.clone()),
            };

            Some((registration.type_info().type_path(), found))
        })
        .collect();

    // In one order whatever order the registry keeps, so an answer of several is said the same way
    // at every open.
    found.sort_by_key(|(path, _)| *path);
    found.into_iter().map(|(_, registered)| registered).collect()
}

/// Walks a type's structs for every field that says something about itself.
fn find(
    component: &'static TypeInfo,
    info: &'static TypeInfo,
    path: &str,
    depth: usize,
    out: &mut Vec<FieldHint>,
) {
    if depth > MAXIMUM_DEPTH {
        return;
    }

    match info {
        TypeInfo::Struct(structure) => {
            for field in structure.iter() {
                let at = join(path, field.name());
                read(component, field.custom_attributes(), field.type_info(), path, &at, out);
                if let Some(inner) = field.type_info() {
                    find(component, inner, &at, depth + 1, out);
                }
            }
        }
        TypeInfo::TupleStruct(tuple) => {
            for (index, field) in tuple.iter().enumerate() {
                let at = join(path, &index.to_string());
                read(component, field.custom_attributes(), field.type_info(), path, &at, out);
                if let Some(inner) = field.type_info() {
                    find(component, inner, &at, depth + 1, out);
                }
            }
        }
        // A plain tuple's fields carry no attributes, but a struct inside one can.
        TypeInfo::Tuple(tuple) => {
            for (index, field) in tuple.iter().enumerate() {
                if let Some(inner) = field.type_info() {
                    find(component, inner, &join(path, &index.to_string()), depth + 1, out);
                }
            }
        }
        _ => {}
    }
}

/// Reads one field's attributes, keeping what can be right and saying what cannot.
fn read(
    component: &TypeInfo,
    attributes: &CustomAttributes,
    field_type: Option<&'static TypeInfo>,
    path: &str,
    field: &str,
    out: &mut Vec<FieldHint>,
) {
    let name = || format!("{}.{field}", component.type_path_table().short_path());
    let mut hint = FieldHint { field: field.to_string(), ..FieldHint::default() };

    if let Some(Range(min, max)) = attributes.get::<Range>() {
        match fits(*min, *max, field_type) {
            Ok(()) => hint.range = Some((*min, *max)),
            Err(why) => bevy_log::warn!(
                "{} has a range from {min} to {max}, which {why}, so it is shown without one",
                name()
            ),
        }
    }

    if let Some(Tooltip(text)) = attributes.get::<Tooltip>() {
        hint.tooltip = Some(text);
    }

    hint.hidden = attributes.contains::<HideInInspector>();

    if let Some(ColorUsage(alpha, hdr)) = attributes.get::<ColorUsage>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<Color>()) {
            hint.color = Some((*alpha, *hdr));
        } else {
            bevy_log::warn!(
                "{} says how a color is shown, and holds no Color, so it is shown as it was",
                name()
            );
        }
    }

    if attributes.contains::<AudioBusRef>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<u64>()) {
            hint.bus = true;
        } else {
            bevy_log::warn!("{} names a bus, and holds no u64, so it is shown as it was", name());
        }
    }

    if attributes.contains::<InputActionRef>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<u64>()) {
            hint.action = true;
        } else {
            bevy_log::warn!(
                "{} names an input action, and holds no u64, so it is shown as it was",
                name()
            );
        }
    }

    if attributes.contains::<EntitySlot>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<u64>()) {
            hint.entity = true;
        } else {
            bevy_log::warn!(
                "{} names an entity, and holds no u64, so it is shown as it was",
                name()
            );
        }
    }

    if attributes.contains::<SortingLayerRef>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<u32>()) {
            hint.sorting_layer = true;
        } else {
            bevy_log::warn!(
                "{} names a sorting layer, and holds no u32, so it is shown as it was",
                name()
            );
        }
    }

    if attributes.contains::<LayerMaskRef>() {
        if field_type.is_some_and(|info| info.type_id() == TypeId::of::<u32>()) {
            hint.layer_mask = true;
        } else {
            bevy_log::warn!(
                "{} is a mask of the layers, and holds no u32, so it is shown as it was",
                name()
            );
        }
    }

    if let Some(AssetRef(kind)) = attributes.get::<AssetRef>() {
        if !ASSET_KINDS.contains(kind) {
            bevy_log::warn!(
                "{} names a file of the kind '{kind}', which is not one of {}, so it is shown as \
                 its numbers",
                name(),
                ASSET_KINDS.join(" or ")
            );
        } else if field_type.is_some_and(|info| info.type_id() == TypeId::of::<[u64; 2]>()) {
            hint.asset = Some(kind);
            if let Some(FileKind(ending)) = attributes.get::<FileKind>() {
                if *kind == "file" && ending.starts_with('.') && ending.len() > 1 {
                    hint.file_kind = Some(ending);
                } else {
                    bevy_log::warn!(
                        "{} says its files end in '{ending}', which only a field naming a \
                         'file' by an ending starting with a dot says, so its slot takes any file",
                        name()
                    );
                }
            }
        } else {
            bevy_log::warn!(
                "{} names a file, and holds no [u64; 2], so it is shown as it was",
                name()
            );
        }
    }

    if let Some(FormerlySerializedAs(was)) = attributes.get::<FormerlySerializedAs>() {
        if was.is_empty() || was.starts_with('.') || was.ends_with('.') {
            bevy_log::warn!(
                "{} says it was called '{was}', which is no name, so a scene naming it is not \
                 read into it",
                name()
            );
        } else {
            hint.was = Some(join(path, was));
        }
    }

    if hint.says_anything() {
        out.push(hint);
    }
}

/// Whether a range can be on a field of this type: why not, if it cannot.
fn fits(min: f64, max: f64, field_type: Option<&'static TypeInfo>) -> Result<(), &'static str> {
    let Some(whole) = field_type.and_then(|info| whole_number(info.type_id())) else {
        return Err("is on something that is not a number");
    };

    if !(min.is_finite() && max.is_finite() && min <= max) {
        return Err("holds no value");
    }

    if whole && min.ceil() > max.floor() {
        return Err("holds no whole number");
    }

    Ok(())
}

/// Whether a type is a number the inspector shows, and a whole one: `None` for anything else, a
/// `bool` included. The primitives `crate::reflect` puts in a field table.
fn whole_number(id: TypeId) -> Option<bool> {
    if id == TypeId::of::<f32>() || id == TypeId::of::<f64>() {
        return Some(false);
    }

    [
        TypeId::of::<i32>(),
        TypeId::of::<u32>(),
        TypeId::of::<i64>(),
        TypeId::of::<u64>(),
        TypeId::of::<u8>(),
        TypeId::of::<isize>(),
        TypeId::of::<usize>(),
    ]
    .contains(&id)
    .then_some(true)
}

fn cache() -> &'static Mutex<HashMap<TypeId, Arc<[FieldHint]>>> {
    static CACHE: OnceLock<Mutex<HashMap<TypeId, Arc<[FieldHint]>>>> = OnceLock::new();
    CACHE.get_or_init(Mutex::default)
}

#[cfg(test)]
mod tests {
    use bevy_ecs::component::Component;
    use bevy_ecs::reflect::ReflectComponent;
    use bevy_reflect::std_traits::ReflectDefault;

    use super::*;

    /// A component whose fields say how they are shown, and one what it was called.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Circuit {
        #[reflect(@FormerlySerializedAs("distance"))]
        #[reflect(@Tooltip("How far from the center."))]
        radius: f32,
        #[reflect(@Range(0.0, 10.0))]
        speed: f32,
        #[reflect(@Range(1.0, 5.0))]
        laps: u32,
        #[reflect(@HideInInspector)]
        turns: f32,
        plain: f32,
    }

    /// A point, whose own field was renamed and says how it is shown.
    #[derive(Reflect, Debug, Default)]
    #[reflect(Default)]
    struct Point {
        #[reflect(@FormerlySerializedAs("left"))]
        #[reflect(@Tooltip("Across."))]
        x: f32,
        y: f32,
    }

    /// A way of going round, held in a field that was renamed.
    #[derive(Reflect, Debug, Default)]
    #[reflect(Default)]
    enum Pace {
        #[default]
        Slow,
        Fast,
    }

    /// A component holding a struct and an enum, both renamed, and a tuple of structs.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Course {
        #[reflect(@FormerlySerializedAs("middle"))]
        #[reflect(@HideInInspector)]
        center: Point,
        #[reflect(@FormerlySerializedAs("kind"))]
        #[reflect(@Tooltip("How fast."))]
        pace: Pace,
        ends: (Point, Point),
    }

    /// A tuple struct, whose fields are named by their places.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Span(f32, #[reflect(@FormerlySerializedAs("0"))] f32);

    /// A component whose fields say what cannot be right.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Wrong {
        #[reflect(@FormerlySerializedAs(""))]
        a: f32,
        #[reflect(@FormerlySerializedAs(".b"))]
        b: f32,
        #[reflect(@FormerlySerializedAs("c."))]
        c: f32,
        #[reflect(@FormerlySerializedAs("old.d"))]
        d: f32,
        #[reflect(@Range(0.0, 1.0))]
        on: bool,
        #[reflect(@Range(0.0, 1.0))]
        pace: Pace,
        #[reflect(@Range(5.0, 1.0))]
        backwards: f32,
        #[reflect(@Range(0.0, f64::NAN))]
        nothing: f32,
        #[reflect(@Range(0.2, 0.8))]
        count: i32,
        #[reflect(@Range(0.2, 0.8))]
        share: f32,
        #[reflect(@ColorUsage(true, true))]
        bright: f32,
    }

    /// A lamp: its glow an HDR color with no alpha, its tint a color that says nothing.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Lamp {
        #[reflect(@ColorUsage(false, true))]
        glow: Color,
        tint: Color,
    }

    /// A speaker: its clip a sound clip's identity, its spawn a prefab's, and three that cannot
    /// name a file: one holding one number, one naming no kind of file there is, and one named
    /// right on what is not two numbers.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Speaker {
        #[reflect(@AssetRef("audio"))]
        clip: [u64; 2],
        #[reflect(@AssetRef("prefab"))]
        spawn: [u64; 2],
        #[reflect(@AssetRef("audio"))]
        one: u64,
        #[reflect(@AssetRef("texture"))]
        image: [u64; 2],
        #[reflect(@AssetRef("audio"))]
        three: [u64; 3],
    }

    /// A ground: its heights a file of its own kind, and two that say a kind of file wrongly: one
    /// naming a sound clip, and one whose ending has no dot.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Ground {
        #[reflect(@AssetRef("file"), @FileKind(".heights"))]
        heights: [u64; 2],
        #[reflect(@AssetRef("audio"), @FileKind(".heights"))]
        sound: [u64; 2],
        #[reflect(@AssetRef("file"), @FileKind("heights"))]
        undotted: [u64; 2],
    }

    /// A component whose number names a bus of the mix, and whose numbers of another kind say so
    /// wrongly.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Mixer {
        #[reflect(@AudioBusRef)]
        output: u64,
        #[reflect(@AudioBusRef)]
        small: u32,
        #[reflect(@AudioBusRef)]
        pair: [u64; 2],
    }

    /// A component whose number names an input action, and whose number of another kind says so
    /// wrongly.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Steering {
        #[reflect(@InputActionRef)]
        turn: u64,
        #[reflect(@InputActionRef)]
        small: u32,
    }

    /// A component whose number names an entity, and whose numbers of another kind say so wrongly.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Follower {
        #[reflect(@EntitySlot)]
        target: u64,
        #[reflect(@EntitySlot)]
        small: u32,
        #[reflect(@EntitySlot)]
        pair: [u64; 2],
    }

    /// A component whose number names a sorting layer, and whose number of another kind says so
    /// wrongly.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Layered {
        #[reflect(@SortingLayerRef)]
        layer: u32,
        #[reflect(@SortingLayerRef)]
        wide: u64,
    }

    /// A mask of the layers, said right and wrongly.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Masked {
        #[reflect(@LayerMaskRef)]
        mask: u32,
        #[reflect(@LayerMaskRef)]
        loose: f32,
    }

    /// A component that says nothing, and one the registry does not know.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default)]
    struct Plain {
        value: f32,
    }

    #[derive(Component, Debug, Default)]
    struct Unregistered;

    /// Components renamed, each saying what it was called: a struct, a tuple struct and an enum,
    /// two of them once one name.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default, @FormerlySerializedAs("Orbit"))]
    struct Circling {
        speed: f32,
    }

    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default, @FormerlySerializedAs("Stretch"))]
    struct Reach(f32);

    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default, @FormerlySerializedAs("Stretch"))]
    enum Gait {
        #[default]
        Walk,
        Run,
    }

    /// A resource saying what it was called, which is no component a scene holds.
    #[derive(bevy_ecs::resource::Resource, Reflect, Debug, Default)]
    #[reflect(Resource, Default, @FormerlySerializedAs("Score"))]
    struct Tally(u32);

    /// A type saying it was called nothing, and one saying it of a field only.
    #[derive(Component, Reflect, Debug, Default)]
    #[reflect(Component, Default, @FormerlySerializedAs(""))]
    struct Nameless;

    fn world() -> World {
        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<Circuit>();
        registry.write().register::<Course>();
        registry.write().register::<Span>();
        registry.write().register::<Wrong>();
        registry.write().register::<Plain>();
        registry.write().register::<Lamp>();
        registry.write().register::<Speaker>();
        registry.write().register::<Ground>();
        registry.write().register::<Mixer>();
        registry.write().register::<Steering>();
        registry.write().register::<Follower>();
        registry.write().register::<Layered>();
        registry.write().register::<Masked>();
        registry.write().register::<Circling>();
        registry.write().register::<Reach>();
        registry.write().register::<Gait>();
        registry.write().register::<Tally>();
        registry.write().register::<Nameless>();
        world.insert_resource(registry);
        world
    }

    /// The type paths of what a name finds, whether or not the world has stored them yet.
    fn formerly(world: &World, name: &str) -> Vec<&'static str> {
        let found = formerly_named(world, name);
        let registry = world.resource::<AppTypeRegistry>().read();
        found
            .into_iter()
            .map(|found| match found {
                Registered::Id(id) => {
                    let type_id = world.components().get_info(id).and_then(|info| info.type_id());
                    registry
                        .get(type_id.expect("a Rust type"))
                        .expect("registered")
                        .type_info()
                        .type_path()
                }
                Registered::Unregistered(_) => "(not stored yet)",
            })
            .collect()
    }

    /// A component renamed is found by the name it had, a struct, a tuple struct or an enum; one
    /// name two had finds both, in the order of their type paths; and a name only a field had, a
    /// resource had, or no type had finds nothing.
    #[test]
    fn a_component_is_found_by_the_name_it_had() {
        let mut world = world();
        world.register_component::<Circling>();
        world.register_component::<Reach>();
        world.register_component::<Gait>();

        let path = |name: &str| format!("abyss_core::hint::tests::{name}");
        assert_eq!(formerly(&world, "Orbit"), vec![path("Circling")]);
        assert_eq!(formerly(&world, "Stretch"), vec![path("Gait"), path("Reach")]);

        assert!(formerly(&world, "Circling").is_empty(), "a name it has now is no old one");
        assert!(
            formerly(&world, "distance").is_empty(),
            "a field's old name is not the component's"
        );
        assert!(formerly(&world, "Score").is_empty(), "a resource is no component");
        assert!(formerly(&world, "").is_empty(), "no file names a component by nothing");
        assert!(formerly(&world, "Nowhere").is_empty());
    }

    /// A type the world has not stored is found all the same, for the caller to give an id.
    #[test]
    fn a_component_not_stored_yet_is_found_by_the_name_it_had() {
        let world = world();
        assert_eq!(formerly(&world, "Orbit"), vec!["(not stored yet)"]);
    }

    fn hints<T: Component>(world: &mut World) -> Vec<FieldHint> {
        let id = world.register_component::<T>();
        hints_of(world, id).to_vec()
    }

    fn hint(field: &str) -> FieldHint {
        FieldHint { field: field.to_string(), ..FieldHint::default() }
    }

    fn was(field: &str, was: &str) -> (String, String) {
        (field.to_string(), was.to_string())
    }

    fn names(hints: &[FieldHint]) -> Vec<(String, String)> {
        hints.iter().filter_map(|hint| Some((hint.field.clone(), hint.was.clone()?))).collect()
    }

    /// A range, a tooltip and a mark, each on the field it is on, with nothing for a field that
    /// says nothing.
    #[test]
    fn a_field_says_how_it_is_shown() {
        let mut world = world();
        assert_eq!(
            hints::<Circuit>(&mut world),
            vec![
                FieldHint {
                    tooltip: Some("How far from the center."),
                    was: Some("distance".into()),
                    ..hint("radius")
                },
                FieldHint { range: Some((0.0, 10.0)), ..hint("speed") },
                FieldHint { range: Some((1.0, 5.0)), ..hint("laps") },
                FieldHint { hidden: true, ..hint("turns") },
            ]
        );
    }

    /// Outermost first, and a field inside a struct under the struct's name as it is now - the
    /// shape a C# component's hints have, which the scene and the inspector read by one rule.
    #[test]
    fn a_field_inside_a_struct_is_named_under_the_struct_as_it_is_now() {
        let mut world = world();
        let found = hints::<Course>(&mut world);

        assert_eq!(
            names(&found),
            vec![
                was("center", "middle"),
                was("center.x", "center.left"),
                was("pace", "kind"),
                was("ends.0.x", "ends.0.left"),
                was("ends.1.x", "ends.1.left"),
            ]
        );
        assert!(found[0].hidden, "{found:?}");
        assert_eq!(found[1].tooltip, Some("Across."));
    }

    /// A field holding an enum can have a tooltip, be hidden and have had another name.
    #[test]
    fn a_field_holding_an_enum_says_how_it_is_shown() {
        let mut world = world();
        let found = hints::<Course>(&mut world);
        let pace = found.iter().find(|hint| hint.field == "pace").expect("pace says something");

        assert_eq!(pace.tooltip, Some("How fast."));
        assert_eq!(pace.was.as_deref(), Some("kind"));
    }

    #[test]
    fn a_tuple_structs_field_is_named_by_its_place() {
        let mut world = world();
        assert_eq!(names(&hints::<Span>(&mut world)), vec![was("1", "0")]);
    }

    /// Refused as the C# side refuses them, and said: an old name that is no name, and a range on
    /// what is not a number, backwards, not a number at its ends, or with no whole number inside it
    /// on a whole-number field. A dotted name is a field that was inside a struct, and a range with
    /// no whole number in it is fine on a field that is not whole.
    #[test]
    fn what_cannot_be_right_is_left_out() {
        let mut world = world();
        assert_eq!(
            hints::<Wrong>(&mut world),
            vec![
                FieldHint { was: Some("old.d".into()), ..hint("d") },
                FieldHint { range: Some((0.2, 0.8)), ..hint("share") },
            ]
        );
    }

    /// A color says whether its alpha is picked and whether it is HDR; on what holds no color it
    /// is left out, with the other refusals.
    #[test]
    fn a_color_says_how_it_is_picked() {
        let mut world = world();
        assert_eq!(
            hints::<Lamp>(&mut world),
            vec![FieldHint { color: Some((false, true)), ..hint("glow") }]
        );

        let id = world.register_component::<Lamp>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(
            json,
            serde_json::json!([{ "field": "glow", "color": { "alpha": false, "hdr": true } }])
        );
    }

    /// A field of two numbers names a sound clip or a prefab by its file's identity; one naming no
    /// kind there is, or on what is not two numbers, is left out.
    #[test]
    fn a_field_says_what_kind_of_file_it_names() {
        let mut world = world();
        assert_eq!(
            hints::<Speaker>(&mut world),
            vec![
                FieldHint { asset: Some("audio"), ..hint("clip") },
                FieldHint { asset: Some("prefab"), ..hint("spawn") },
            ]
        );

        let id = world.register_component::<Speaker>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(
            json,
            serde_json::json!([
                { "field": "clip", "asset": "audio" },
                { "field": "spawn", "asset": "prefab" }
            ])
        );
    }

    /// A field naming a file read as it is says the ending of the files it takes; an ending on one
    /// naming another kind, or without its dot, is left out.
    #[test]
    fn a_field_naming_a_file_says_its_ending() {
        let mut world = world();
        assert_eq!(
            hints::<Ground>(&mut world),
            vec![
                FieldHint { asset: Some("file"), file_kind: Some(".heights"), ..hint("heights") },
                FieldHint { asset: Some("audio"), ..hint("sound") },
                FieldHint { asset: Some("file"), ..hint("undotted") },
            ]
        );

        let id = world.register_component::<Ground>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(
            json[0],
            serde_json::json!({ "field": "heights", "asset": "file", "fileKind": ".heights" })
        );
    }

    /// A `u32` names a sorting layer by its identity; on any other field it is left out.
    #[test]
    fn a_number_says_it_names_a_sorting_layer() {
        let mut world = world();
        assert_eq!(
            hints::<Layered>(&mut world),
            vec![FieldHint { sorting_layer: true, ..hint("layer") }]
        );

        let id = world.register_component::<Layered>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(json, serde_json::json!([{ "field": "layer", "sortingLayer": true }]));
    }

    /// A `u32` is a mask of the layers; on any other field it is left out.
    #[test]
    fn a_number_says_it_is_a_mask_of_the_layers() {
        let mut world = world();
        assert_eq!(
            hints::<Masked>(&mut world),
            vec![FieldHint { layer_mask: true, ..hint("mask") }]
        );

        let id = world.register_component::<Masked>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(json, serde_json::json!([{ "field": "mask", "layerMask": true }]));
    }

    /// A `u64` names a bus of the mix by its identity; on any other field it is left out.
    #[test]
    fn a_number_says_it_names_a_bus() {
        let mut world = world();
        assert_eq!(hints::<Mixer>(&mut world), vec![FieldHint { bus: true, ..hint("output") }]);

        let id = world.register_component::<Mixer>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(json, serde_json::json!([{ "field": "output", "bus": true }]));
    }

    /// A `u64` names an input action by its identity; on any other field it is left out.
    #[test]
    fn a_number_says_it_names_an_input_action() {
        let mut world = world();
        assert_eq!(hints::<Steering>(&mut world), vec![FieldHint { action: true, ..hint("turn") }]);

        let id = world.register_component::<Steering>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(json, serde_json::json!([{ "field": "turn", "action": true }]));
    }

    /// A `u64` names an entity by its bits; on any other field it is left out.
    #[test]
    fn a_number_says_it_names_an_entity() {
        let mut world = world();
        assert_eq!(
            hints::<Follower>(&mut world),
            vec![FieldHint { entity: true, ..hint("target") }]
        );

        let id = world.register_component::<Follower>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");
        assert_eq!(json, serde_json::json!([{ "field": "target", "entity": true }]));
    }

    #[test]
    fn a_component_that_says_nothing_has_no_hints() {
        let mut world = world();
        assert!(hints::<Plain>(&mut world).is_empty());
        assert!(hints::<Unregistered>(&mut world).is_empty());
    }

    #[test]
    fn the_hints_are_written_as_json() {
        let mut world = world();
        let id = world.register_component::<Circuit>();
        let json: serde_json::Value =
            serde_json::from_str(&hints_json(&hints_of(&world, id))).expect("JSON");

        assert_eq!(
            json,
            serde_json::json!([
                { "field": "radius", "tooltip": "How far from the center.", "was": "distance" },
                { "field": "speed", "range": [0.0, 10.0] },
                { "field": "laps", "range": [1.0, 5.0] },
                { "field": "turns", "hidden": true },
            ])
        );
        assert_eq!(hints_json(&[]), "[]");
    }
}
