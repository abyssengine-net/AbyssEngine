//! An emitter's mesh, kept as its texture is.
//!
//! [`ParticleEmitter::mesh`] is a handle, which reflection cannot write out. So, as for its texture
//! ([`super::texture`]), the engine keeps it among the emitter's choices, at [`MESH_CHOICE`]: `null`
//! for none - a Mesh emitter draws nothing until it is given one - `{"shape":"Cube"}` for one of the
//! engine's primitives, and `{"mesh":"models/rock.gltf#Mesh0","guid":"..."}` for a model's mesh, its
//! model found by its identity where the asset index knows it. A scene, a prefab and a pack write it
//! and read it back as they do a texture.

use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;

use super::ParticleEmitter;
use crate::asset::AssetRegistry;
use crate::{AbyssError, AbyssResult};

/// Where an emitter keeps its mesh among its choices.
pub const MESH_CHOICE: &str = "mesh";

/// Whether two entities' emitters draw the same mesh, or neither has an emitter: what tells a scene
/// whether a load gives an emitter its mesh as it is (`crate::implied`).
pub(crate) fn same_mesh(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<ParticleEmitter>(entity).map(|emitter| emitter.mesh.id());
    drawn(entity) == drawn(other)
}

/// The mesh an emitter draws, as a scene keeps it: `null` for none, one of the engine's primitives
/// by its name, or a model's mesh by its path, `models/rock.gltf#Mesh0`, and its model's identity.
/// `None` for an entity with no emitter, and for a mesh no file or primitive made, which nothing could
/// find again.
pub(crate) fn mesh_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let emitter = world.get_entity(entity).ok()?.get::<ParticleEmitter>()?;
    if emitter.mesh == bevy_asset::Handle::default() {
        return Some("null".to_owned());
    }

    let id = registry.mesh_id(&emitter.mesh)?;
    if let Some(name) = registry.mesh_name(id)
        && crate::primitive::Primitive::named(name).is_some()
    {
        return Some(serde_json::json!({ "shape": name }).to_string());
    }

    let path = registry.asset_path(id).ok().filter(|path| !path.is_empty())?;
    let model = path.split_once('#').map_or(path, |(model, _)| model);
    let written = match registry.asset_index().id_of(model) {
        Some(file) => serde_json::json!({ "mesh": path, "guid": file.text() }),
        None => serde_json::json!({ "mesh": path }),
    };
    Some(written.to_string())
}

/// Has an emitter draw the mesh `json` names, as [`mesh_choice`] writes one: none, one of the
/// engine's primitives, or a model's mesh, its model found by its identity where it moved.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no mesh that way, what loading the mesh refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no emitter.
pub(crate) fn choose_mesh(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid =
        |why: &str| AbyssError::InvalidChoice(format!("a particle emitter's mesh {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let mesh = match &value {
        serde_json::Value::Null => bevy_asset::Handle::default(),
        serde_json::Value::Object(named) if named.contains_key("shape") => {
            let primitive = named
                .get("shape")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::primitive::Primitive::named)
                .ok_or_else(|| invalid("names no primitive the engine makes"))?;
            let id = registry.primitive_mesh(world, primitive)?;
            registry.mesh(id)?
        }
        serde_json::Value::Object(named) => {
            let written = named
                .get("mesh")
                .and_then(serde_json::Value::as_str)
                .ok_or_else(|| invalid("names no mesh"))?;
            // Its model where the asset index says it is now, the mesh's label kept.
            let path = match (
                named
                    .get("guid")
                    .and_then(serde_json::Value::as_str)
                    .and_then(crate::asset::index::FileId::parse)
                    .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned)),
                written.split_once('#'),
            ) {
                (Some(model), Some((_, label))) => format!("{model}#{label}"),
                _ => written.to_owned(),
            };
            let id = registry.load_mesh(world, &path)?;
            registry.mesh(id)?
        }
        _ => return Err(invalid("is neither none, a primitive nor a model's mesh")),
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut emitter =
        found.get_mut::<ParticleEmitter>().ok_or(AbyssError::ComponentNotPresent {
            entity: entity.to_bits(),
            component: component.index() as u32,
        })?;
    if emitter.mesh != mesh {
        emitter.mesh = mesh;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::asset::index::{AssetIndex, FileId};
    use crate::world::{AbyssWorld, WorldSetup};

    /// An emitter's mesh is one of its choices, as its texture is: none; one of the engine's
    /// primitives; a model's mesh found by its model's identity where it has moved; and none again.
    #[test]
    fn an_emitters_mesh_is_one_of_its_choices() {
        let root = std::env::temp_dir().join(format!("abyss-particle-mesh-{}", std::process::id()));
        std::fs::create_dir_all(root.join("models")).unwrap();
        std::fs::write(
            root.join("models").join("pyramid.gltf"),
            include_bytes!("../../../../../assets/models/pyramid.gltf"),
        )
        .unwrap();
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
        let pyramid = FileId([7; 16]);
        let mut index = AssetIndex::default();
        index.insert(pyramid, "models/pyramid.gltf");
        world.use_asset_index(index);

        let (emitter, ..) = world.component_lookup("ParticleEmitter").unwrap();
        let choices = world.component_choices(emitter).unwrap();
        let mesh = choices.iter().find(|choice| choice.path == MESH_CHOICE).unwrap();
        assert!(mesh.variants.is_empty());

        let entity = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
        let bits = entity.to_bits();
        let read = |world: &AbyssWorld| {
            let read = world.read_choices(bits, emitter).unwrap();
            read.iter().find(|(path, _)| path == MESH_CHOICE).map(|(_, json)| json.clone())
        };
        let drawn = |world: &AbyssWorld| {
            world.bevy_world().get::<ParticleEmitter>(entity).unwrap().mesh.clone()
        };
        assert_eq!(read(&world).as_deref(), Some("null"), "none");

        world.write_choice(bits, emitter, MESH_CHOICE, r#"{"shape":"Cube"}"#).unwrap();
        assert_eq!(read(&world).as_deref(), Some(r#"{"shape":"Cube"}"#));
        let cube = drawn(&world);
        assert_ne!(cube, bevy_asset::Handle::default());

        world
            .write_choice(
                bits,
                emitter,
                MESH_CHOICE,
                &format!(
                    r#"{{"mesh":"old/pyramid.gltf#Mesh0/Primitive0","guid":"{}"}}"#,
                    pyramid.text()
                ),
            )
            .unwrap();
        let written: serde_json::Value = serde_json::from_str(&read(&world).unwrap()).unwrap();
        assert_eq!(
            written,
            serde_json::json!({ "mesh": "models/pyramid.gltf#Mesh0/Primitive0", "guid": pyramid.text() })
        );
        assert_ne!(drawn(&world), cube);

        let other = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
        world
            .write_choice(
                other.to_bits(),
                emitter,
                MESH_CHOICE,
                r#"{"mesh":"models/pyramid.gltf#Mesh0/Primitive0"}"#,
            )
            .unwrap();
        assert!(same_mesh(world.bevy_world(), entity, other), "one mesh for one model's");

        world.write_choice(bits, emitter, MESH_CHOICE, "null").unwrap();
        assert_eq!(drawn(&world), bevy_asset::Handle::default());
        assert!(!same_mesh(world.bevy_world(), entity, other));
        assert!(world.write_choice(bits, emitter, MESH_CHOICE, r#"{"shape":"Teapot"}"#).is_err());
        assert!(world.write_choice(bits, emitter, MESH_CHOICE, "7").is_err());
        let _ = std::fs::remove_dir_all(root);
    }

    /// A scene writes down an emitter's mesh and texture where a load would not give them back: a
    /// cube and a circle, and not the none and the soft dot a load gives an emitter.
    #[test]
    fn a_scene_writes_down_a_mesh_and_a_texture_a_load_would_not_give() {
        let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
        let (emitter, ..) = world.component_lookup("ParticleEmitter").unwrap();
        let choices = world.component_choices(emitter).unwrap();
        let place = |path: &str| choices.iter().position(|choice| choice.path == path).unwrap();
        let (mesh, texture) = (place(MESH_CHOICE), place(super::super::texture::TEXTURE_CHOICE));

        let plain = world.bevy_world_mut().spawn(ParticleEmitter::default()).id().to_bits();
        let drawn = world.bevy_world_mut().spawn(ParticleEmitter::default()).id().to_bits();
        world.write_choice(drawn, emitter, MESH_CHOICE, r#"{"shape":"Cube"}"#).unwrap();
        world
            .write_choice(
                drawn,
                emitter,
                super::super::texture::TEXTURE_CHOICE,
                r#"{"shape":"Circle"}"#,
            )
            .unwrap();
        let given = |world: &mut AbyssWorld, entity| {
            let answer = world.given(entity, &[emitter], &[emitter]).unwrap().remove(0);
            (answer.choices[mesh], answer.choices[texture])
        };
        assert_eq!(given(&mut world, plain), (true, true), "what a load gives an emitter");
        assert_eq!(given(&mut world, drawn), (false, false), "written down");
    }
}
