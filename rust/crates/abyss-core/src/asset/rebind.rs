//! What is drawn with an image or a material moved onto its replacement.

use super::*;

/// Marks every material of type `M` whose standard material (`base` of it) has a texture `uses`
/// names changed.
fn touch_standard<M: bevy_asset::Asset>(
    world: &mut World,
    uses: &impl Fn(Option<&Handle<Image>>) -> bool,
    base: fn(&M) -> &StandardMaterial,
) {
    let Some(mut materials) = world.get_resource_mut::<Assets<M>>() else {
        return;
    };
    let using: Vec<_> = materials
        .iter()
        .filter(|(_, material)| {
            let material = base(material);
            [
                &material.base_color_texture,
                &material.emissive_texture,
                &material.metallic_roughness_texture,
                &material.normal_map_texture,
                &material.occlusion_texture,
            ]
            .into_iter()
            .any(|texture| uses(texture.as_ref()))
        })
        .map(|(id, _)| id)
        .collect();

    for id in using {
        if let Some(mut touched) = materials.get_mut(id) {
            // Written through, which is what marks it: only a mutable borrow says it changed.
            let _: &mut M = &mut touched;
        }
    }
}

/// Marks every material drawn with `image` changed, so each is bound again to the texture the
/// image is now; see [`AssetRegistry::use_imported`]. A sliced or tiled sprite is drawn with a
/// material of Bevy's own made from it (bevy_sprite_render 0.20.1,
/// `src/sprite_mesh/sprite_mesh_material.rs`), and a 2D mesh with a color material, each holding
/// the texture it was bound to as the 3D ones do.
pub(crate) fn rebind_users(world: &mut World, image: bevy_asset::AssetId<Image>) {
    let uses = |texture: Option<&Handle<Image>>| texture.is_some_and(|held| held.id() == image);

    if let Some(mut materials) =
        world.get_resource_mut::<Assets<bevy_sprite_render::SpriteMeshMaterial>>()
    {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| material.image.id() == image)
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut bevy_sprite_render::SpriteMeshMaterial = &mut touched;
            }
        }
    }

    // And a sprite drawn with a material file, by its image or the material's textures.
    if let Some(mut materials) =
        world.get_resource_mut::<Assets<crate::shading::sprite::ShadedSprite>>()
    {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| {
                material.base.image.id() == image || material.extension.uses(image)
            })
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut crate::shading::sprite::ShadedSprite = &mut touched;
            }
        }
    }

    if let Some(mut materials) =
        world.get_resource_mut::<Assets<bevy_sprite_render::ColorMaterial>>()
    {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| uses(material.texture.as_ref()))
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut bevy_sprite_render::ColorMaterial = &mut touched;
            }
        }
    }

    // A game's surfaces, and what the engine draws with Bevy's own: the interface painted into the
    // scene shows a game's images too.
    touch_standard::<SurfaceMaterial>(world, &uses, |material| &material.base);
    touch_standard::<StandardMaterial>(world, &uses, |material| material);

    if let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() {
        let using: Vec<_> = materials
            .iter()
            .filter(|(_, material)| {
                (0..crate::shading::TEXTURES).any(|slot| uses(material.texture(slot)))
            })
            .map(|(id, _)| id)
            .collect();

        for id in using {
            if let Some(mut touched) = materials.get_mut(id) {
                let _: &mut ShaderMaterial = &mut touched;
            }
        }
    }
}

/// Draws everything drawn with one material with another, switched off or not: a UI element and a
/// sprite too, which a material running Bevy's own surface draws nothing of.
pub(super) fn repoint(world: &mut World, from: &AnyMaterial, to: &AnyMaterial) {
    repoint_from(world, ReplacedMaterial::of(from), to);
}

/// [`repoint`], by the old material's asset.
pub(super) fn repoint_from(world: &mut World, from: ReplacedMaterial, to: &AnyMaterial) {
    if let ReplacedMaterial::Shaded(was) = from {
        use crate::sprite::material::SpriteShading;

        // A UI element's, the interface's, which a game built without it has none of.
        #[cfg(feature = "ui")]
        let elements: Vec<bevy_ecs::entity::Entity> = world
            .iter_entities()
            .filter(|entity| {
                entity
                    .get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
                    .is_some_and(|material| material.0.id() == was)
            })
            .map(|entity| entity.id())
            .collect();
        let sprites: Vec<bevy_ecs::entity::Entity> = world
            .iter_entities()
            .filter(|entity| {
                entity.get::<SpriteShading>().is_some_and(|shading| shading.material.id() == was)
            })
            .map(|entity| entity.id())
            .collect();
        let now = match to {
            AnyMaterial::Shaded(now) => now.clone(),
            AnyMaterial::Standard(_) => Handle::default(),
        };
        #[cfg(feature = "ui")]
        for element in elements {
            if let Some(mut node) =
                world.get_mut::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>(element)
            {
                node.0 = now.clone();
            }
        }
        for sprite in sprites {
            if let Some(mut shading) = world.get_mut::<SpriteShading>(sprite) {
                shading.material = now.clone();
            }
        }
    }

    let drawn: Vec<bevy_ecs::entity::Entity> = world
        .iter_entities()
        .filter(|entity| match from {
            ReplacedMaterial::Standard(was) => entity
                .get::<bevy_pbr::MeshMaterial3d<SurfaceMaterial>>()
                .is_some_and(|material| material.0.id() == was),
            ReplacedMaterial::Shaded(was) => entity
                .get::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>()
                .is_some_and(|material| material.0.id() == was),
        })
        .map(|entity| entity.id())
        .collect();

    for entity in drawn {
        if let Ok(mut entity) = world.get_entity_mut(entity) {
            give(&mut entity, to.clone());
        }
    }
}
