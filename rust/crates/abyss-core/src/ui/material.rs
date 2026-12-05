//! A UI element's material, kept as its image is.
//!
//! Bevy's `MaterialNode` draws an element with a material (bevy_ui_render 0.20.1,
//! `src/ui_material.rs:166-182`), and holds it as a handle, which reflection cannot write out. So,
//! as an element's image ([`super::image`]), the engine keeps it among the element's choices, at
//! [`MATERIAL_CHOICE`]: `null` for none, and `{"material":"ui/fill.mat","guid":"..."}` for a material
//! file, found by its identity where the asset index knows it. A document, a scene and a pack write
//! it and read it back as they do an image. Only a material running a game's shader draws a UI
//! element: the engine's [`ShaderMaterial`], which is Bevy's UI material too ([`crate::shading`]).

#[cfg(feature = "ui")]
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
#[cfg(feature = "ui")]
use bevy_ui_render::ui_material::MaterialNode;

use crate::asset::{AnyMaterial, AssetRegistry};
use crate::shading::ShaderMaterial;
use crate::{AbyssError, AbyssResult};

/// Where a `MaterialNode` keeps its material among its choices.
pub const MATERIAL_CHOICE: &str = "material";

/// Whether `component` is Bevy's `MaterialNode` drawing the engine's [`ShaderMaterial`].
#[cfg(feature = "ui")]
pub(crate) fn is_material_node(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<MaterialNode<ShaderMaterial>>(world, component)
}

/// The material an element is drawn with, as a document keeps it: `null` for none, and a file by
/// its path and identity. `None` for an entity with no `MaterialNode`, and for a material no file
/// was read for - one a game made or copied as it played.
#[cfg(feature = "ui")]
pub(crate) fn material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let node = world.get_entity(entity).ok()?.get::<MaterialNode<ShaderMaterial>>()?;
    written(registry, &node.0)
}

/// A material running a game's shader as a choice keeps it, a UI element's and a sprite's alike:
/// `null` for none, and a file by its path and identity. `None` for a material no file was read for.
pub(crate) fn written(
    registry: &AssetRegistry,
    material: &bevy_asset::Handle<ShaderMaterial>,
) -> Option<String> {
    let Some(id) = registry.shaded_id(material) else {
        return (*material == bevy_asset::Handle::default()).then(|| "null".to_owned());
    };
    let path = registry.asset_path(id).ok().filter(|path| !path.is_empty())?;
    let written = match registry.asset_index().id_of(path) {
        Some(file) => serde_json::json!({ "material": path, "guid": file.text() }),
        None => serde_json::json!({ "material": path }),
    };
    Some(written.to_string())
}

/// The material a choice names, as [`written`] writes one: none for `null`, and otherwise the
/// file's, read or found by its identity where it moved, with its path. `noun` says what is being
/// chosen, for a refusal: `a UI material`.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, and what reading the file
/// refuses.
pub(crate) fn chosen(
    world: &mut World,
    registry: &mut AssetRegistry,
    json: &str,
    noun: &str,
) -> AbyssResult<Option<(AnyMaterial, String)>> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("{noun} {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    match &value {
        serde_json::Value::Null => Ok(None),
        serde_json::Value::Object(named) => {
            let known = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse)
                .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
            let path = known
                .or_else(|| {
                    named.get("material").and_then(serde_json::Value::as_str).map(str::to_owned)
                })
                .ok_or_else(|| invalid("names no file"))?;
            let id = registry.load_material(world, &path)?;
            Ok(Some((registry.any_material(id)?, path)))
        }
        _ => Err(invalid("is neither none nor a file")),
    }
}

/// Has an element drawn with the material `json` names, as [`material_choice`] writes one, giving it
/// a `MaterialNode` if it carries none: the file read, or found by its identity where it moved.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, [`AbyssError::InvalidMaterial`]
/// for a material running Bevy's own surface, which draws no UI element, what reading the file
/// refuses, and [`AbyssError::EntityNotFound`] for an entity that is gone.
#[cfg(feature = "ui")]
pub(crate) fn choose_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let handle = match chosen(world, registry, json, "a UI material")? {
        None => bevy_asset::Handle::default(),
        Some((AnyMaterial::Shaded(handle), _)) => handle,
        Some((AnyMaterial::Standard(_), path)) => return Err(drawn_by_surface(&path)),
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    match found.get_mut::<MaterialNode<ShaderMaterial>>() {
        Some(mut node) if node.0 != handle => node.0 = handle,
        Some(_) => {}
        None => {
            found.insert(MaterialNode(handle));
        }
    }
    Ok(())
}

/// Whether two entities' elements are drawn with the same material, or neither with one: what
/// tells a scene whether a load gives an element its material as it is, which reflection cannot read
/// (`crate::implied`).
#[cfg(feature = "ui")]
pub(crate) fn same_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<MaterialNode<ShaderMaterial>>(entity).map(|node| node.0.id());
    drawn(entity) == drawn(other)
}

/// Why a material running Bevy's own surface draws no UI element.
#[cfg(feature = "ui")]
pub(crate) fn drawn_by_surface(path: &str) -> AbyssError {
    AbyssError::InvalidMaterial(format!(
        "{path} runs Bevy's own surface, which draws meshes: a UI element is drawn by a material running a UI shader"
    ))
}
