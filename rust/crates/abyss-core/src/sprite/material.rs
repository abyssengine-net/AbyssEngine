//! A sprite's material: a material file whose shader draws the sprite, kept as its image is.
//!
//! # Kept beside the sprite
//!
//! Bevy's `Sprite` holds no material, so the engine keeps it in [`SpriteShading`], which every
//! sprite carries, as it carries `super::SpriteSize`. It is a handle, which reflection cannot
//! write out, so a scene keeps it among the component's choices at [`MATERIAL_CHOICE`], in the form
//! a UI element's takes (`crate::ui::material`): `null` for none - the sprite drawn as Bevy draws
//! it - and `{"material":"effects/flash.mat","guid":"..."}` for a file, found by its identity where
//! the asset index knows it. The Inspector shows it under the sprite's image. Only a material
//! running a game's shader draws a sprite, a sprite's ([`crate::shading::sprite`]).
//!
//! # Drawn with it
//!
//! A sprite with a material is drawn with a [`ShadedSprite`] made from the sprite and the material
//! ([`shade`]), in place of the material Bevy makes from the sprite alone. Bevy gives a sprite its
//! own again whenever the sprite changes (bevy_sprite_render 0.20.1, `src/sprite_mesh/mod.rs:166-203`),
//! from a system nothing can be ordered after, so whenever it does so to a sprite drawn with a
//! material, the engine takes it away again in the same flush of commands ([`drop_plain`]), before
//! anything draws. Sprites alike drawn with one material share what they are drawn with, as Bevy's
//! own do, so they are drawn together ([`Shaded`]). A material's values, textures and shader,
//! changed, are copied to every sprite drawn with it ([`follow`]), drawn so the frame after. A
//! sprite whose material is taken away is given a material of Bevy's own again, made as Bevy makes
//! one.
//!
//! A sprite naming a material that is not there yet is drawn as Bevy draws it, until it is.

use std::sync::{Arc, Weak};

use bevy_asset::{AssetEvent, AssetId, Assets, Handle, StrongHandle};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_image::{Image, TextureAtlasLayout};
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_sprite::{Anchor, Sprite};
use bevy_sprite_render::{MeshMaterial2d, SpriteMeshMaterial};

use crate::asset::{AnyMaterial, AssetRegistry};
use crate::shading::ShaderMaterial;
use crate::shading::sprite::{ShadedSprite, SpriteShader};
use crate::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// Where a sprite keeps its material among the choices of its [`SpriteShading`].
pub const MATERIAL_CHOICE: &str = "material";

/// The material a sprite is drawn with, none for Bevy's own drawing of it; see the module docs.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq)]
#[reflect(Component, Default, Debug, PartialEq)]
pub struct SpriteShading {
    /// A material running a sprite's shader, or the default handle for none.
    pub material: Handle<ShaderMaterial>,
}

impl SpriteShading {
    /// The material it names, if it names one.
    fn named(&self) -> Option<&Handle<ShaderMaterial>> {
        (self.material != Handle::default()).then_some(&self.material)
    }
}

/// Gives every sprite a [`SpriteShading`], none at first, in a world with assets. Safe to call
/// more than once.
pub(crate) fn install(app: &mut bevy_app::App) {
    app.register_type::<SpriteShading>();
    // Refused, harmlessly, where it is required already.
    let _ = app.try_register_required_components::<Sprite, SpriteShading>();
}

/// Draws sprites with their materials, in a world that draws; see the module docs.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    if app.is_plugin_added::<bevy_sprite_render::Material2dPlugin<ShadedSprite>>() {
        return;
    }
    app.add_plugins(bevy_sprite_render::Material2dPlugin::<ShadedSprite>::default());
    app.init_resource::<Shaded>();
    app.add_observer(drop_plain);
    app.add_systems(
        bevy_app::PostUpdate,
        (
            // Before the assets' events, as Bevy gives a sprite its own (bevy_sprite_render
            // 0.20.1, `src/sprite_mesh/mod.rs:47-55`), so what is made is seen this frame.
            shade
                .before(bevy_asset::AssetEventSystems)
                .before(bevy_sprite_render::check_entities_needing_specialization::<ShadedSprite>)
                .before(
                    bevy_sprite_render::mark_2d_meshes_as_changed_if_their_materials_changed::<
                        ShadedSprite,
                    >,
                ),
            follow.after(bevy_asset::AssetEventSystems),
        ),
    );
}

/// Whether `component` is [`SpriteShading`].
pub(crate) fn is_sprite_shading(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<SpriteShading>(world, component)
}

/// The material an entity's sprite is drawn with, as a scene keeps it: `null` for none, and a file
/// by its path and identity. `None` for an entity with no [`SpriteShading`], and for a material no
/// file was read for.
pub(crate) fn material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let shading = world.get_entity(entity).ok()?.get::<SpriteShading>()?;
    crate::ui::material::written(registry, &shading.material)
}

/// Has a sprite drawn with the material `json` names, as [`material_choice`] writes one, giving it
/// a [`SpriteShading`] if it carries none: the file read, or found by its identity where it moved.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, [`AbyssError::InvalidMaterial`]
/// for a material running Bevy's own surface, which draws no sprite, what reading the file refuses,
/// and [`AbyssError::EntityNotFound`] for an entity that is gone.
pub(crate) fn choose_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let material = match crate::ui::material::chosen(world, registry, json, "a sprite material")? {
        None => Handle::default(),
        Some((AnyMaterial::Shaded(handle), _)) => handle,
        Some((AnyMaterial::Standard(_), path)) => return Err(drawn_by_surface(&path)),
    };

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    match found.get_mut::<SpriteShading>() {
        Some(mut shading) if shading.material != material => shading.material = material,
        Some(_) => {}
        None => {
            found.insert(SpriteShading { material });
        }
    }
    Ok(())
}

/// Whether two entities' sprites are drawn with the same material, or neither with one: what tells
/// a scene whether a load gives a sprite its material as it is, which reflection cannot read
/// (`crate::implied`).
pub(crate) fn same_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<SpriteShading>(entity).map(|shading| shading.material.id());
    drawn(entity) == drawn(other)
}

/// Why a material running Bevy's own surface draws no sprite.
pub(crate) fn drawn_by_surface(path: &str) -> AbyssError {
    AbyssError::InvalidMaterial(format!(
        "{path} runs Bevy's own surface, which draws meshes: a sprite is drawn by a material running a sprite shader"
    ))
}

/// What a sprite drawn with a material is drawn with, made once for sprites alike and shared, as
/// Bevy shares its own (bevy_sprite_render 0.20.1, `src/sprite_mesh/mod.rs:136-160`): each kept
/// weakly, so one no sprite holds any longer is let go of.
#[derive(Resource, Default)]
pub(crate) struct Shaded {
    /// By the material and the parts of the sprite that hash; each with the sprite and pivot it was
    /// made from, compared whole.
    made: HashMap<Bucket, Vec<(Sprite, bevy_math::Vec2, Weak<StrongHandle>)>>,
}

/// The parts of what a sprite is drawn with that hash, which most sprites differ by.
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
struct Bucket {
    material: AssetId<ShaderMaterial>,
    image: AssetId<Image>,
    slice: Option<usize>,
    flip: (bool, bool),
}

impl Bucket {
    fn of(material: AssetId<ShaderMaterial>, sprite: &Sprite) -> Self {
        Self {
            material,
            image: sprite.image.id(),
            slice: sprite.texture_atlas.as_ref().map(|atlas| atlas.index),
            flip: (sprite.flip_x, sprite.flip_y),
        }
    }
}

impl Shaded {
    /// What a sprite like `sprite`, pivoted at `anchor`, drawn with `material`, is drawn with: one
    /// made already, or `make`'s.
    fn get_or_make(
        &mut self,
        material: AssetId<ShaderMaterial>,
        sprite: &Sprite,
        anchor: bevy_math::Vec2,
        assets: &mut Assets<ShadedSprite>,
        make: impl FnOnce() -> ShadedSprite,
    ) -> Handle<ShadedSprite> {
        let bucket = self.made.entry(Bucket::of(material, sprite)).or_default();
        let found = bucket.iter().position(|(made, at, _)| made == sprite && *at == anchor);
        if let Some(strong) = found.and_then(|at| bucket[at].2.upgrade()) {
            return Handle::Strong(strong);
        }

        let handle = assets.add(make());
        let Handle::Strong(strong) = &handle else {
            unreachable!("`Assets::add` gives a strong handle");
        };
        let weak = Arc::downgrade(strong);
        match found {
            Some(at) => bucket[at].2 = weak,
            None => bucket.push((sprite.clone(), anchor, weak)),
        }
        handle
    }

    /// Everything still held that sprites drawn with `material` are drawn with.
    fn of(&self, material: AssetId<ShaderMaterial>) -> impl Iterator<Item = Handle<ShadedSprite>> {
        self.made
            .iter()
            .filter(move |(bucket, _)| bucket.material == material)
            .flat_map(|(_, made)| made.iter())
            .filter_map(|(_, _, weak)| weak.upgrade().map(Handle::Strong))
    }

    /// Lets go of what no sprite holds any longer.
    fn forget_unused(&mut self) {
        self.made.retain(|_, made| {
            made.retain(|(_, _, weak)| weak.strong_count() > 0);
            !made.is_empty()
        });
    }
}

/// A material of Bevy's own made from `sprite`, as Bevy makes one (bevy_sprite_render 0.20.1,
/// `src/sprite_mesh/mod.rs:205-222`, which is private).
pub(crate) fn plain(
    layouts: &Assets<TextureAtlasLayout>,
    sprite: &Sprite,
    anchor: &Anchor,
) -> SpriteMeshMaterial {
    let mut material = SpriteMeshMaterial::from_sprite(sprite.clone());
    material.anchor = anchor.0;
    if let Some(atlas) = &sprite.texture_atlas
        && let Some(layout) = layouts.get(atlas.layout.id())
    {
        material.texture_atlas_layout = Some(layout.clone());
        material.texture_atlas_index = atlas.index;
    }
    material
}

/// The sprites whose image, pivot or material changed, with whether each is drawn with a material
/// now.
type Restyled<'w, 's> = Query<
    'w,
    's,
    (
        Entity,
        &'static Sprite,
        &'static Anchor,
        &'static SpriteShading,
        Has<MeshMaterial2d<ShadedSprite>>,
    ),
    Or<(Changed<Sprite>, Changed<Anchor>, Changed<SpriteShading>)>,
>;

/// Gives each sprite whose image, pivot or material changed what it is drawn with: with its
/// material, in place of Bevy's own, once the material is there; and Bevy's own again where its
/// material was taken away. See the module docs.
#[allow(clippy::too_many_arguments)]
pub(crate) fn shade(
    mut commands: Commands,
    changed: Restyled,
    unshaded: Query<(Entity, &Sprite, &Anchor), With<MeshMaterial2d<ShadedSprite>>>,
    mut removed: RemovedComponents<SpriteShading>,
    layouts: Res<Assets<TextureAtlasLayout>>,
    materials: Res<Assets<ShaderMaterial>>,
    mut shaded: ResMut<Assets<ShadedSprite>>,
    mut plains: ResMut<Assets<SpriteMeshMaterial>>,
    mut made: ResMut<Shaded>,
) {
    made.forget_unused();

    for (entity, sprite, anchor, shading, drawn) in &changed {
        let Some((id, material)) = shading
            .named()
            .and_then(|named| materials.get(named).map(|material| (named.id(), material)))
        else {
            if drawn {
                unshade(&mut commands, &mut plains, &layouts, entity, sprite, anchor);
            }
            continue;
        };

        let handle = made.get_or_make(id, sprite, anchor.0, &mut shaded, || ShadedSprite {
            base: plain(&layouts, sprite, anchor),
            extension: SpriteShader::of(material),
        });
        commands
            .entity(entity)
            .remove::<MeshMaterial2d<SpriteMeshMaterial>>()
            .insert_if_neq(MeshMaterial2d(handle));
    }

    for entity in removed.read() {
        if let Ok((entity, sprite, anchor)) = unshaded.get(entity) {
            unshade(&mut commands, &mut plains, &layouts, entity, sprite, anchor);
        }
    }
}

/// Draws a sprite as Bevy does again, with a material of Bevy's own made from it, in place of the
/// one its material file made.
fn unshade(
    commands: &mut Commands,
    plains: &mut Assets<SpriteMeshMaterial>,
    layouts: &Assets<TextureAtlasLayout>,
    entity: Entity,
    sprite: &Sprite,
    anchor: &Anchor,
) {
    let own = plains.add(plain(layouts, sprite, anchor));
    commands.entity(entity).remove::<MeshMaterial2d<ShadedSprite>>().insert(MeshMaterial2d(own));
}

/// Takes the material Bevy gives a sprite away from one drawn with a material of its own; see the
/// module docs.
fn drop_plain(
    given: On<Insert<MeshMaterial2d<SpriteMeshMaterial>>>,
    shaded: Query<(), With<MeshMaterial2d<ShadedSprite>>>,
    mut commands: Commands,
) {
    if shaded.contains(given.entity) {
        commands.entity(given.entity).remove::<MeshMaterial2d<SpriteMeshMaterial>>();
    }
}

/// Copies each material changed to everything sprites drawn with it are drawn with, and has a
/// sprite waiting for its material, now there, drawn with it.
fn follow(
    mut events: MessageReader<AssetEvent<ShaderMaterial>>,
    materials: Res<Assets<ShaderMaterial>>,
    made: Res<Shaded>,
    mut shaded: ResMut<Assets<ShadedSprite>>,
    mut waiting: Query<&mut SpriteShading, (With<Sprite>, Without<MeshMaterial2d<ShadedSprite>>)>,
) {
    let mut changed = Vec::new();
    for event in events.read() {
        match event {
            AssetEvent::Added { id }
            | AssetEvent::Modified { id }
            | AssetEvent::LoadedWithDependencies { id } => {
                if !changed.contains(id) {
                    changed.push(*id);
                }
            }
            AssetEvent::Removed { .. } | AssetEvent::Unused { .. } => {}
        }
    }

    for id in changed {
        let Some(material) = materials.get(id) else {
            continue;
        };
        let extension = SpriteShader::of(material);
        for handle in made.of(id) {
            if let Some(mut drawn) = shaded.get_mut(&handle) {
                drawn.extension = extension.clone();
            }
        }

        for mut shading in &mut waiting {
            if shading.named().is_some_and(|named| named.id() == id) {
                shading.set_changed();
            }
        }
    }
}
