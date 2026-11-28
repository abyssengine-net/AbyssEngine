//! An emitter's material, kept as its texture is.
//!
//! [`ParticleEmitter::material`] holds a handle, which reflection cannot write out. So, as for its
//! texture ([`super::texture`]), the engine keeps it among the emitter's choices, at
//! [`MATERIAL_CHOICE`], in the form a UI element's material takes ([`crate::ui::material`]): `null`
//! for none - the emitter's texture and blending then say how its particles look - and
//! `{"material":"effects/smoke.mat","guid":"..."}` for a material file, found by its identity where the
//! asset index knows it. A material of Bevy's own surface draws them as it draws a mesh, lit or not,
//! by its alpha mode; one running a game's shader draws them by its shader, blended premultiplied.

use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;

use super::{EmitterMaterial, ParticleEmitter};
use crate::asset::{AnyMaterial, AssetRegistry};
use crate::{AbyssError, AbyssResult};

/// Where an emitter keeps its material among its choices.
pub const MATERIAL_CHOICE: &str = "material";

/// Whether two entities' emitters are drawn with the same material, or neither with one: what tells a
/// scene whether a load gives an emitter its material as it is (`crate::implied`).
pub(crate) fn same_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<ParticleEmitter>(entity).map(|emitter| &emitter.material);
    drawn(entity) == drawn(other)
}

/// The material an emitter is drawn with, as a scene keeps it: `null` for none, and a file by its path
/// and identity. `None` for an entity with no emitter, and for a material no file was read for.
pub(crate) fn material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let emitter = world.get_entity(entity).ok()?.get::<ParticleEmitter>()?;
    material_written(registry, &emitter.material)
}

/// `material` as a scene keeps it among a component's choices - an emitter's, its trails', a
/// Trail's: `null` for none, and a file by its path and identity. `None` for a material no file was
/// read for.
pub(crate) fn material_written(
    registry: &AssetRegistry,
    material: &EmitterMaterial,
) -> Option<String> {
    let id = match material {
        EmitterMaterial::None => return Some("null".to_owned()),
        EmitterMaterial::Standard(handle) => registry.material_id(handle),
        EmitterMaterial::Shaded(handle) => registry.shaded_id(handle),
    }?;
    let path = registry.asset_path(id).ok().filter(|path| !path.is_empty())?;
    let written = match registry.asset_index().id_of(path) {
        Some(file) => serde_json::json!({ "material": path, "guid": file.text() }),
        None => serde_json::json!({ "material": path }),
    };
    Some(written.to_string())
}

/// The material file `named` names, as [`material_written`] writes one, read: found by its identity
/// where it moved, else by its path.
///
/// # Errors
///
/// What `invalid` says for one naming no file, and what reading the file refuses.
pub(crate) fn material_named(
    world: &mut World,
    registry: &mut AssetRegistry,
    named: &serde_json::Map<String, serde_json::Value>,
    invalid: &dyn Fn(&str) -> crate::AbyssError,
) -> AbyssResult<EmitterMaterial> {
    let known = named
        .get("guid")
        .and_then(serde_json::Value::as_str)
        .and_then(crate::asset::index::FileId::parse)
        .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
    let path = known
        .or_else(|| named.get("material").and_then(serde_json::Value::as_str).map(str::to_owned))
        .ok_or_else(|| invalid("names no file"))?;
    let id = registry.load_material(world, &path)?;
    Ok(match registry.any_material(id)? {
        AnyMaterial::Standard(handle) => EmitterMaterial::Standard(handle),
        AnyMaterial::Shaded(handle) => EmitterMaterial::Shaded(handle),
    })
}

/// Has an emitter drawn with the material `json` names, as [`material_choice`] writes one: none, or
/// the file read, or found by its identity where it moved.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no emitter.
pub(crate) fn choose_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a particle emitter's material {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let material = match &value {
        serde_json::Value::Null => EmitterMaterial::None,
        serde_json::Value::Object(named) => material_named(world, registry, named, &invalid)?,
        _ => return Err(invalid("is neither none nor a file")),
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut emitter =
        found.get_mut::<ParticleEmitter>().ok_or(AbyssError::ComponentNotPresent {
            entity: entity.to_bits(),
            component: component.index() as u32,
        })?;
    if emitter.material != material {
        emitter.material = material;
    }
    Ok(())
}
