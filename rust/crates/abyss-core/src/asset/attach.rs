//! Meshes and materials put on entities.

use super::*;

/// Gives `entity` a mesh and a material, by the ids the caller holds.
///
/// # Why this is not an ordinary component insert
///
/// The components being inserted carry handles, so they cannot be built from bytes the caller
/// supplied - the engine has to resolve the ids and construct them itself. That is the whole
/// reason there is a command kind for this rather than the generic add-components one.
///
/// Inserting `Mesh3d` brings `Transform` and `GlobalTransform` with it through Bevy's required
/// components, so an entity that had neither is still positioned and still propagated.
pub fn attach_mesh(
    world: &mut World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
    mesh: u64,
    material: u64,
) -> AbyssResult<bool> {
    attach_meshes(world, registry, &[entity], &[mesh], &[material]).map(|given| given == 1)
}

/// Gives each of `entities` the mesh and material at its position in `meshes` and
/// `materials`, as [`attach_mesh`] gives one, and returns how many were alive to receive them.
///
/// Entities sharing one mesh and material get them in one insert, which Bevy does as one move
/// per table, not per entity (`World::insert_batch`, bevy_ecs 0.20.1,
/// `src/world/mod.rs:2672-2675`, "faster than doing equivalent operations one-by-one"). An
/// entity named twice gets its last assignment.
///
/// Every mesh and material is looked up before anything is given, so an id that names nothing
/// is an error and nothing changes: the caller chose the id, whereas an entity that has died
/// is skipped, as every command skips one.
///
/// Rendering needs the entity's visibility component, which nothing else in the engine
/// inserts; without it the mesh is in the world, correctly placed, and never drawn. A
/// visibility the entity already has is its own (a scene that saved it hidden set it before
/// the mesh came) and is kept.
///
/// A material of [`NO_ASSET`] keeps the entity's material, or none, so only the mesh changes,
/// as the Inspector's Mesh slot does. A mesh of [`NO_ASSET`] gives it a `Mesh3d` holding no
/// mesh, as one added from Add Component holds, which is what an undo restores.
pub fn attach_meshes(
    world: &mut World,
    registry: &AssetRegistry,
    entities: &[bevy_ecs::entity::Entity],
    meshes: &[u64],
    materials: &[u64],
) -> AbyssResult<u32> {
    let mut found: HashMap<(u64, u64), (Handle<Mesh>, AnyMaterial)> = HashMap::default();
    let mut lone_meshes: HashMap<u64, Handle<Mesh>> = HashMap::default();
    let mut lone_materials: HashMap<u64, AnyMaterial> = HashMap::default();
    for (&mesh, &material) in meshes.iter().zip(materials).take(entities.len()) {
        if mesh == NO_ASSET || material == NO_ASSET {
            if mesh != NO_ASSET && !lone_meshes.contains_key(&mesh) {
                lone_meshes.insert(mesh, registry.mesh(mesh)?);
            }
            if material != NO_ASSET && !lone_materials.contains_key(&material) {
                lone_materials.insert(material, registry.any_material(material)?);
            }
        } else if !found.contains_key(&(mesh, material)) {
            found
                .insert((mesh, material), (registry.mesh(mesh)?, registry.any_material(material)?));
        }
    }

    // What each entity is given last, in the order it was first named.
    let mut last: HashMap<bevy_ecs::entity::Entity, usize> = HashMap::default();
    for (at, &entity) in entities.iter().enumerate() {
        last.insert(entity, at);
    }

    // Grouped by what they are given and whether they are seen already, in the order first met.
    let mut groups: Vec<((u64, u64), bool, Vec<bevy_ecs::entity::Entity>)> = Vec::new();
    let mut lone: Vec<(bevy_ecs::entity::Entity, (u64, u64))> = Vec::new();
    let mut given: u32 = 0;

    for (at, &entity) in entities.iter().enumerate() {
        if last.get(&entity) != Some(&at) {
            continue;
        }

        let Ok(mut held) = world.get_entity_mut(entity) else {
            // The same rule every non-spawn command follows: the caller did not choose when this
            // entity died, and another system may legitimately have removed it earlier in the
            // frame.
            continue;
        };

        let pair = (meshes[at], materials[at]);
        if pair.0 == NO_ASSET || pair.1 == NO_ASSET {
            lone.push((entity, pair));
            given += 1;
            continue;
        }

        // A material of the other type would be drawn too.
        match found[&pair].1 {
            AnyMaterial::Standard(_) => {
                if held.contains::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>() {
                    held.remove::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>();
                }
            }
            AnyMaterial::Shaded(_) => {
                if held.contains::<bevy_pbr::MeshMaterial3d<StandardMaterial>>() {
                    held.remove::<bevy_pbr::MeshMaterial3d<StandardMaterial>>();
                }
            }
        }

        let seen = held.contains::<bevy_camera::visibility::Visibility>();
        match groups.iter_mut().find(|group| group.0 == pair && group.1 == seen) {
            Some(group) => group.2.push(entity),
            None => groups.push((pair, seen, vec![entity])),
        }

        given += 1;
    }

    // Each skinned mesh's entities marked for their animator to bind; see `clips`.
    let skinned: Vec<(bevy_ecs::entity::Entity, u64)> = groups
        .iter()
        .flat_map(|(pair, _, members)| members.iter().map(move |&entity| (entity, pair.0)))
        .chain(
            lone.iter()
                .filter(|(_, pair)| pair.0 != NO_ASSET)
                .map(|&(entity, pair)| (entity, pair.0)),
        )
        .collect();

    // A mesh or a material of none, one entity at a time: the other kept, or the mesh emptied.
    for (entity, (mesh, material)) in lone {
        let Ok(mut held) = world.get_entity_mut(entity) else {
            continue;
        };
        if let Some(material) = lone_materials.get(&material) {
            give(&mut held, material.clone());
        }
        let mesh = bevy_mesh::Mesh3d(lone_meshes.get(&mesh).cloned().unwrap_or_default());
        if held.contains::<bevy_camera::visibility::Visibility>() {
            held.insert(mesh);
        } else {
            held.insert((mesh, bevy_camera::visibility::Visibility::default()));
        }
    }

    for (pair, seen, members) in groups {
        let (mesh, material) = &found[&pair];
        match material {
            AnyMaterial::Standard(material) => put(world, members, mesh, material, seen),
            AnyMaterial::Shaded(material) => put(world, members, mesh, material, seen),
        }
    }

    registry.skin_entities(world, &skinned);
    Ok(given)
}

/// Gives every one of `members` a mesh and a material in one insert, and a visibility where it has
/// none.
pub(super) fn put<M: bevy_pbr::Material>(
    world: &mut World,
    members: Vec<bevy_ecs::entity::Entity>,
    mesh: &Handle<Mesh>,
    material: &Handle<M>,
    seen: bool,
) {
    if seen {
        world.insert_batch(members.into_iter().map(|entity| {
            (entity, (bevy_pbr::MeshMaterial3d(material.clone()), bevy_mesh::Mesh3d(mesh.clone())))
        }));
    } else {
        world.insert_batch(members.into_iter().map(|entity| {
            (
                entity,
                (
                    bevy_pbr::MeshMaterial3d(material.clone()),
                    bevy_mesh::Mesh3d(mesh.clone()),
                    bevy_camera::visibility::Visibility::default(),
                ),
            )
        }));
    }
}

/// Gives `entity` a material, by the id the caller holds, leaving its mesh as it is.
///
/// What a copy is for: one entity of many drawn with a surface gets one of its own, and keeps the
/// geometry it had. Same rules as [`attach_mesh`] - an entity that has died is skipped, and an id
/// that names no material is an error.
///
/// A UI element is drawn with a material by its `MaterialNode`, and a sprite by its
/// [`crate::sprite::material::SpriteShading`], each only by one running a game's shader: one
/// running Bevy's own surface is refused. A UI element's material draws its box, or, where its
/// shader draws text, its letters (`crate::ui::text_material`). A material whose shader draws
/// another kind of thing is given all the same, and said in the log: it draws magenta (see
/// [`crate::shading`]), or, a text shader on an element with no text, nothing.
pub fn attach_material(
    world: &mut World,
    registry: &AssetRegistry,
    entity: bevy_ecs::entity::Entity,
    material: u64,
) -> AbyssResult<bool> {
    use crate::shading::ShaderKind;

    let id = material;
    let material = registry.any_material(id)?;
    let Ok(found) = world.get_entity(entity) else {
        return Ok(false);
    };
    #[cfg(feature = "ui")]
    let (element, text) =
        (found.contains::<bevy_ui::Node>(), found.contains::<bevy_ui::widget::Text>());
    // A UI element is the interface's, which a game built without it has none of.
    #[cfg(not(feature = "ui"))]
    let (element, text) = (false, false);
    let drawn = if element {
        ShaderKind::Ui
    } else if found.contains::<bevy_sprite::Sprite>() {
        ShaderKind::Sprite
    } else {
        ShaderKind::Mesh
    };
    let named = |registry: &AssetRegistry| {
        registry
            .asset_path(id)
            .ok()
            .filter(|path| !path.is_empty())
            .map_or_else(|| "a material the game made".to_owned(), |path| path.to_owned())
    };
    if let AnyMaterial::Shaded(handle) = &material
        && let Some(kind) = world
            .get_resource::<Assets<ShaderMaterial>>()
            .and_then(|materials| materials.get(handle))
            .map(|material| material.kind)
        && kind != drawn
        && !(element && text && kind == ShaderKind::Text)
    {
        let what = found
            .get::<bevy_ecs::name::Name>()
            .map_or_else(|| format!("the entity {entity}"), |name| format!("'{}'", name.as_str()));
        let said = if element && kind == ShaderKind::Text {
            format!(
                "{} runs a text shader, which draws a text's letters, and {what} has no text",
                named(registry)
            )
        } else {
            format!(
                "{} runs {}, so {what} draws it magenta: {} is drawn by a material running {}",
                named(registry),
                shader_said(kind),
                drawer_said(drawn),
                shader_said(drawn),
            )
        };
        crate::log::write(crate::log::Severity::Warning, "material", &said);
    }

    let mut entity = world.get_entity_mut(entity).expect("found above");
    match drawn {
        #[cfg(feature = "ui")]
        ShaderKind::Ui => {
            let AnyMaterial::Shaded(handle) = material else {
                return Err(crate::ui::material::drawn_by_surface(&named(registry)));
            };
            entity.remove::<(
                bevy_pbr::MeshMaterial3d<StandardMaterial>,
                bevy_pbr::MeshMaterial3d<ShaderMaterial>,
            )>();
            entity.insert(bevy_ui_render::ui_material::MaterialNode(handle));
        }
        #[cfg(not(feature = "ui"))]
        ShaderKind::Ui => {
            return Err(crate::AbyssError::LeftOutOfBuild("a UI element's material", "ui"));
        }
        ShaderKind::Sprite => {
            let AnyMaterial::Shaded(handle) = material else {
                return Err(crate::sprite::material::drawn_by_surface(&named(registry)));
            };
            entity.insert(crate::sprite::material::SpriteShading { material: handle });
        }
        // What draws is told apart by what the entity is, never by the material.
        ShaderKind::Text => unreachable!("an entity is drawn as a mesh, an element or a sprite"),
        ShaderKind::Mesh => give(&mut entity, material),
    }
    Ok(true)
}

/// What draws with a shader of `kind`, said in the log: `a mesh`, `a UI element`, `a sprite`, `a UI
/// text`.
fn drawer_said(kind: crate::shading::ShaderKind) -> &'static str {
    match kind {
        crate::shading::ShaderKind::Mesh => "a mesh",
        crate::shading::ShaderKind::Ui => "a UI element",
        crate::shading::ShaderKind::Sprite => "a sprite",
        crate::shading::ShaderKind::Text => "a UI text",
    }
}

/// A shader of `kind`, said in the log: `a mesh's shader`, `a UI shader`, `a sprite shader`, `a
/// text shader`.
fn shader_said(kind: crate::shading::ShaderKind) -> &'static str {
    match kind {
        crate::shading::ShaderKind::Mesh => "a mesh's shader",
        crate::shading::ShaderKind::Ui => "a UI shader",
        crate::shading::ShaderKind::Sprite => "a sprite shader",
        crate::shading::ShaderKind::Text => "a text shader",
    }
}
