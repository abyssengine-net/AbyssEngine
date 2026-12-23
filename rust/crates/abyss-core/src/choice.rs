//! The enums a component holds, which no field table can describe: found through the type, and
//! read and written through reflection, as a whole value or as the part a scene writes.
//!
//! A field table is numbers at byte offsets recovered from a value ([`crate::reflect`]), and an
//! enum has neither: its discriminant's location is the compiler's choice, and a variant's fields
//! sit wherever it puts them, so an offset measured from one value is wrong once another variant
//! is chosen. `Visibility`, a light's color (over color spaces) and a camera's projection are
//! enums. Reflection reads and sets a variant by name without knowing the layout, and Bevy's
//! reflection serializes whole values (`bevy_reflect::serde`), so an enum is kept whole as JSON in
//! Bevy's reflection format (`"Hidden"`, or
//! `{"Srgba":{"red":1.0,"green":0.5,"blue":0.2,"alpha":1.0}}`), and a write deserializes it
//! against the enum's type and applies it in place. Scenes keep enums and the Inspector edits them
//! this way, and no layout crosses the boundary.
//!
//! # Which enums
//!
//! They are found through the component's type, not a value, so the answer is the same whichever
//! variant it holds: the component itself if it is an enum (`Visibility`, at path `""`), and every
//! enum reached through its structs and tuples, at the dotted path the field table would give
//! (`color`). An enum inside an enum is part of the outer one's value.
//!
//! Lists of enums are kept whole the same way: a UI element's gradients are one,
//! `BackgroundGradient(Vec<Gradient>)` (bevy_ui 0.20.1, `src/gradients.rs:544`). Such a choice has
//! no variants, as for text, and is read and written as the list Bevy's reflection writes, given
//! whole, so a shorter list written over a longer one replaces it. So are lists of points (a
//! Line's, `crate::line`, each `[x, y, z]`), a spline's knots (`crate::spline`) and a grid's tracks (`Node`'s `grid_template_rows` and
//! the rest, lists of `GridTrack` or `RepeatedGridTrack`, bevy_ui 0.20.1, `src/ui_node.rs`), which
//! a document keeps like the rest of the element. Other lists (a shadow's styles) are not.
//!
//! Excluded are enums that can hold an entity, since an entity id means nothing in another world
//! and a scene keeping `Some(Entity)` would point at whatever has that number after a load (Bevy's
//! own scenes map entities for exactly this reason, and this does not); and enums with any variant
//! that cannot be serialized ([`writable`]), such as an asset handle, whose strong variant holds
//! an `Arc` with no serialized form.
//!
//! # Each variant's starting value
//!
//! Choosing a variant needs a value of it: its fields' type defaults, as `#[reflect(Default)]`
//! says (`Srgba`'s own for `Color::Srgba`), or a number's `@VariantDefault` (`crate::hint`) where
//! zero would be useless (a Particle Emitter's sphere one unit across, not a point no particle
//! leaves), cast to the field's number type; on any other field it is logged and the field starts
//! at its type's default. A type without a default is made by its `FromWorld`, where
//! `#[reflect(FromWorld)]` says it has one, as Bevy makes a value from reflection: from `Default`
//! if it can, else from `FromWorld` (bevy_ecs 0.20.1, `src/reflect/mod.rs:92-153`). An orthographic
//! projection is one: Bevy gives it no default, since 2D and 3D cameras start differently, and its
//! `FromWorld` gives the 3D one's (bevy_camera 0.20.1, `src/projection.rs:579`, `:760-764` and
//! `:766-791`).
//!
//! It is made in an empty world of its own, not the one described, since describing a component
//! must not change a world and the value is kept for every world. A `FromWorld` that needs world
//! contents panics there and is caught, and its variant cannot be started, like one with a field
//! type that has neither. It is made on first request ([`Variant::value`]), and by a load only for
//! a chosen variant the scene gives partially ([`write`](fn@write)): a scene writes a variant
//! without a starting value whole ([`difference`]), and a whole value is applied as is. A game's
//! executable aborts on panic, where nothing is caught, so a load there never runs a `FromWorld`
//! that panics in an empty world; a scene saved while a game runs asks for every variant's, as the
//! editor's Inspector does (`choices_json`), and such a `FromWorld` ends the game there.
//!
//! # What a scene writes of one
//!
//! A scene omits what a load gives anyway, including a variant's fields: a camera whose field of
//! view alone changed writes `{"Perspective":{"fov":0.5}}`, not its planes ([`difference`]). It
//! also omits what Bevy computes inside the variant, such as a camera's aspect ratio
//! ([`crate::computed::computed_fields`]), which Bevy recomputes after a load, so a camera whose
//! aspect ratio alone changed writes nothing of its projection. A write accepts a partial value
//! like any other, since Bevy's reflection reads a struct with omitted fields (bevy_reflect 0.20.1,
//! `src/serde/de/struct_utils.rs:104-130`): a variant the enum already holds keeps the omitted
//! values, as Bevy's reflection applies one (bevy_reflect_derive 0.20.1,
//! `src/impls/enums.rs:198-217` and `src/impls/structs.rs:152-158`), and another variant starts
//! from its starting value before the value is applied ([`write`](fn@write)). So what a scene omits
//! from a variant it chose holds its default.
//!
//! A struct with a default inside the variant, though, takes that default: Bevy's deserializer
//! converts what it reads into the concrete type wherever the type can be made from reflection
//! (bevy_reflect 0.20.1, `src/serde/de/deserializer.rs:521-526`), and a struct with a default is
//! made as that default with the read fields applied (bevy_reflect_derive 0.20.1,
//! `src/from_reflect.rs:166-176`). So `{"Perspective":{"fov":0.5}}` gives a projection
//! `PerspectiveProjection::default()`'s other values, not its previous ones. A load starts a
//! camera's projection at that default, so a scene comes back as saved; a partial value applied
//! anywhere else loses the rest.
//!
//! The diff goes down through structs and variants and no further. A struct reflection reads field
//! by field is written field by field, and so is a variant; a number, list, map, tuple, or type
//! with its own serialization (`Vec3`, `Rect`) is written whole when it differs, since each is
//! read whole. So is a light's color, since each Bevy color space has its own serialization
//! (bevy_color 0.20.1, `src/srgba.rs:25-29`) that refuses a single channel, and an `Option`, which
//! Bevy writes without its variant name.

use core::any::TypeId;
use std::collections::HashMap;
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::sync::{Arc, Mutex, OnceLock};

use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::Entity;
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent, ReflectFromWorld};
use bevy_ecs::world::World;
use bevy_reflect::attributes::CustomAttributes;
use bevy_reflect::enums::{DynamicEnum, DynamicVariant, VariantInfo, VariantType};
use bevy_reflect::serde::{SerializationData, TypedReflectDeserializer, TypedReflectSerializer};
use bevy_reflect::std_traits::ReflectDefault;
use bevy_reflect::structs::DynamicStruct;
use bevy_reflect::tuple::DynamicTuple;
use bevy_reflect::{
    PartialReflect, Reflect, ReflectDeserialize, ReflectFromReflect, ReflectMut, ReflectPath,
    ReflectRef, ReflectSerialize, TypeInfo, TypeRegistration, TypeRegistry,
};
use serde::de::DeserializeSeed;

use crate::hint::VariantDefault;
use crate::reflect::join;
use crate::{AbyssError, AbyssResult};

/// How deep a type is followed looking for enums or entities, before giving up.
///
/// A bound rather than a judgment, as the C# generator's is: a recursive type - a tree whose
/// nodes hold a list of nodes - would otherwise be followed forever.
const MAXIMUM_DEPTH: usize = 8;

/// One enum a component holds.
#[derive(Debug, Clone, PartialEq)]
pub struct Choice {
    /// Where it is: the dotted path the field table would give it, or empty for a component that
    /// is an enum itself.
    pub path: String,
    /// The enum's own type, which a write is read as.
    pub type_id: TypeId,
    /// Its variants, in the order they are declared.
    pub variants: Vec<Variant>,
}

/// One variant of a [`Choice`], and the value choosing it gives.
#[derive(Debug, Clone)]
pub struct Variant {
    /// Its name, as the enum declares it.
    pub name: &'static str,
    /// The enum it is a variant of.
    info: &'static TypeInfo,
    /// What [`Variant::value`] made, once asked.
    value: OnceLock<Option<String>>,
}

impl Variant {
    /// A value of the enum holding this variant, as JSON, made from its fields' defaults, or what
    /// the `FromWorld` of one with none makes; `None` where one of them has neither (see the module
    /// docs). Made the first time it is asked for.
    pub fn value(&self, registry: &TypeRegistry) -> Option<&str> {
        self.value
            .get_or_init(|| {
                let TypeInfo::Enum(enumeration) = self.info else {
                    return None;
                };
                starting_value(self.info, enumeration.variant(self.name)?, registry)
            })
            .as_deref()
    }
}

impl PartialEq for Variant {
    /// The same variant of the same enum, whether or not either's value has been made.
    fn eq(&self, other: &Self) -> bool {
        self.name == other.name && self.info.type_id() == other.info.type_id()
    }
}

/// The enums a component holds, found through its type; empty for one Bevy's registry cannot
/// reach, and for one declared from C#, which has no Rust type and holds no enum.
///
/// Built once per type and kept, as field tables are.
pub fn choices_of(world: &World, component: ComponentId) -> Arc<[Choice]> {
    let Some(type_id) = world.components().get_info(component).and_then(|info| info.type_id())
    else {
        return Arc::from([]);
    };

    if let Some(found) = cache().lock().expect("choice cache").get(&type_id) {
        return found.clone();
    }

    let Some(registry) = world.get_resource::<AppTypeRegistry>() else {
        return Arc::from([]);
    };
    let registry = registry.read();

    let Some(registration) = registry.get(type_id) else {
        return Arc::from([]);
    };

    if registration.data::<ReflectComponent>().is_none() {
        return Arc::from([]);
    }

    let mut found = Vec::new();
    find(registration.type_info(), &registry, &mut found);

    let mut choices: Vec<Choice> = found
        .into_iter()
        .map(|(path, info)| Choice { path, type_id: info.type_id(), variants: variants(info) })
        .collect();

    choices.extend(kept_choices(type_id));

    let choices: Arc<[Choice]> = choices.into();

    // Two threads describing the same type at once both build it; they are equal, so keeping
    // whichever arrived first is correct.
    cache().lock().expect("choice cache").entry(type_id).or_insert(choices).clone()
}

/// The choices of a type the world keeps itself rather than reflection, each by the path of the
/// field it stands for; see [`kept_by_the_world`].
fn kept_choices(type_id: TypeId) -> Vec<Choice> {
    let mut choices = Vec::new();
    // A sprite's image, and a UI element's, which the engine keeps itself, whole; see
    // `crate::sprite` and `crate::ui::image`.
    if type_id == TypeId::of::<bevy_sprite::Sprite>() || is_ui_image(type_id) {
        choices.push(Choice {
            path: crate::sprite::IMAGE_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
    }

    // A particle emitter's texture, which the engine keeps as it keeps a sprite's image; see
    // `crate::particles::texture`.
    if type_id == TypeId::of::<crate::particles::ParticleEmitter>() {
        choices.push(Choice {
            path: crate::particles::texture::TEXTURE_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
        // And its material, kept as a UI element's is; see `crate::particles::material`.
        choices.push(Choice {
            path: crate::particles::material::MATERIAL_CHOICE.to_owned(),
            type_id: TypeId::of::<crate::particles::EmitterMaterial>(),
            variants: Vec::new(),
        });
        // And its mesh; see `crate::particles::mesh`.
        choices.push(Choice {
            path: crate::particles::mesh::MESH_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_mesh::Mesh>>(),
            variants: Vec::new(),
        });
        // And its trails' texture and material, kept as its own are; see
        // `crate::particles::trails`.
        choices.push(Choice {
            path: crate::particles::trails::TRAIL_TEXTURE_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
        choices.push(Choice {
            path: crate::particles::trails::TRAIL_MATERIAL_CHOICE.to_owned(),
            type_id: TypeId::of::<crate::particles::trails::TrailMaterial>(),
            variants: Vec::new(),
        });
    }

    // A Trail's texture and material, and a Line's, kept as an emitter's are; see `crate::trail`
    // and `crate::line`.
    if type_id == TypeId::of::<crate::trail::Trail>()
        || type_id == TypeId::of::<crate::line::Line>()
    {
        choices.push(Choice {
            path: crate::trail::TEXTURE_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
        choices.push(Choice {
            path: crate::trail::MATERIAL_CHOICE.to_owned(),
            type_id: TypeId::of::<crate::particles::EmitterMaterial>(),
            variants: Vec::new(),
        });
    }

    // A Tilemap's tile set, kept as a sprite's image is; see `crate::tilemap`.
    if type_id == TypeId::of::<crate::tilemap::Tilemap>() {
        choices.push(Choice {
            path: crate::tilemap::TILESET_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
    }

    // A Skybox's cubemap, kept as a sprite's image is; see `crate::skybox`.
    if type_id == TypeId::of::<crate::skybox::Skybox>() {
        choices.push(Choice {
            path: crate::skybox::IMAGE_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
    }

    // A Fog Volume's density texture, kept as a sprite's image is; see `crate::volumetric`.
    if type_id == TypeId::of::<bevy_light::FogVolume>() {
        choices.push(Choice {
            path: crate::volumetric::DENSITY_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
    }

    // A camera's clouds' three textures, kept as a Fog Volume's density texture is; see
    // `crate::clouds`.
    if type_id == TypeId::of::<crate::clouds::Clouds>() {
        for path in [
            crate::clouds::SHAPE_CHOICE,
            crate::clouds::DETAIL_CHOICE,
            crate::clouds::WEATHER_CHOICE,
        ] {
            choices.push(Choice {
                path: path.to_owned(),
                type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
                variants: Vec::new(),
            });
        }
    }

    // A Particle Force Field's Vector Field, kept as a Fog Volume's density texture is; see
    // `crate::particles::field`.
    if type_id == TypeId::of::<crate::particles::field::ParticleForceField>() {
        choices.push(Choice {
            path: crate::particles::field::VECTOR_FIELD_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<bevy_image::Image>>(),
            variants: Vec::new(),
        });
    }

    // A UI element's material, which the engine keeps as it keeps an image; see
    // `crate::ui::material`.
    #[cfg(feature = "ui")]
    if type_id
        == TypeId::of::<bevy_ui_render::ui_material::MaterialNode<crate::shading::ShaderMaterial>>()
    {
        choices.push(Choice {
            path: crate::ui::material::MATERIAL_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<crate::shading::ShaderMaterial>>(),
            variants: Vec::new(),
        });
    }

    // A sprite's material, kept beside it as a UI element's is; see `crate::sprite::material`.
    if type_id == TypeId::of::<crate::sprite::material::SpriteShading>() {
        choices.push(Choice {
            path: crate::sprite::material::MATERIAL_CHOICE.to_owned(),
            type_id: TypeId::of::<bevy_asset::Handle<crate::shading::ShaderMaterial>>(),
            variants: Vec::new(),
        });
    }

    // A Terrain's layers, which name images, kept as a document's stylesheets are; see
    // `crate::terrain`.
    if type_id == TypeId::of::<crate::terrain::Terrain>() {
        choices.push(Choice {
            path: crate::terrain::LAYERS_CHOICE.to_owned(),
            type_id: TypeId::of::<crate::terrain::Terrain>(),
            variants: Vec::new(),
        });
    }

    // A document's stylesheets, which the engine keeps as it keeps an image; see
    // `crate::ui::style`.
    #[cfg(feature = "ui")]
    if type_id == TypeId::of::<crate::ui::UiStyleSheets>() {
        choices.push(Choice {
            path: crate::ui::style::SHEETS_CHOICE.to_owned(),
            type_id: TypeId::of::<crate::ui::UiStyleSheets>(),
            variants: Vec::new(),
        });
    }

    choices
}

/// The value of every enum an entity's component holds, as `(path, JSON)`, in the order
/// [`choices_of`] lists them.
///
/// A value reflection cannot write out (one holding an asset handle, which has no serialized form)
/// is left out rather than reported as something else; a sprite's image, which the engine keeps
/// itself, is read by the world that knows its file (`crate::world::AbyssWorld::read_choices`).
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one that does not carry the component.
pub fn read(
    world: &World,
    entity: Entity,
    component: ComponentId,
) -> AbyssResult<Vec<(String, String)>> {
    let choices = choices_of(world, component);
    if choices.is_empty() {
        return Ok(Vec::new());
    }

    let (registry, reflect) = reflection(world, component)?;
    let registry = registry.read();

    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let value = reflect.reflect(found).ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })?;

    let mut values = Vec::with_capacity(choices.len());
    for choice in choices.iter() {
        if kept_by_the_world(choice) {
            continue;
        }

        let Ok(at) = at_path(value.as_partial_reflect(), &choice.path) else {
            continue;
        };

        if let Ok(json) = serde_json::to_string(&TypedReflectSerializer::new(at, &registry)) {
            values.push((choice.path.clone(), json));
        }
    }

    Ok(values)
}

/// Sets the enum at `path` in an entity's component to `json`, a value in Bevy's reflection format:
/// another variant, or the same one with other values.
///
/// It is deserialized against the enum's type and applied in place, so the component is marked
/// changed as by any write through Bevy, and whatever watches it (visibility propagation, for
/// `Visibility`) sees it. A value may omit fields, as a scene writes it (see the module docs): the
/// current variant keeps its values for them, except for a struct with a default inside it, which
/// takes that default, and another variant starts from its starting value, so omitted fields hold
/// their defaults. A variant without a starting value must be given whole.
///
/// # Errors
///
/// [`AbyssError::ChoiceNotFound`] for a path [`choices_of`] does not list,
/// [`AbyssError::InvalidChoice`] for JSON that is not a value of the enum, and the entity errors
/// of [`read`].
pub fn write(
    world: &mut World,
    entity: Entity,
    component: ComponentId,
    path: &str,
    json: &str,
) -> AbyssResult<()> {
    let choices = choices_of(world, component);
    let choice = choices.iter().find(|choice| choice.path == path).ok_or_else(|| {
        AbyssError::ChoiceNotFound(format!(
            "component {} holds none at '{path}'",
            component.index()
        ))
    })?;

    // A sprite's image is the world's to write, which knows its files; see `crate::sprite`.
    if kept_by_the_world(choice) {
        return Err(AbyssError::ChoiceNotFound(format!(
            "'{path}' is kept by the world, which finds the file it names"
        )));
    }

    let (registry, reflect) = reflection(world, component)?;
    let registry = registry.read();

    let registration = registry.get(choice.type_id).ok_or_else(|| {
        AbyssError::ChoiceNotFound(format!("the enum at '{path}' is not in the type registry"))
    })?;

    let invalid = |error: &dyn core::fmt::Display| AbyssError::InvalidChoice(error.to_string());
    let parse = |json: &str| {
        let mut reader = serde_json::Deserializer::from_str(json);
        let value = TypedReflectDeserializer::new(registration, &registry)
            .deserialize(&mut reader)
            .map_err(|error| invalid(&error))?;
        reader.end().map_err(|error| invalid(&error))?;
        Ok::<_, AbyssError>(value)
    };
    let value = parse(json)?;

    let target =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut held = reflect.reflect_mut(target).ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })?;

    let at = at_path_mut(held.as_partial_reflect_mut(), path).map_err(|error| invalid(&error))?;

    // A list is the one given, made whole and put in its place: Bevy's reflection applies a shorter
    // list onto the start of a longer one and leaves the rest (bevy_reflect 0.20.1,
    // `src/list.rs:461-475`) - the list, and every list inside it, a gradient's stops among them.
    if matches!(value.reflect_ref(), ReflectRef::List(_)) {
        let made = registration
            .data::<ReflectFromReflect>()
            .and_then(|from| from.from_reflect(value.as_partial_reflect()))
            .ok_or_else(|| AbyssError::InvalidChoice(format!("'{path}' cannot be made whole")))?;
        let held = at.try_as_reflect_mut().ok_or_else(|| {
            AbyssError::InvalidChoice(format!("'{path}' is not a value of its own type"))
        })?;
        return held.set(made).map_err(|_| {
            AbyssError::InvalidChoice(format!("'{path}' is not the list it was given as"))
        });
    }

    // Another variant starts from what choosing it gives, and the value is applied onto that, where
    // it leaves some of the variant out; see the docs above. Both were read against the enum's type
    // before anything changed, so each fits.
    let start = match (value.reflect_ref(), at.reflect_ref()) {
        (ReflectRef::Enum(new), ReflectRef::Enum(old))
            if new.variant_name() != old.variant_name() && !whole(value.as_ref(), registration) =>
        {
            let chosen = choice.variants.iter().find(|variant| variant.name == new.variant_name());
            chosen.and_then(|variant| variant.value(&registry)).map(parse).transpose()?
        }
        _ => None,
    };

    if let Some(start) = start {
        at.try_apply(start.as_ref()).map_err(|error| invalid(&error))?;
    }

    at.try_apply(value.as_ref()).map_err(|error| invalid(&error))?;
    trim_lists(at, value.as_ref());
    Ok(())
}

/// Shortens each list in `held` to the one `given` puts there, down through every struct, tuple,
/// array, list and variant `given` holds: Bevy's reflection applies a shorter list onto the start
/// of a longer one and leaves the rest (bevy_reflect 0.20.1, `src/list.rs:461-475`), so a curve's
/// keys written fewer, inside the variant that holds them, would keep the ones past them. Called
/// once `given` is applied onto `held`, when each list is at least as long as the one given; what
/// `given` leaves out is left as it is.
fn trim_lists(held: &mut dyn PartialReflect, given: &dyn PartialReflect) {
    match (held.reflect_mut(), given.reflect_ref()) {
        (ReflectMut::List(held), ReflectRef::List(given)) => {
            while held.len() > given.len() {
                held.pop();
            }

            for index in 0..given.len() {
                if let (Some(held), Some(given)) = (held.get_mut(index), given.get(index)) {
                    trim_lists(held, given);
                }
            }
        }
        (ReflectMut::Array(held), ReflectRef::Array(given)) => {
            for index in 0..given.len() {
                if let (Some(held), Some(given)) = (held.get_mut(index), given.get(index)) {
                    trim_lists(held, given);
                }
            }
        }
        (ReflectMut::Struct(held), ReflectRef::Struct(given)) => {
            for index in 0..given.field_len() {
                if let (Some(name), Some(field)) = (given.name_at(index), given.field_at(index))
                    && let Some(held) = held.field_mut(name)
                {
                    trim_lists(held, field);
                }
            }
        }
        (ReflectMut::TupleStruct(held), ReflectRef::TupleStruct(given)) => {
            for index in 0..given.field_len() {
                if let (Some(held), Some(given)) = (held.field_mut(index), given.field(index)) {
                    trim_lists(held, given);
                }
            }
        }
        (ReflectMut::Tuple(held), ReflectRef::Tuple(given)) => {
            for index in 0..given.field_len() {
                if let (Some(held), Some(given)) = (held.field_mut(index), given.field(index)) {
                    trim_lists(held, given);
                }
            }
        }
        (ReflectMut::Enum(held), ReflectRef::Enum(given))
            if held.variant_name() == given.variant_name() =>
        {
            for index in 0..given.field_len() {
                let field = given.field_at(index);
                let into = match given.variant_type() {
                    VariantType::Struct => {
                        given.name_at(index).and_then(|name| held.field_mut(name))
                    }
                    _ => held.field_at_mut(index),
                };
                if let (Some(held), Some(given)) = (into, field) {
                    trim_lists(held, given);
                }
            }
        }
        _ => {}
    }
}

/// What a scene writes of the enum at `choice`'s path in `entity`'s component, where a load would
/// give it what `probe`'s holds: its variant with only the fields that differ, down through the
/// structs and variants inside it, or `None` where it is written whole - a variant with no fields
/// and one that cannot be written a field at a time. See the module docs.
///
/// Asked of an enum that differs; one that does not is written not at all, which is the caller's to
/// know. Where the variants differ, what differs is what differs from the one the entity holds as
/// choosing it starts it, since that is what [`write`](fn@write) applies the value onto.
///
/// **Less what Bevy works out inside it** ([`crate::computed::computed_fields`]): those fields are
/// compared as what the load gives, or what choosing the variant starts it as, so a camera whose
/// aspect ratio alone changed differs in nothing a scene writes.
pub fn difference(
    world: &World,
    entity: Entity,
    probe: Entity,
    component: ComponentId,
    choice: &Choice,
) -> Written {
    // A sprite's image is written whole; see `crate::sprite`.
    if kept_by_the_world(choice) {
        return Written::Whole;
    }

    let Ok((registry, reflect)) = reflection(world, component) else {
        return Written::Whole;
    };
    let registry = registry.read();

    let (Ok(held), Ok(given)) = (world.get_entity(entity), world.get_entity(probe)) else {
        return Written::Whole;
    };
    let (Some(held), Some(given)) = (reflect.reflect(held), reflect.reflect(given)) else {
        return Written::Whole;
    };
    let (Ok(held), Ok(given)) = (
        at_path(held.as_partial_reflect(), &choice.path),
        at_path(given.as_partial_reflect(), &choice.path),
    ) else {
        return Written::Whole;
    };

    let (ReflectRef::Enum(now), ReflectRef::Enum(was)) = (held.reflect_ref(), given.reflect_ref())
    else {
        return Written::Whole;
    };

    let computed =
        crate::computed::inside(crate::computed::computed_fields(world, component), &choice.path);

    if now.variant_name() == was.variant_name() {
        let settled = settled(held, given, &computed);
        let held = settled.as_deref().map_or(held, <dyn Reflect>::as_partial_reflect);

        return match part(held, given, &registry) {
            Some(Part::Same) => Written::Nothing,
            Some(Part::Differs(text)) => Written::Part(text),
            None => Written::Whole,
        };
    }

    let info = match registry.get(choice.type_id) {
        Some(found) => found.type_info(),
        None => return Written::Whole,
    };
    let TypeInfo::Enum(enumeration) = info else {
        return Written::Whole;
    };
    let Some(start) = enumeration
        .variant(now.variant_name())
        .and_then(|variant| starting(info, variant, &registry))
    else {
        return Written::Whole;
    };

    let settled = settled(held, start.as_partial_reflect(), &computed);
    let held = settled.as_deref().map_or(held, <dyn Reflect>::as_partial_reflect);
    fields_of(held, start.as_partial_reflect(), &registry).map_or(Written::Whole, Written::Part)
}

/// What a scene writes of an enum that differs from what a load gives; see [`difference`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Written {
    /// Nothing: it differs only in what Bevy works out inside it, which a load has Bevy work out
    /// again - a camera's aspect ratio.
    Nothing,
    /// Its variant with only the fields that differ, as JSON.
    Part(String),
    /// The whole value, as it is: a variant with no fields, or one that cannot be written a field
    /// at a time.
    Whole,
}

/// `held`, with what Bevy works out inside it taken from `from`, so that what is compared is what
/// somebody set: each of `computed` a path inside the enum, as [`crate::computed::inside`] gives
/// them. `None` where there is nothing to take, or no copy can be made; then `held` is compared as
/// it is.
fn settled(
    held: &dyn PartialReflect,
    from: &dyn PartialReflect,
    computed: &[&str],
) -> Option<Box<dyn Reflect>> {
    if computed.is_empty() {
        return None;
    }

    let mut copy = held.reflect_clone().ok()?;

    for path in computed {
        // Only while the enum holds the variant the field is in, and `from` does too.
        let Some(at) = variant_path(copy.as_partial_reflect(), path) else {
            continue;
        };
        let Ok(source) = at.as_str().reflect_element(from) else {
            continue;
        };
        let Ok(target) = at.as_str().reflect_element_mut(copy.as_partial_reflect_mut()) else {
            continue;
        };

        target.try_apply(source).ok()?;
    }

    Some(copy)
}

/// Where a path inside an enum, as a scene writes it - `Perspective.aspect_ratio` - is to Bevy's
/// reflection, or `None` where the enum holds another variant. A variant holding one value is
/// written as that value, as `Perspective` holding a `PerspectiveProjection` is
/// (`serialize_newtype_variant`), so the path goes on inside it; a variant's own fields are named,
/// or numbered, as it declares them.
fn variant_path(value: &dyn PartialReflect, path: &str) -> Option<String> {
    let ReflectRef::Enum(value) = value.reflect_ref() else {
        return None;
    };
    let (variant, rest) = path.split_once('.')?;

    if value.variant_name() != variant {
        return None;
    }

    match value.variant_type() {
        VariantType::Tuple if value.field_len() == 1 => Some(format!(".0.{rest}")),
        VariantType::Tuple | VariantType::Struct => Some(format!(".{rest}")),
        VariantType::Unit => None,
    }
}

/// Whether a value is what a load gives, and what a scene writes of it where it is not.
enum Part {
    Same,
    Differs(String),
}

/// `held` against `start`, compared as a scene writes both; `None` where one cannot be written.
fn part(
    held: &dyn PartialReflect,
    start: &dyn PartialReflect,
    registry: &TypeRegistry,
) -> Option<Part> {
    let whole = written(held, registry)?;

    if written(start, registry).is_some_and(|given| given == whole) {
        return Some(Part::Same);
    }

    Some(Part::Differs(fields_of(held, start, registry).unwrap_or(whole)))
}

/// `held` written a field at a time, where it and `start` are the same struct, or the same variant
/// of an enum: only the fields that differ, and `{}` where none do. `None` for a value only ever
/// written whole; see the module docs.
fn fields_of(
    held: &dyn PartialReflect,
    start: &dyn PartialReflect,
    registry: &TypeRegistry,
) -> Option<String> {
    let info = held.get_represented_type_info()?;
    if registry.get_type_data::<ReflectSerialize>(info.type_id()).is_some() || optional(info) {
        return None;
    }

    match (held.reflect_ref(), start.reflect_ref()) {
        (ReflectRef::Struct(now), ReflectRef::Struct(was)) => {
            // Left out as Bevy's serializer leaves them out (bevy_reflect 0.20.1,
            // `src/serde/ser/structs.rs:51-54`), and given their default by its deserializer.
            let skipped =
                registry.get(info.type_id()).and_then(|found| found.data::<SerializationData>());
            let mut fields = Vec::new();

            for (index, (name, value)) in now.iter_fields().enumerate() {
                if skipped.is_some_and(|data| data.is_field_skipped(index)) {
                    continue;
                }

                if let Part::Differs(text) = part(value, was.field(name)?, registry)? {
                    fields.push((name, text));
                }
            }

            Some(object(&fields))
        }
        (ReflectRef::Enum(now), ReflectRef::Enum(was))
            if now.variant_name() == was.variant_name() =>
        {
            let inside = match now.variant_type() {
                VariantType::Struct => {
                    let mut fields = Vec::new();

                    for field in now.iter_fields() {
                        let name = field.name()?;
                        if let Part::Differs(text) =
                            part(field.value(), was.field(name)?, registry)?
                        {
                            fields.push((name, text));
                        }
                    }

                    object(&fields)
                }
                // One field, written as the variant's value (`serialize_newtype_variant`), so it is
                // the value that is written a field at a time: `Perspective` holds a struct.
                VariantType::Tuple if now.field_len() == 1 => {
                    let (value, from) = (now.field_at(0)?, was.field_at(0)?);
                    match part(value, from, registry)? {
                        Part::Differs(text) => text,
                        Part::Same => {
                            fields_of(value, from, registry).or_else(|| written(value, registry))?
                        }
                    }
                }
                _ => return None,
            };

            Some(format!("{{{}:{inside}}}", quote(now.variant_name())))
        }
        _ => None,
    }
}

/// A value as Bevy's reflection writes it.
fn written(value: &dyn PartialReflect, registry: &TypeRegistry) -> Option<String> {
    serde_json::to_string(&TypedReflectSerializer::new(value, registry)).ok()
}

/// Whether a type is `Option`, which Bevy writes as its value or `null` rather than by variant
/// (bevy_reflect 0.20.1, `src/serde/ser/enums.rs:56-60` and `:96-104`).
fn optional(info: &TypeInfo) -> bool {
    info.type_path_table().module_path() == Some("core::option")
        && info.type_path_table().ident() == Some("Option")
}

/// A JSON object of fields already written, in the order given, which is the order they are
/// declared in.
fn object(fields: &[(&str, String)]) -> String {
    let mut out = String::from("{");

    for (at, (name, value)) in fields.iter().enumerate() {
        if at > 0 {
            out.push(',');
        }

        out.push_str(&quote(name));
        out.push(':');
        out.push_str(value);
    }

    out.push('}');
    out
}

/// The choices as the boundary carries them: a JSON array of `{"path", "variants"}`, each variant
/// `{"name", "value"}` with its starting value as it is, or `null`.
///
/// Written out rather than built as a `serde_json::Value`, because a value is text already and
/// parsing it again would sort a color's fields into alphabetical order - `alpha` first - where
/// the type declares them red, green, blue, alpha, which is the order a person reads them in.
pub fn choices_json(choices: &[Choice], registry: &TypeRegistry) -> String {
    let mut out = String::from("[");

    for (at, choice) in choices.iter().enumerate() {
        if at > 0 {
            out.push(',');
        }

        out.push_str("{\"path\":");
        out.push_str(&quote(&choice.path));
        out.push_str(",\"variants\":[");

        for (at, variant) in choice.variants.iter().enumerate() {
            if at > 0 {
                out.push(',');
            }

            out.push_str("{\"name\":");
            out.push_str(&quote(variant.name));
            out.push_str(",\"value\":");
            out.push_str(variant.value(registry).unwrap_or("null"));
            out.push('}');
        }

        out.push_str("]}");
    }

    out.push(']');
    out
}

/// What [`read`] found, as the boundary carries it: a JSON object from each path to its value.
pub fn values_json(values: &[(String, String)]) -> String {
    let mut out = String::from("{");

    for (at, (path, value)) in values.iter().enumerate() {
        if at > 0 {
            out.push(',');
        }

        out.push_str(&quote(path));
        out.push(':');
        out.push_str(value);
    }

    out.push('}');
    out
}

fn quote(text: &str) -> String {
    serde_json::to_string(text).expect("a string always writes as JSON")
}

/// Whether a value of this type can hold an entity anywhere inside it.
///
/// What keeps an enum out of the choices, and what [`crate::reflect`] asks before counting one as
/// kept rather than left out.
pub fn holds_entity(info: &TypeInfo, depth: usize) -> bool {
    if info.type_id() == TypeId::of::<Entity>() {
        return true;
    }

    if depth > MAXIMUM_DEPTH {
        return false;
    }

    let within = |inner: Option<&'static TypeInfo>| {
        inner.is_some_and(|inner| holds_entity(inner, depth + 1))
    };

    match info {
        TypeInfo::Struct(structure) => structure.iter().any(|field| within(field.type_info())),
        TypeInfo::TupleStruct(tuple) => tuple.iter().any(|field| within(field.type_info())),
        TypeInfo::Tuple(tuple) => tuple.iter().any(|field| within(field.type_info())),
        TypeInfo::Enum(enumeration) => enumeration.iter().any(|variant| match variant {
            VariantInfo::Struct(fields) => fields.iter().any(|field| within(field.type_info())),
            VariantInfo::Tuple(fields) => fields.iter().any(|field| within(field.type_info())),
            VariantInfo::Unit(_) => false,
        }),
        TypeInfo::List(list) => within(list.item_info()),
        TypeInfo::Array(array) => within(array.item_info()),
        TypeInfo::Map(map) => within(map.key_info()) || within(map.value_info()),
        _ => false,
    }
}

/// Whether a value of this type can be written out and read back whatever it holds: every opaque
/// value anywhere inside it - or the type itself - has Bevy's serialization registered.
///
/// **What keeps an asset handle out.** `Handle<T>` is an enum - a strong handle or an id - and
/// its strong variant holds an `Arc` nothing can write down, so a `Mesh3d` offered a list of two
/// handle kinds and a value of neither. A choice has to be a value a scene can keep and a person
/// can pick, in every variant, or it is not one.
pub fn writable(info: &TypeInfo, registry: &TypeRegistry, depth: usize) -> bool {
    let id = info.type_id();
    if registry.get_type_data::<ReflectSerialize>(id).is_some()
        && registry.get_type_data::<ReflectDeserialize>(id).is_some()
    {
        return true;
    }

    if depth > MAXIMUM_DEPTH {
        return false;
    }

    let within = |inner: Option<&'static TypeInfo>| {
        inner.is_some_and(|inner| writable(inner, registry, depth + 1))
    };

    match info {
        TypeInfo::Struct(structure) => structure.iter().all(|field| within(field.type_info())),
        TypeInfo::TupleStruct(tuple) => tuple.iter().all(|field| within(field.type_info())),
        TypeInfo::Tuple(tuple) => tuple.iter().all(|field| within(field.type_info())),
        TypeInfo::Enum(enumeration) => enumeration.iter().all(|variant| match variant {
            VariantInfo::Struct(fields) => fields.iter().all(|field| within(field.type_info())),
            VariantInfo::Tuple(fields) => fields.iter().all(|field| within(field.type_info())),
            VariantInfo::Unit(_) => true,
        }),
        TypeInfo::List(list) => within(list.item_info()),
        TypeInfo::Array(array) => within(array.item_info()),
        TypeInfo::Map(map) => within(map.key_info()) && within(map.value_info()),
        // An opaque value without serialization, a set, a function: nothing to write it as.
        _ => false,
    }
}

/// Whether every enum a component type holds is one [`choices_of`] keeps - none can hold an
/// entity, and every one can be written out and read back.
///
/// What [`crate::reflect`] asks before saying a table that leaves the enums out leaves nothing out.
pub fn keeps_every_enum(info: &'static TypeInfo, registry: &TypeRegistry) -> bool {
    let mut all = Vec::new();
    find_all(info, "", 0, &mut all);
    all.iter().all(|(path, found)| represented(info, path) || kept(found, registry))
}

/// Whether a field, or one inside it, is kept another way than as a choice of its own: one the
/// world keeps itself, by the path [`kept_choices`] gives it, as a sprite's image and a Skybox's
/// cubemap are; a sprite's texture atlas, which waits for sprite sheets; a UI element's material,
/// kept as the file it is under another path; and a text's font, its features and its variations,
/// which an element's stylesheet gives it (`font-family`, `font-feature-settings`,
/// `font-variation-settings`) and a load gives again, and nothing in the editor sets otherwise. See
/// `crate::sprite`, `crate::ui::material` and `crate::ui::style`.
pub(crate) fn represented(info: &TypeInfo, path: &str) -> bool {
    let id = info.type_id();
    let under = |field: &str| {
        path.strip_prefix(field).is_some_and(|rest| rest.is_empty() || rest.starts_with('.'))
    };
    kept_choices(id).iter().any(|choice| under(&choice.path))
        || (id == TypeId::of::<bevy_sprite::Sprite>() && under("texture_atlas"))
        || represented_by_ui(id, &under)
}

/// [`represented`], for the interface's types: a UI element's material and a text's font.
#[cfg(feature = "ui")]
fn represented_by_ui(id: TypeId, under: &dyn Fn(&str) -> bool) -> bool {
    (id == TypeId::of::<bevy_ui_render::ui_material::MaterialNode<crate::shading::ShaderMaterial>>(
    ) && under("0"))
        || (id == TypeId::of::<bevy_text::TextFont>()
            && ["font", "font_features", "font_variations"].into_iter().any(under))
}

/// None: a game built without the interface has none of its types.
#[cfg(not(feature = "ui"))]
fn represented_by_ui(_: TypeId, _: &dyn Fn(&str) -> bool) -> bool {
    false
}

/// Whether `id` is a UI element's image, which the engine keeps as it keeps a sprite's.
#[cfg(feature = "ui")]
fn is_ui_image(id: TypeId) -> bool {
    id == TypeId::of::<bevy_ui::widget::ImageNode>()
}

/// None: a game built without the interface has no UI element.
#[cfg(not(feature = "ui"))]
fn is_ui_image(_: TypeId) -> bool {
    false
}

/// Whether `id` is a document's stylesheets.
#[cfg(feature = "ui")]
fn is_style_sheets(id: TypeId) -> bool {
    id == TypeId::of::<crate::ui::UiStyleSheets>()
}

/// None: a game built without the interface has no document.
#[cfg(not(feature = "ui"))]
fn is_style_sheets(_: TypeId) -> bool {
    false
}

/// Whether a list is of a UI grid's tracks.
#[cfg(feature = "ui")]
fn is_grid_tracks(list: &bevy_reflect::list::ListInfo) -> bool {
    list.item_ty().is::<bevy_ui::GridTrack>() || list.item_ty().is::<bevy_ui::RepeatedGridTrack>()
}

/// None: a game built without the interface has no grid.
#[cfg(not(feature = "ui"))]
fn is_grid_tracks(_: &bevy_reflect::list::ListInfo) -> bool {
    false
}

/// Whether a choice is one the world keeps itself rather than reflection: a sprite's image, a UI
/// element's and a particle emitter's texture, a sprite's, an element's and an emitter's material
/// and an emitter's mesh, which name files, and a document's stylesheets and a Terrain's layers,
/// which name files; see `crate::sprite`, `crate::sprite::material`, `crate::particles::texture`,
/// `crate::particles::material`, `crate::particles::mesh`, `crate::ui::material`,
/// `crate::ui::style` and `crate::terrain`.
pub(crate) fn kept_by_the_world(choice: &Choice) -> bool {
    choice.type_id == TypeId::of::<bevy_asset::Handle<bevy_image::Image>>()
        || choice.type_id == TypeId::of::<crate::particles::EmitterMaterial>()
        || choice.type_id == TypeId::of::<crate::particles::trails::TrailMaterial>()
        || choice.type_id == TypeId::of::<bevy_asset::Handle<bevy_mesh::Mesh>>()
        || choice.type_id == TypeId::of::<bevy_asset::Handle<crate::shading::ShaderMaterial>>()
        || is_style_sheets(choice.type_id)
        || choice.type_id == TypeId::of::<crate::terrain::Terrain>()
}

/// Whether an enum is one [`choices_of`] offers.
fn kept(info: &TypeInfo, registry: &TypeRegistry) -> bool {
    !holds_entity(info, 0) && writable(info, registry, 0)
}

/// Walks a type's structs and tuples for the enums in it that are kept.
fn find(
    info: &'static TypeInfo,
    registry: &TypeRegistry,
    out: &mut Vec<(String, &'static TypeInfo)>,
) {
    let mut all = Vec::new();
    find_all(info, "", 0, &mut all);
    out.extend(all.into_iter().filter(|(_, found)| kept(found, registry)));
}

/// Whether a list is a choice of its own, kept whole: one of enums, of points, of a spline's knots,
/// or of a grid's tracks; see the module docs. [`crate::reflect`] counts one as kept rather than left out.
pub(crate) fn kept_whole(list: &bevy_reflect::list::ListInfo) -> bool {
    matches!(list.item_info(), Some(TypeInfo::Enum(_)))
        || list.item_ty().is::<bevy_math::Vec3>()
        || list.item_ty().is::<crate::spline::SplineKnot>()
        || is_grid_tracks(list)
}

/// Walks a type's structs and tuples for every enum in it.
fn find_all(
    info: &'static TypeInfo,
    path: &str,
    depth: usize,
    out: &mut Vec<(String, &'static TypeInfo)>,
) {
    if depth > MAXIMUM_DEPTH {
        return;
    }

    match info {
        TypeInfo::Enum(_) => out.push((path.to_string(), info)),
        // Text: no number at an offset either, and kept whole the same way - a button's label is a
        // `Text(String)` (bevy_ui 0.20.1, `src/widget/text.rs:114-128`). A choice with no variants.
        TypeInfo::Opaque(opaque) if opaque.type_id() == TypeId::of::<String>() => {
            out.push((path.to_string(), info));
        }
        // A list of enums, kept whole as one enum is, a list of points, a spline's knots, and a
        // grid's tracks; see the module docs.
        TypeInfo::List(list) if kept_whole(list) => out.push((path.to_string(), info)),
        TypeInfo::Struct(structure) => {
            for field in structure.iter() {
                if let Some(inner) = field.type_info() {
                    find_all(inner, &join(path, field.name()), depth + 1, out);
                }
            }
        }
        TypeInfo::TupleStruct(tuple) => {
            for (index, field) in tuple.iter().enumerate() {
                if let Some(inner) = field.type_info() {
                    find_all(inner, &join(path, &index.to_string()), depth + 1, out);
                }
            }
        }
        TypeInfo::Tuple(tuple) => {
            for (index, field) in tuple.iter().enumerate() {
                if let Some(inner) = field.type_info() {
                    find_all(inner, &join(path, &index.to_string()), depth + 1, out);
                }
            }
        }
        _ => {}
    }
}

/// Every variant of an enum, each with the value choosing it gives.
fn variants(info: &'static TypeInfo) -> Vec<Variant> {
    let TypeInfo::Enum(enumeration) = info else {
        return Vec::new();
    };

    enumeration
        .iter()
        .map(|variant| Variant { name: variant.name(), info, value: OnceLock::new() })
        .collect()
}

/// Whether `value` is a whole value of the enum `registration` is of, so choosing its variant needs
/// nothing to start from: one Bevy's reflection makes of it alone, every field of the variant given
/// and every struct inside it given in full, or one with a default, which a struct read in part is
/// made as already (see the module docs).
fn whole(value: &dyn PartialReflect, registration: &TypeRegistration) -> bool {
    registration.data::<ReflectFromReflect>().is_some_and(|from| from.from_reflect(value).is_some())
}

/// A value of the enum holding `variant`, with every field its type's default, written as JSON.
fn starting_value(
    info: &'static TypeInfo,
    variant: &VariantInfo,
    registry: &TypeRegistry,
) -> Option<String> {
    written(starting(info, variant, registry)?.as_partial_reflect(), registry)
}

/// A value of the enum holding `variant`, with every field its type's default, or what its
/// `FromWorld` makes where it has none; `None` where one of them has neither. See the module docs.
fn starting(
    info: &'static TypeInfo,
    variant: &VariantInfo,
    registry: &TypeRegistry,
) -> Option<Box<dyn Reflect>> {
    let default_of = |type_id: TypeId, attributes: &CustomAttributes, name: &str| {
        if let Some(given) = variant_default(attributes, type_id, info, variant, name) {
            return Some(given);
        }

        if let Some(default) = registry.get_type_data::<ReflectDefault>(type_id) {
            return Some(default.default().into_partial_reflect());
        }

        from_world(registry.get_type_data::<ReflectFromWorld>(type_id)?)
    };

    let dynamic = match variant {
        VariantInfo::Unit(_) => DynamicVariant::Unit,
        VariantInfo::Tuple(fields) => {
            let mut tuple = DynamicTuple::default();
            for (index, field) in fields.iter().enumerate() {
                let name = index.to_string();
                tuple.insert_boxed(default_of(field.type_id(), field.custom_attributes(), &name)?);
            }
            DynamicVariant::Tuple(tuple)
        }
        VariantInfo::Struct(fields) => {
            let mut structure = DynamicStruct::default();
            for field in fields.iter() {
                let value = default_of(field.type_id(), field.custom_attributes(), field.name())?;
                structure.insert_boxed(field.name(), value);
            }
            DynamicVariant::Struct(structure)
        }
    };

    let mut value = DynamicEnum::new(variant.name(), dynamic);
    value.set_represented_type(Some(info));

    // Made real through the enum's own `FromReflect`, which is what proves the fields fit it; a
    // dynamic value that did not would be written out and refused when it came back.
    registry.get_type_data::<ReflectFromReflect>(info.type_id())?.from_reflect(&value)
}

/// What a field of `variant` says it starts as with `@VariantDefault`, as its own kind of number;
/// `None` where it says nothing, or holds no number, which is said in the log. See the module docs.
fn variant_default(
    attributes: &CustomAttributes,
    type_id: TypeId,
    info: &TypeInfo,
    variant: &VariantInfo,
    field: &str,
) -> Option<Box<dyn PartialReflect>> {
    let VariantDefault(value) = *attributes.get::<VariantDefault>()?;

    macro_rules! as_number {
        ($($kind:ty),*) => {
            $(
                if type_id == TypeId::of::<$kind>() {
                    return Some(Box::new(value as $kind));
                }
            )*
        };
    }
    as_number!(f32, f64, i8, i16, i32, i64, isize, u8, u16, u32, u64, usize);

    bevy_log::warn!(
        "{}::{}'s {field} has a VariantDefault and holds no number, so it starts from its type's default",
        info.type_path(),
        variant.name()
    );
    None
}

/// What a type's `FromWorld` makes of an empty world of its own, or `None` where it panics there
/// because it needs what a world holds. See the module docs.
fn from_world(made: &ReflectFromWorld) -> Option<Box<dyn PartialReflect>> {
    let mut empty = World::new();
    catch_unwind(AssertUnwindSafe(|| made.from_world(&mut empty)))
        .ok()
        .map(|made| made.into_partial_reflect())
}

/// The registry, and the component's reflection, which reading and writing a value both need.
fn reflection(
    world: &World,
    component: ComponentId,
) -> AbyssResult<(AppTypeRegistry, ReflectComponent)> {
    let unreachable = || {
        AbyssError::ChoiceNotFound(format!(
            "component {} has no type Bevy's registry can reach",
            component.index()
        ))
    };

    let type_id = world
        .components()
        .get_info(component)
        .and_then(|info| info.type_id())
        .ok_or_else(unreachable)?;

    // Cloned out, because a write needs the world mutably and the registry is a resource in it. It
    // is an `Arc` around a lock, so this is a reference count rather than a copy.
    let registry = world.get_resource::<AppTypeRegistry>().ok_or_else(unreachable)?.clone();
    let reflect = registry
        .read()
        .get_type_data::<ReflectComponent>(type_id)
        .cloned()
        .ok_or_else(unreachable)?;

    Ok((registry, reflect))
}

/// The value at a dotted path, or the whole value for an empty one.
fn at_path<'a>(
    value: &'a dyn PartialReflect,
    path: &str,
) -> Result<&'a dyn PartialReflect, String> {
    if path.is_empty() {
        return Ok(value);
    }

    path.reflect_element(value).map_err(|error| error.to_string())
}

/// [`at_path`], for writing.
fn at_path_mut<'a>(
    value: &'a mut dyn PartialReflect,
    path: &str,
) -> Result<&'a mut dyn PartialReflect, String> {
    if path.is_empty() {
        return Ok(value);
    }

    path.reflect_element_mut(value).map_err(|error| error.to_string())
}

fn cache() -> &'static Mutex<HashMap<TypeId, Arc<[Choice]>>> {
    static CACHE: OnceLock<Mutex<HashMap<TypeId, Arc<[Choice]>>>> = OnceLock::new();
    CACHE.get_or_init(Mutex::default)
}

#[cfg(test)]
mod tests {
    use bevy_ecs::change_detection::DetectChanges;
    use bevy_ecs::component::Component;
    use bevy_ecs::reflect::ReflectComponent;
    use bevy_ecs::resource::Resource;
    use bevy_ecs::world::FromWorld;
    use bevy_math::Vec2;
    use bevy_reflect::Reflect;

    use super::*;

    /// A component that is an enum itself, as `Visibility` is.
    #[derive(Component, Reflect, Debug, Clone, Copy, Default, PartialEq, Eq)]
    #[reflect(Component, Default)]
    enum Shown {
        #[default]
        Inherited,
        Hidden,
        Visible,
    }

    /// A color, as `Srgba` is one.
    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    #[reflect(Default)]
    struct Rgb {
        red: f32,
        green: f32,
        blue: f32,
    }

    /// An enum over ways of saying a color, as `Color` is: a tuple variant, a struct variant and a
    /// unit one.
    #[derive(Reflect, Debug, Clone, PartialEq)]
    #[reflect(Default)]
    enum Tint {
        Rgb(Rgb),
        Named { name: String },
        Plain,
    }

    impl Default for Tint {
        fn default() -> Self {
            Self::Rgb(Rgb { red: 1.0, green: 1.0, blue: 1.0 })
        }
    }

    /// Something reflection can hold and not write down, as the `Arc` inside a strong asset handle
    /// is.
    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(opaque, Clone, Debug, Default, PartialEq)]
    struct Secret;

    /// An enum with a variant that holds it, as `Handle<T>` is one.
    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Default)]
    enum Sealed {
        #[default]
        Empty,
        Holding(Secret),
    }

    /// A paint of layers, as `BackgroundGradient` is one: a list of an enum, a list of an enum
    /// holding a list, as a gradient holds its stops, and a list of a struct.
    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Coat {
        layers: Vec<Tint>,
        ramps: Vec<Ramp>,
        swatches: Vec<Rgb>,
    }

    /// A ramp of steps, as a gradient is of its stops.
    #[derive(Reflect, Debug, Clone, PartialEq)]
    #[reflect(Default)]
    enum Ramp {
        Steps { values: Vec<f32> },
    }

    impl Default for Ramp {
        fn default() -> Self {
            Self::Steps { values: Vec::new() }
        }
    }

    /// A reading, as a particle's size over its life is one: an enum whose variant holds a list,
    /// as `ParticleNumber::Curve` holds its keys.
    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Gauge {
        ramp: Ramp,
        pair: (Ramp, f32),
        reading: Reading,
    }

    /// The ways a reading holds its lists: in a struct, as `ParticleNumber::Curve` holds a
    /// `ParticleCurve` of keys; in a tuple; in a tuple struct; and in an array.
    #[derive(Reflect, Debug, Clone, PartialEq)]
    #[reflect(Default)]
    enum Reading {
        Line(Plot),
        Pair((Vec<f32>, f32)),
        Wrapped(Points),
        Fixed([Vec<f32>; 2]),
    }

    impl Default for Reading {
        fn default() -> Self {
            Self::Line(Plot { points: Vec::new(), scale: 1.0 })
        }
    }

    /// Points and a scale, as a curve is keys: named apart from the engine's Line, which a scene
    /// finds by its short name.
    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Default)]
    struct Plot {
        points: Vec<f32>,
        scale: f32,
    }

    /// Points, as a tuple struct.
    #[derive(Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Default)]
    struct Points(Vec<f32>);

    /// A light, as `PointLight` is one: a number, an enum, one that can hold an entity, and one
    /// that holds what cannot be written down.
    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Lamp {
        brightness: f32,
        tint: Tint,
        owner: Option<Entity>,
        sealed: Sealed,
    }

    /// A frame, as `PerspectiveProjection` is what `Projection::Perspective` holds: a struct, with
    /// an `Option` and a field a scene never writes.
    #[derive(Reflect, Debug, Clone, Copy, PartialEq)]
    #[reflect(Default)]
    struct Frame {
        width: f32,
        height: f32,
        note: Option<f32>,
        #[reflect(skip_serializing)]
        cached: f32,
    }

    impl Default for Frame {
        fn default() -> Self {
            Self { width: 16.0, height: 9.0, note: None, cached: 0.0 }
        }
    }

    /// An enum inside a variant, as a projection's scaling mode is.
    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    #[reflect(Default)]
    enum Focus {
        #[default]
        Near,
        Far {
            distance: f32,
            blur: f32,
        },
    }

    /// What a camera shoots, as `Projection` is: a variant holding a struct, a variant whose own
    /// fields hold a number, an enum and a vector, which has serialization of its own, a variant
    /// with nothing, one holding what has no default, and one holding two numbers.
    #[derive(Reflect, Debug, Clone, PartialEq)]
    #[reflect(Default)]
    enum Shot {
        Wide(Frame),
        Close { zoom: f32, focus: Focus, offset: Vec2 },
        Still,
        Marked(Mark),
        Split(f32, f32),
    }

    /// A value with no default and nothing to make one from: what [`Shot::Marked`] holds.
    #[derive(Reflect, Debug, Clone, PartialEq)]
    struct Mark(f32);

    impl Default for Shot {
        fn default() -> Self {
            Self::Wide(Frame::default())
        }
    }

    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Stage {
        shot: Shot,
    }

    /// A lens, as `OrthographicProjection` is one: no default, and a `FromWorld` that asks nothing
    /// of the world.
    #[derive(Reflect, Debug, Clone, Copy, PartialEq)]
    #[reflect(FromWorld)]
    struct Lens {
        scale: f32,
        far: f32,
    }

    impl FromWorld for Lens {
        fn from_world(_world: &mut World) -> Self {
            Self { scale: 1.0, far: 1000.0 }
        }
    }

    /// What a film is loaded with, which a world holds or does not.
    #[derive(Resource)]
    struct Stock(f32);

    /// A film: no default, and a `FromWorld` that needs what a world holds, as one reading an
    /// asset's would.
    #[derive(Reflect, Debug, Clone, Copy, PartialEq)]
    #[reflect(FromWorld)]
    struct Film {
        speed: f32,
    }

    impl FromWorld for Film {
        fn from_world(world: &mut World) -> Self {
            FILMS_MADE.with(|made| made.set(made.get() + 1));
            Self { speed: world.resource::<Stock>().0 }
        }
    }

    thread_local! {
        /// How often a film's `FromWorld` has run on this thread, each test being a thread of its
        /// own.
        static FILMS_MADE: std::cell::Cell<usize> = const { std::cell::Cell::new(0) };
    }

    /// What a projector holds, an enum no other test describes, so its variants' starting values
    /// are made by the test that asks for them.
    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    #[reflect(Default)]
    enum Reel {
        #[default]
        Empty,
        Film(Film),
    }

    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Projector {
        reel: Reel,
    }

    /// What is in front of a camera, as `Projection` holds a variant with no default.
    #[derive(Reflect, Debug, Clone, Copy, Default, PartialEq)]
    #[reflect(Default)]
    enum Optics {
        #[default]
        Bare,
        Lens(Lens),
        Film(Film),
    }

    #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
    #[reflect(Component, Default)]
    struct Rig {
        optics: Optics,
    }

    /// The value choosing `variant` gives, as the world's registry makes it.
    fn start_of(world: &World, variant: &Variant) -> Option<String> {
        variant.value(&world.resource::<AppTypeRegistry>().read()).map(str::to_owned)
    }

    /// Each variant of `choice` with the value choosing it gives.
    fn starts_of(world: &World, choice: &Choice) -> Vec<(&'static str, Option<String>)> {
        choice.variants.iter().map(|variant| (variant.name, start_of(world, variant))).collect()
    }

    fn world() -> World {
        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<Shown>();
        registry.write().register::<Lamp>();
        registry.write().register::<Stage>();
        registry.write().register::<Rig>();
        registry.write().register::<Projector>();
        registry.write().register::<Coat>();
        registry.write().register::<Gauge>();
        world.insert_resource(registry);
        world
    }

    /// What a scene writes of `held` where a load gives `given` - checked to come back, written
    /// onto what the load gives, as the whole value written there does.
    fn written_of(held: Shot, given: Shot) -> Option<String> {
        let mut world = world();
        let stage = id::<Stage>(&mut world);
        let entity = world.spawn(Stage { shot: held }).id();
        let probe = world.spawn(Stage { shot: given.clone() }).id();
        let choice = choices_of(&world, stage)[0].clone();

        let part = match difference(&world, entity, probe, stage, &choice) {
            Written::Part(part) => Some(part),
            Written::Whole => None,
            Written::Nothing => {
                panic!("nothing of it differs: nothing in `Shot` is Bevy's to work out")
            }
        };
        let whole = read(&world, entity, stage).unwrap().remove(0).1;

        let loaded = world.spawn(Stage { shot: given.clone() }).id();
        write(&mut world, loaded, stage, "shot", part.as_deref().unwrap_or(&whole)).unwrap();
        let wholly = world.spawn(Stage { shot: given }).id();
        write(&mut world, wholly, stage, "shot", &whole).unwrap();
        assert_eq!(
            world.get::<Stage>(loaded),
            world.get::<Stage>(wholly),
            "{part:?} against {whole}"
        );

        part
    }

    fn wide(width: f32, height: f32, note: Option<f32>) -> Shot {
        Shot::Wide(Frame { width, height, note, cached: 0.0 })
    }

    fn close(zoom: f32, focus: Focus, x: f32) -> Shot {
        Shot::Close { zoom, focus, offset: Vec2::new(x, 0.0) }
    }

    /// A variant the load gives writes only the fields that differ: a frame whose width alone
    /// changed writes that alone.
    #[test]
    fn a_variant_the_load_gives_is_written_a_field_at_a_time() {
        assert_eq!(
            written_of(wide(20.0, 9.0, None), wide(16.0, 9.0, None)).as_deref(),
            Some(r#"{"Wide":{"width":20.0}}"#)
        );
        assert_eq!(
            written_of(wide(20.0, 10.0, None), wide(16.0, 9.0, None)).as_deref(),
            Some(r#"{"Wide":{"width":20.0,"height":10.0}}"#),
            "in the order they are declared"
        );
        assert_eq!(
            written_of(
                Shot::Wide(Frame { width: 20.0, height: 9.0, note: None, cached: 3.0 }),
                wide(16.0, 9.0, None)
            )
            .as_deref(),
            Some(r#"{"Wide":{"width":20.0}}"#),
            "and never what is never written"
        );
    }

    /// Down through an enum inside the variant, where it holds the same variant too; and a vector,
    /// an `Option` and a variant of two fields whole.
    #[test]
    fn what_is_inside_a_variant_is_written_as_far_down_as_it_can_be() {
        let far = |distance, blur| Focus::Far { distance, blur };

        assert_eq!(
            written_of(close(1.0, far(3.0, 0.5), 1.0), close(1.0, far(2.0, 0.5), 0.0)).as_deref(),
            Some(r#"{"Close":{"focus":{"Far":{"distance":3.0}},"offset":[1.0,0.0]}}"#)
        );
        assert_eq!(
            written_of(close(1.0, far(3.0, 0.5), 0.0), close(1.0, Focus::Near, 0.0)).as_deref(),
            Some(r#"{"Close":{"focus":{"Far":{"distance":3.0,"blur":0.5}}}}"#),
            "an enum inside that chose another variant is written whole"
        );
        assert_eq!(
            written_of(wide(16.0, 9.0, Some(2.0)), wide(16.0, 9.0, Some(1.0))).as_deref(),
            Some(r#"{"Wide":{"note":2.0}}"#)
        );
        assert_eq!(
            written_of(Shot::Split(1.0, 2.0), Shot::Split(1.0, 3.0)).as_deref(),
            Some(r#"{"Split":[1.0,2.0]}"#)
        );
    }

    /// Another variant than the load gives writes what differs from what choosing it starts it as;
    /// one with no fields, or none it can be started from, is written whole.
    #[test]
    fn another_variant_is_written_against_what_choosing_it_gives() {
        let given = Shot::default();

        assert_eq!(
            written_of(close(2.0, Focus::Near, 0.0), given.clone()).as_deref(),
            Some(r#"{"Close":{"zoom":2.0}}"#)
        );
        assert_eq!(
            written_of(close(0.0, Focus::Near, 0.0), given.clone()).as_deref(),
            Some(r#"{"Close":{}}"#),
            "its name, where everything in it is what choosing it gives"
        );
        assert_eq!(
            written_of(wide(16.0, 9.0, None), Shot::Still).as_deref(),
            Some(r#"{"Wide":{}}"#),
            "a variant holding a struct is a struct written a field at a time"
        );
        assert_eq!(written_of(Shot::Still, given.clone()), None);
        assert_eq!(
            written_of(Shot::Marked(Mark(1.0)), given.clone()),
            None,
            "what it holds has no default"
        );
        assert_eq!(written_of(Shot::Split(1.0, 0.0), given), None);
    }

    /// What Bevy works out inside a variant is not what differs: a camera whose aspect ratio alone
    /// changed differs in nothing a scene writes, and one whose field of view changed too writes
    /// that alone. As with an orthographic projection's area, where the load gives that variant,
    /// and with the aspect ratio of a variant chosen against what choosing it starts it as.
    #[test]
    fn what_bevy_works_out_inside_a_variant_is_not_what_differs() {
        use bevy_camera::{OrthographicProjection, PerspectiveProjection, Projection};
        use bevy_math::Rect;

        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<Projection>();
        world.insert_resource(registry);
        let projection = id::<Projection>(&mut world);
        let choice = choices_of(&world, projection)[0].clone();

        let perspective = |fov: f32, aspect_ratio: f32| {
            Projection::Perspective(PerspectiveProjection {
                fov,
                aspect_ratio,
                ..PerspectiveProjection::default()
            })
        };
        let fov = PerspectiveProjection::default().fov;
        let given = world.spawn(perspective(fov, 1.0)).id();
        let wide = world.spawn(perspective(fov, 1.6)).id();
        let narrower = world.spawn(perspective(0.5, 1.6)).id();

        assert_eq!(difference(&world, wide, given, projection, &choice), Written::Nothing);
        assert_eq!(
            difference(&world, narrower, given, projection, &choice),
            Written::Part(r#"{"Perspective":{"fov":0.5}}"#.to_string())
        );

        let orthographic = |scale: f32, area: Rect| {
            Projection::Orthographic(OrthographicProjection {
                scale,
                area,
                ..OrthographicProjection::default_2d()
            })
        };
        let flat = world.spawn(orthographic(1.0, Rect::new(-1.0, -1.0, 1.0, 1.0))).id();
        let resized = world.spawn(orthographic(1.0, Rect::new(-800.0, -450.0, 800.0, 450.0))).id();
        let zoomed = world.spawn(orthographic(2.0, Rect::new(-1600.0, -900.0, 1600.0, 900.0))).id();

        assert_eq!(difference(&world, resized, flat, projection, &choice), Written::Nothing);
        assert_eq!(
            difference(&world, zoomed, flat, projection, &choice),
            Written::Part(r#"{"Orthographic":{"scale":2.0}}"#.to_string())
        );
        assert_eq!(
            difference(&world, wide, flat, projection, &choice),
            Written::Part(r#"{"Perspective":{}}"#.to_string()),
            "the aspect ratio against the one choosing it starts it as"
        );
    }

    /// A value naming only some of a variant's fields, as a scene writes one: the variant the enum
    /// holds keeps the rest, but for a struct with a default inside it, which takes its default;
    /// and another starts from what choosing it gives. One refused leaves the enum as it was.
    #[test]
    fn a_value_may_leave_fields_out() {
        let mut world = world();
        let stage = id::<Stage>(&mut world);
        let entity = world.spawn(Stage { shot: close(3.0, Focus::Near, 1.0) }).id();
        let shot = |world: &World| world.get::<Stage>(entity).unwrap().shot.clone();

        write(&mut world, entity, stage, "shot", r#"{"Close":{"zoom":5.0}}"#).unwrap();
        assert_eq!(shot(&world), close(5.0, Focus::Near, 1.0));

        write(&mut world, entity, stage, "shot", r#"{"Wide":{"height":12.0}}"#).unwrap();
        assert_eq!(shot(&world), wide(16.0, 12.0, None));

        // A struct with a default inside the variant is read as that default with the value's
        // fields on it, whatever it held: `Frame`, as `PerspectiveProjection` is.
        write(&mut world, entity, stage, "shot", r#"{"Wide":{"width":20.0,"height":10.0}}"#)
            .unwrap();
        write(&mut world, entity, stage, "shot", r#"{"Wide":{"height":12.0}}"#).unwrap();
        assert_eq!(shot(&world), wide(16.0, 12.0, None));

        write(&mut world, entity, stage, "shot", r#"{"Close":{}}"#).unwrap();
        assert_eq!(shot(&world), close(0.0, Focus::Near, 0.0));

        for wrong in [r#"{"Wide":{"width":"far"}}"#, r#"{"Wide":{"depth":1.0}}"#] {
            assert!(
                matches!(
                    write(&mut world, entity, stage, "shot", wrong),
                    Err(AbyssError::InvalidChoice(_))
                ),
                "{wrong} was taken"
            );
            assert_eq!(shot(&world), close(0.0, Focus::Near, 0.0), "{wrong} changed it");
        }
    }

    fn id<T: Component>(world: &mut World) -> ComponentId {
        world.register_component::<T>()
    }

    /// A component that is an enum is one at the empty path, and an enum field is one at its
    /// name - and one that can hold an entity, or hold something that cannot be written down, is
    /// not one at all.
    #[test]
    fn an_enum_component_and_an_enum_field_are_found() {
        let mut world = world();
        let shown = id::<Shown>(&mut world);
        let lamp = id::<Lamp>(&mut world);

        let paths =
            |choices: Arc<[Choice]>| choices.iter().map(|c| c.path.clone()).collect::<Vec<_>>();

        assert_eq!(paths(choices_of(&world, shown)), [""]);
        assert_eq!(paths(choices_of(&world, lamp)), ["tint"]);

        let registry = world.resource::<AppTypeRegistry>().read();
        let lamp_type = registry.get(TypeId::of::<Lamp>()).unwrap().type_info();
        let shown_type = registry.get(TypeId::of::<Shown>()).unwrap().type_info();
        assert!(!keeps_every_enum(lamp_type, &registry), "the entity and the secret are not kept");
        assert!(keeps_every_enum(shown_type, &registry));
    }

    /// Every variant starts from what its fields make by default, written as Bevy's reflection
    /// writes it.
    #[test]
    fn every_variant_starts_from_its_fields_defaults() {
        let mut world = world();
        let lamp = id::<Lamp>(&mut world);
        let shown = id::<Shown>(&mut world);

        let tint = &choices_of(&world, lamp)[0];
        let made = starts_of(&world, tint);
        let starts: Vec<(&str, Option<&str>)> =
            made.iter().map(|(name, value)| (*name, value.as_deref())).collect();

        assert_eq!(
            starts,
            [
                ("Rgb", Some(r#"{"Rgb":{"red":0.0,"green":0.0,"blue":0.0}}"#)),
                ("Named", Some(r#"{"Named":{"name":""}}"#)),
                ("Plain", Some(r#""Plain""#)),
            ]
        );

        let names: Vec<&str> =
            choices_of(&world, shown)[0].variants.iter().map(|v| v.name).collect();
        assert_eq!(names, ["Inherited", "Hidden", "Visible"]);
    }

    /// A variant holding a type with no default starts from what its `FromWorld` makes of an empty
    /// world, as Bevy makes a value from reflection: a lens asks nothing of it; a film needing what
    /// a world holds cannot be started, though the world described holds it. Chosen, the lens is
    /// what its `FromWorld` makes with the value's fields on it.
    #[test]
    fn a_variant_with_no_default_starts_from_its_from_world() {
        let mut world = world();
        world.insert_resource(Stock(400.0));
        let rig = id::<Rig>(&mut world);

        let optics = &choices_of(&world, rig)[0];
        let made = starts_of(&world, optics);
        let starts: Vec<(&str, Option<&str>)> =
            made.iter().map(|(name, value)| (*name, value.as_deref())).collect();

        assert_eq!(
            starts,
            [
                ("Bare", Some(r#""Bare""#)),
                ("Lens", Some(r#"{"Lens":{"scale":1.0,"far":1000.0}}"#)),
                ("Film", None),
            ]
        );

        let entity = world.spawn(Rig::default()).id();
        write(&mut world, entity, rig, "optics", r#"{"Lens":{"scale":0.5}}"#).unwrap();
        assert_eq!(
            world.get::<Rig>(entity).unwrap().optics,
            Optics::Lens(Lens { scale: 0.5, far: 1000.0 })
        );
    }

    /// A load makes no starting value it does not need: describing a component's enums makes none,
    /// and a value of another variant given whole is applied as it is. So a game's executable,
    /// built to abort on a panic, never runs a `FromWorld` that panics in an empty world, a film's,
    /// to load a scene, which writes such a variant whole.
    #[test]
    fn a_load_makes_no_starting_value_it_does_not_need() {
        let mut world = world();
        world.insert_resource(Stock(400.0));
        let projector = id::<Projector>(&mut world);
        FILMS_MADE.with(|made| made.set(0));

        let reel = &choices_of(&world, projector)[0];
        assert_eq!(reel.variants.iter().map(|v| v.name).collect::<Vec<_>>(), ["Empty", "Film"]);

        let entity = world.spawn(Projector::default()).id();
        write(&mut world, entity, projector, "reel", r#"{"Film":{"speed":200.0}}"#).unwrap();

        assert_eq!(world.get::<Projector>(entity).unwrap().reel, Reel::Film(Film { speed: 200.0 }));
        assert_eq!(FILMS_MADE.with(std::cell::Cell::get), 0);
    }

    /// A number in a variant that says what it starts as with `@VariantDefault` starts so, as its
    /// own kind of number, in a struct variant and a tuple one; one that says nothing starts from
    /// its type's default, and so does one holding no number, whatever it says. A scene writing
    /// some of the variant has the rest start so too.
    #[test]
    fn a_variant_starts_from_what_its_numbers_say() {
        use crate::hint::VariantDefault;

        #[derive(Reflect, Debug, Clone, PartialEq, Default)]
        #[reflect(Default)]
        enum Reach {
            #[default]
            Off,
            Round {
                #[reflect(@VariantDefault(2.5))]
                radius: f32,
                #[reflect(@VariantDefault(12.0))]
                steps: u32,
                #[reflect(@VariantDefault(1.0))]
                name: String,
                plain: f32,
            },
            Counted(#[reflect(@VariantDefault(-3.0))] i32),
        }

        #[derive(Component, Reflect, Debug, Clone, Default, PartialEq)]
        #[reflect(Component, Default)]
        struct Dial {
            reach: Reach,
        }

        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<Dial>();
        world.insert_resource(registry);
        let dial = id::<Dial>(&mut world);

        let reach = &choices_of(&world, dial)[0];
        let made = starts_of(&world, reach);
        let starts: Vec<(&str, Option<&str>)> =
            made.iter().map(|(name, value)| (*name, value.as_deref())).collect();
        assert_eq!(
            starts,
            [
                ("Off", Some(r#""Off""#)),
                ("Round", Some(r#"{"Round":{"radius":2.5,"steps":12,"name":"","plain":0.0}}"#)),
                ("Counted", Some(r#"{"Counted":-3}"#)),
            ]
        );

        let entity = world.spawn(Dial::default()).id();
        write(&mut world, entity, dial, "reach", r#"{"Round":{"plain":4.0}}"#).unwrap();
        assert_eq!(
            world.get::<Dial>(entity).unwrap().reach,
            Reach::Round { radius: 2.5, steps: 12, name: String::new(), plain: 4.0 }
        );
    }

    /// Every shape a Particle Emitter is given starts sized, all of it sending particles: none a
    /// point no particle leaves.
    #[test]
    fn every_particle_shape_starts_sized() {
        use crate::particles::{ParticleEmitter, ParticleShape};

        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<ParticleEmitter>();
        world.insert_resource(registry);
        let emitter = id::<ParticleEmitter>(&mut world);

        let choices = choices_of(&world, emitter);
        let shape = choices.iter().find(|choice| choice.path == "shape").unwrap();
        let starts: Vec<ParticleShape> = shape
            .variants
            .iter()
            .map(|variant| {
                let value = start_of(&world, variant).unwrap();
                let entity = world.spawn(ParticleEmitter::default()).id();
                write(&mut world, entity, emitter, "shape", &value).unwrap();
                world.get::<ParticleEmitter>(entity).unwrap().shape
            })
            .collect();

        assert_eq!(
            starts,
            [
                ParticleShape::Cone { angle: 25.0, radius: 1.0, thickness: 1.0 },
                ParticleShape::Sphere { radius: 1.0, thickness: 1.0 },
                ParticleShape::Hemisphere { radius: 1.0, thickness: 1.0 },
                ParticleShape::Box { width: 1.0, height: 1.0, depth: 1.0 },
                ParticleShape::Circle { radius: 1.0, thickness: 1.0, arc: 360.0 },
                ParticleShape::Edge { length: 2.0 },
            ]
        );
        assert_eq!(
            starts[0],
            ParticleShape::default(),
            "a cone picked again is as the emitter starts"
        );
    }

    /// A camera's projection made orthographic starts as Bevy's 3D orthographic projection, which
    /// its `FromWorld` gives, since Bevy gives it no default.
    #[test]
    fn a_projection_made_orthographic_starts_as_bevys_3d_one() {
        use bevy_camera::{OrthographicProjection, Projection, ScalingMode};

        let mut world = World::new();
        let registry = AppTypeRegistry::default();
        registry.write().register::<Projection>();
        world.insert_resource(registry);
        let projection = id::<Projection>(&mut world);
        let camera = world.spawn(Projection::default()).id();

        let choice = choices_of(&world, projection)[0].clone();
        let orthographic = choice.variants.iter().find(|v| v.name == "Orthographic").unwrap();
        let value = start_of(&world, orthographic).unwrap();
        write(&mut world, camera, projection, "", &value).unwrap();

        let Projection::Orthographic(made) = world.get::<Projection>(camera).unwrap() else {
            panic!("the camera's projection is not orthographic");
        };
        let bevy = OrthographicProjection::default_3d();
        assert_eq!(
            (made.near, made.far, made.scale, made.viewport_origin, made.area),
            (bevy.near, bevy.far, bevy.scale, bevy.viewport_origin, bevy.area)
        );
        assert!(matches!(made.scaling_mode, ScalingMode::WindowSize));
    }

    /// A value is read as Bevy's reflection writes it, and written back - another variant, or the
    /// same one holding something else.
    #[test]
    fn a_value_is_read_and_written_by_name() {
        let mut world = world();
        let lamp = id::<Lamp>(&mut world);
        let shown = id::<Shown>(&mut world);
        let entity = world.spawn((Lamp::default(), Shown::Hidden)).id();

        assert_eq!(
            read(&world, entity, lamp).unwrap(),
            [("tint".to_string(), r#"{"Rgb":{"red":1.0,"green":1.0,"blue":1.0}}"#.to_string())]
        );
        assert_eq!(
            read(&world, entity, shown).unwrap(),
            [(String::new(), r#""Hidden""#.to_string())]
        );

        write(&mut world, entity, lamp, "tint", r#"{"Named":{"name":"sun"}}"#).unwrap();
        write(&mut world, entity, shown, "", r#""Visible""#).unwrap();

        assert_eq!(world.get::<Lamp>(entity).unwrap().tint, Tint::Named { name: "sun".into() });
        assert_eq!(world.get::<Shown>(entity), Some(&Shown::Visible));

        write(&mut world, entity, lamp, "tint", r#"{"Rgb":{"red":0.5,"green":0.25,"blue":0.0}}"#)
            .unwrap();
        assert_eq!(
            world.get::<Lamp>(entity).unwrap().tint,
            Tint::Rgb(Rgb { red: 0.5, green: 0.25, blue: 0.0 })
        );
    }

    /// What is not a value of the enum is refused, and leaves the component as it was; a path
    /// that names no enum is refused as that.
    #[test]
    fn what_is_not_a_value_of_the_enum_is_refused() {
        let mut world = world();
        let lamp = id::<Lamp>(&mut world);
        let entity = world.spawn(Lamp::default()).id();

        for wrong in [r#""Purple""#, r#"{"Rgb":{"red":"loud"}}"#, "{", r#""Plain" and more"#] {
            assert!(
                matches!(
                    write(&mut world, entity, lamp, "tint", wrong),
                    Err(AbyssError::InvalidChoice(_))
                ),
                "{wrong} was taken"
            );
        }

        assert_eq!(world.get::<Lamp>(entity).unwrap().tint, Tint::default());
        assert!(matches!(
            write(&mut world, entity, lamp, "brightness", r#""Plain""#),
            Err(AbyssError::ChoiceNotFound(_))
        ));
    }

    /// What crosses the boundary is JSON a reader can take apart, with each value as it was
    /// written - a color's fields in the order the type declares them.
    #[test]
    fn what_crosses_is_json_with_every_value_as_it_was() {
        let mut world = world();
        let lamp = id::<Lamp>(&mut world);
        let entity = world.spawn(Lamp::default()).id();

        let described =
            choices_json(&choices_of(&world, lamp), &world.resource::<AppTypeRegistry>().read());
        assert!(described.starts_with(
            r#"[{"path":"tint","variants":[{"name":"Rgb","value":{"Rgb":{"red":0.0,"#
        ));
        assert!(described.ends_with(r#"{"name":"Plain","value":"Plain"}]}]"#));
        serde_json::from_str::<serde_json::Value>(&described).expect("JSON");

        let values = values_json(&read(&world, entity, lamp).unwrap());
        assert_eq!(values, r#"{"tint":{"Rgb":{"red":1.0,"green":1.0,"blue":1.0}}}"#);
    }

    /// A list of an enum is a choice with no variants, read and written whole as Bevy writes it, a
    /// shorter list written over a longer one leaving the shorter one; a list of a struct is none.
    #[test]
    fn a_list_of_enums_is_kept_whole() {
        let mut world = world();
        let coat = id::<Coat>(&mut world);
        let found = choices_of(&world, coat);
        assert_eq!(
            found.iter().map(|choice| choice.path.as_str()).collect::<Vec<_>>(),
            ["layers", "ramps"]
        );
        assert!(found[0].variants.is_empty());

        let entity = world.spawn(Coat { layers: vec![Tint::Plain], ..Coat::default() }).id();
        assert_eq!(
            read(&world, entity, coat).unwrap()[0],
            ("layers".to_string(), r#"["Plain"]"#.to_string())
        );

        write(&mut world, entity, coat, "layers", r#"[{"Named":{"name":"sun"}},"Plain","Plain"]"#)
            .unwrap();
        assert_eq!(
            world.get::<Coat>(entity).unwrap().layers,
            [Tint::Named { name: "sun".into() }, Tint::Plain, Tint::Plain]
        );
        write(&mut world, entity, coat, "layers", r#"["Plain"]"#).unwrap();
        assert_eq!(world.get::<Coat>(entity).unwrap().layers, [Tint::Plain]);
        write(&mut world, entity, coat, "layers", "[]").unwrap();
        assert!(world.get::<Coat>(entity).unwrap().layers.is_empty());

        // A list inside one written shorter is the shorter one too.
        write(&mut world, entity, coat, "ramps", r#"[{"Steps":{"values":[1.0,2.0,3.0]}}]"#)
            .unwrap();
        write(&mut world, entity, coat, "ramps", r#"[{"Steps":{"values":[1.0]}}]"#).unwrap();
        assert_eq!(world.get::<Coat>(entity).unwrap().ramps, [Ramp::Steps { values: vec![1.0] }]);
        assert!(
            write(&mut world, entity, coat, "ramps", r#"[{"Steps":{"values":"none"}}]"#).is_err()
        );
        assert_eq!(world.get::<Coat>(entity).unwrap().ramps, [Ramp::Steps { values: vec![1.0] }]);
    }

    /// A UI element's grid tracks are choices of their own, each kept whole as a list of enums is:
    /// read as Bevy writes them and given back to another element, a shorter list written over a
    /// longer one leaving the shorter one. So nothing of a `Node` is left out, and a document says
    /// nothing of it as it is saved.
    #[test]
    fn a_grids_tracks_are_kept_whole() {
        use bevy_ui::{GridTrack, Node, RepeatedGridTrack};

        let mut world = world();
        world.resource::<AppTypeRegistry>().write().register::<Node>();
        let node = id::<Node>(&mut world);
        let paths: Vec<String> =
            choices_of(&world, node).iter().map(|choice| choice.path.clone()).collect();
        for tracks in
            ["grid_template_rows", "grid_template_columns", "grid_auto_rows", "grid_auto_columns"]
        {
            assert!(paths.iter().any(|path| path == tracks), "{tracks} is not among {paths:?}");
        }

        let laid = world
            .spawn(Node {
                grid_template_columns: vec![
                    RepeatedGridTrack::flex(3, 1.0),
                    RepeatedGridTrack::px(1, 120.0),
                ],
                grid_auto_rows: vec![GridTrack::auto(), GridTrack::min_content()],
                ..Node::default()
            })
            .id();
        let read = read(&world, laid, node).unwrap();
        let given = |path: &str| read.iter().find(|(at, _)| at == path).unwrap().1.clone();

        let other = world.spawn(Node::default()).id();
        write(&mut world, other, node, "grid_template_columns", &given("grid_template_columns"))
            .unwrap();
        write(&mut world, other, node, "grid_auto_rows", &given("grid_auto_rows")).unwrap();
        let (kept, from) = (world.get::<Node>(other).unwrap(), world.get::<Node>(laid).unwrap());
        assert_eq!(kept.grid_template_columns, from.grid_template_columns);
        assert_eq!(kept.grid_auto_rows, from.grid_auto_rows);

        write(&mut world, other, node, "grid_auto_rows", &given("grid_auto_columns")).unwrap();
        assert!(world.get::<Node>(other).unwrap().grid_auto_rows.is_empty());

        assert_eq!(
            crate::reflect::registered_is_complete(&world, node),
            Some(true),
            "nothing of a Node is left out"
        );
    }

    /// An enum whose variant holds a list, written with fewer in it, holds fewer: the list given is
    /// the list, inside the variant as at the top; and down through a tuple, and with a field left
    /// out.
    #[test]
    fn a_list_inside_a_variant_written_shorter_is_shorter() {
        let mut world = world();
        let gauge = id::<Gauge>(&mut world);
        let entity = world.spawn(Gauge::default()).id();

        write(&mut world, entity, gauge, "ramp", r#"{"Steps":{"values":[1.0,2.0,3.0]}}"#).unwrap();
        write(&mut world, entity, gauge, "ramp", r#"{"Steps":{"values":[4.0]}}"#).unwrap();
        assert_eq!(world.get::<Gauge>(entity).unwrap().ramp, Ramp::Steps { values: vec![4.0] });
        write(&mut world, entity, gauge, "ramp", r#"{"Steps":{"values":[]}}"#).unwrap();
        assert_eq!(world.get::<Gauge>(entity).unwrap().ramp, Ramp::Steps { values: vec![] });
        write(&mut world, entity, gauge, "ramp", r#"{"Steps":{}}"#).unwrap();
        assert_eq!(world.get::<Gauge>(entity).unwrap().ramp, Ramp::Steps { values: vec![] });

        world.get_mut::<Gauge>(entity).unwrap().pair =
            (Ramp::Steps { values: vec![1.0, 2.0] }, 5.0);
        write(&mut world, entity, gauge, "pair.0", r#"{"Steps":{"values":[9.0]}}"#).unwrap();
        assert_eq!(
            world.get::<Gauge>(entity).unwrap().pair,
            (Ramp::Steps { values: vec![9.0] }, 5.0)
        );

        // In a struct in a variant, as a curve's keys are.
        let reading = |world: &World| world.get::<Gauge>(entity).unwrap().reading.clone();
        world.get_mut::<Gauge>(entity).unwrap().reading =
            Reading::Line(Plot { points: vec![1.0, 2.0, 3.0], scale: 2.0 });
        write(&mut world, entity, gauge, "reading", r#"{"Line":{"points":[4.0],"scale":2.0}}"#)
            .unwrap();
        assert_eq!(reading(&world), Reading::Line(Plot { points: vec![4.0], scale: 2.0 }));

        // In a tuple, a tuple struct and an array in a variant.
        write(&mut world, entity, gauge, "reading", r#"{"Pair":[[1.0,2.0,3.0],5.0]}"#).unwrap();
        write(&mut world, entity, gauge, "reading", r#"{"Pair":[[6.0],5.0]}"#).unwrap();
        assert_eq!(reading(&world), Reading::Pair((vec![6.0], 5.0)));
        write(&mut world, entity, gauge, "reading", r#"{"Wrapped":[1.0,2.0,3.0]}"#).unwrap();
        write(&mut world, entity, gauge, "reading", r#"{"Wrapped":[7.0]}"#).unwrap();
        assert_eq!(reading(&world), Reading::Wrapped(Points(vec![7.0])));
        write(&mut world, entity, gauge, "reading", r#"{"Fixed":[[1.0,2.0],[3.0,4.0]]}"#).unwrap();
        write(&mut world, entity, gauge, "reading", r#"{"Fixed":[[8.0],[]]}"#).unwrap();
        assert_eq!(reading(&world), Reading::Fixed([vec![8.0], vec![]]));
    }

    /// A write through here is a change Bevy sees, which is what makes visibility propagate.
    #[test]
    fn a_write_is_a_change() {
        let mut world = world();
        let shown = id::<Shown>(&mut world);
        let entity = world.spawn(Shown::Inherited).id();
        world.clear_trackers();

        write(&mut world, entity, shown, "", r#""Hidden""#).unwrap();

        assert!(world.entity(entity).get_ref::<Shown>().unwrap().is_changed());
    }
}
