//! An emitter's texture, kept as a sprite's image is.
//!
//! [`ParticleEmitter::texture`] is a handle, which reflection cannot write out. So, as for a sprite
//! ([`crate::sprite`]), the engine keeps it among the emitter's choices, at [`TEXTURE_CHOICE`], in
//! the same form: `null` for none - [`SOFT_DOT`], the soft white dot an emitter draws until it is
//! given a picture - `{"shape":"Circle"}` for one of the engine's shapes, and
//! `{"image":"effects/spark.png","guid":"..."}` for a file, found by its identity where the asset index
//! knows it. A scene, a prefab and a pack write it and read it back as they do a sprite's image.

use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;

use super::ParticleEmitter;
use super::draw::SOFT_DOT;
use crate::{AbyssError, AbyssResult};

/// Where an emitter keeps its texture among its choices.
pub const TEXTURE_CHOICE: &str = "texture";

/// Whether `component` is the Particle Emitter.
pub(crate) fn is_emitter(world: &World, component: ComponentId) -> bool {
    world.components().get_info(component).and_then(|info| info.type_id())
        == Some(core::any::TypeId::of::<ParticleEmitter>())
}

/// Whether two entities' emitters draw the same texture, or neither has an emitter: what tells a
/// scene whether a load gives an emitter its texture as it is, which reflection cannot read
/// (`crate::implied`).
pub(crate) fn same_texture(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<ParticleEmitter>(entity).map(|emitter| &emitter.texture);
    drawn(entity) == drawn(other)
}

/// The texture an emitter draws, as a scene keeps it ([`crate::sprite::image_written`]). `None` for
/// an entity with no emitter, and for an image the engine neither made nor read from a file.
pub(crate) fn texture_choice(
    world: &World,
    registry: &crate::asset::AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let emitter = world.get_entity(entity).ok()?.get::<ParticleEmitter>()?;
    crate::sprite::image_written(registry, &emitter.texture, &SOFT_DOT)
        .map(|written| written.to_string())
}

/// Has an emitter draw the texture `json` names, as [`texture_choice`] writes one: none, the soft
/// dot; one of the engine's shapes; or a file.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no emitter.
pub(crate) fn choose_texture(
    world: &mut World,
    registry: &mut crate::asset::AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| {
        AbyssError::InvalidChoice(format!("a particle emitter's texture {why}: {json}"))
    };
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
    let handle = if image == crate::asset::NO_ASSET { SOFT_DOT } else { registry.image(image)? };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut emitter =
        found.get_mut::<ParticleEmitter>().ok_or(AbyssError::ComponentNotPresent {
            entity: entity.to_bits(),
            component: component.index() as u32,
        })?;
    if emitter.texture != handle {
        emitter.texture = handle;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::asset::index::{AssetIndex, FileId};
    use crate::world::{AbyssWorld, WorldSetup};

    /// An emitter's texture is one of its choices, as a sprite's image is: none, the soft dot; one of
    /// the engine's shapes; a file found by its identity where it has moved, or by its path; and none
    /// again.
    #[test]
    fn an_emitters_texture_is_one_of_its_choices() {
        let root =
            std::env::temp_dir().join(format!("abyss-particle-texture-{}", std::process::id()));
        std::fs::create_dir_all(root.join("effects")).unwrap();
        std::fs::write(
            root.join("effects").join("spark.png"),
            include_bytes!("../../../../../assets/textures/checker.png"),
        )
        .unwrap();
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
        let spark = FileId([9; 16]);
        let mut index = AssetIndex::default();
        index.insert(spark, "effects/spark.png");
        world.use_asset_index(index);

        let (emitter, ..) = world.component_lookup("ParticleEmitter").unwrap();
        let choices = world.component_choices(emitter).unwrap();
        let texture = choices.iter().find(|choice| choice.path == TEXTURE_CHOICE).unwrap();
        assert!(texture.variants.is_empty());

        let entity = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
        let bits = entity.to_bits();
        let read = |world: &AbyssWorld| {
            let read = world.read_choices(bits, emitter).unwrap();
            read.iter().find(|(path, _)| path == TEXTURE_CHOICE).map(|(_, json)| json.clone())
        };
        let drawn = |world: &AbyssWorld| {
            world.bevy_world().get::<ParticleEmitter>(entity).unwrap().texture.clone()
        };
        assert_eq!(read(&world).as_deref(), Some("null"), "the soft dot");
        assert_eq!(drawn(&world), SOFT_DOT);

        world.write_choice(bits, emitter, TEXTURE_CHOICE, r#"{"shape":"Circle"}"#).unwrap();
        assert_eq!(read(&world).as_deref(), Some(r#"{"shape":"Circle"}"#));

        world
            .write_choice(
                bits,
                emitter,
                TEXTURE_CHOICE,
                &format!(r#"{{"image":"old/spark.png","guid":"{}"}}"#, spark.text()),
            )
            .unwrap();
        let written: serde_json::Value = serde_json::from_str(&read(&world).unwrap()).unwrap();
        assert_eq!(
            written,
            serde_json::json!({ "image": "effects/spark.png", "guid": spark.text() })
        );
        let file = drawn(&world);
        assert_ne!(file, SOFT_DOT);

        let other = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
        world
            .write_choice(
                other.to_bits(),
                emitter,
                TEXTURE_CHOICE,
                r#"{"image":"effects/spark.png"}"#,
            )
            .unwrap();
        assert!(same_texture(world.bevy_world(), entity, other), "one image for one file");

        world.write_choice(bits, emitter, TEXTURE_CHOICE, "null").unwrap();
        assert_eq!(drawn(&world), SOFT_DOT);
        assert!(!same_texture(world.bevy_world(), entity, other));
        assert!(world.write_choice(bits, emitter, TEXTURE_CHOICE, "7").is_err());
        let _ = std::fs::remove_dir_all(root);
    }
}
