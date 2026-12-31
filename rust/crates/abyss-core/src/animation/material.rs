//! A clip's curves that key a value of the material an object is drawn with.
//!
//! # Named as game code names it
//!
//! `Material.speed`: the value's name after [`MATERIAL`], as the shader's struct names it, or as
//! C#'s `Shaders.Standard` keys name one of Bevy's own surface ([`StandardValue::name`]); and a value
//! of several numbers by its part after another dot, `Material.color.r`: `r`, `g`, `b` and `a`, or
//! `x`, `y`, `z` and `w`, its first to its fourth. A number is written as the material holds it,
//! and a color's red, green and blue in sRGB, as a component's color is keyed and game code says
//! one; the material holds them linear ([`crate::material_values`]). A matrix is not keyed, and a
//! value the material has none of, or an object drawn with no material, is left alone.
//!
//! Whatever draws the object: a mesh, with Bevy's own surface or a game's shader, a sprite
//! ([`crate::sprite::material`]) or a UI element ([`crate::ui::material`]).
//!
//! # The object's own copy
//!
//! A material is shared by everything drawn with it, and a clip is keyed on one object: a door's
//! glow is that door's. So the first time a clip writes a value of the material an object is drawn
//! with, the object is given a copy of it, which only it is drawn with ([`ClipMaterials`]), and the
//! clip writes into that. The object keeps it, as a copy game code gives it does; given another
//! material since, by game code or a scene, it is given a copy of that one as a clip next writes
//! it.
//!
//! A clip writes in Bevy's frame, where the asset registry is not at hand, so the copy is given an
//! id as the next frame begins, before any game code runs ([`take_in`]): game code asking what the
//! object is drawn with is given the copy. The world lets go of it at once, so it goes with the
//! object (`crate::asset::held`).
//!
//! # What it goes back to
//!
//! As Bevy's values do ([`super::values`]): what was there as a clip first wrote it, or what
//! something else - a tween, game code - wrote since, put back once no clip writes it, unless
//! something else wrote it after the clip did. A tween writes after the clips, so it wins while it
//! runs (`crate::tween`).

use bevy_asset::{Assets, Handle, UntypedAssetId};
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_ecs::world::World;
use bevy_pbr::MeshMaterial3d;
use bevy_platform::collections::{HashMap, HashSet};

use crate::asset::AssetRegistry;
use crate::material_values::{MaterialValue, StandardValue};
use crate::shading::ShaderMaterial;
use crate::surface::SurfaceMaterial;

/// What a curve's field starts with where it keys a value of the material its object is drawn
/// with: `Material.speed`.
pub const MATERIAL: &str = "Material";

/// The most numbers a value keyed has: a vector's or a color's four. A matrix has sixteen.
const MOST_PARTS: usize = 4;

/// The value a curve's field names in a material, and which of its numbers: `color` and its second
/// for `Material.color.g`, `speed` and none for `Material.speed`; none for a field of anything else.
#[must_use]
pub fn split(field: &str) -> Option<(&str, Option<usize>)> {
    let rest = field.strip_prefix(MATERIAL)?.strip_prefix('.')?;
    match rest.split_once('.') {
        None => (!rest.is_empty()).then_some((rest, None)),
        Some((name, part)) if !name.is_empty() => Some((name, Some(part_of(part)?))),
        Some(_) => None,
    }
}

/// Which of a value's numbers a part's name is: `r` or `x` the first, to `a` or `w` the fourth.
fn part_of(name: &str) -> Option<usize> {
    match name {
        "r" | "x" => Some(0),
        "g" | "y" => Some(1),
        "b" | "z" => Some(2),
        "a" | "w" => Some(3),
        _ => None,
    }
}

/// The material an object is drawn with, by what draws it: which says where a copy of it is put.
#[derive(Debug, Clone, PartialEq, Eq)]
pub(crate) enum Drawn {
    /// A mesh's, of Bevy's own surface.
    Standard(Handle<SurfaceMaterial>),
    /// A mesh's, running a game's shader.
    Mesh(Handle<ShaderMaterial>),
    /// A sprite's.
    Sprite(Handle<ShaderMaterial>),
    /// A UI element's.
    #[cfg(feature = "ui")]
    Element(Handle<ShaderMaterial>),
}

impl Drawn {
    /// The material's asset.
    fn id(&self) -> UntypedAssetId {
        match self {
            Self::Standard(material) => material.id().untyped(),
            Self::Mesh(material) | Self::Sprite(material) => material.id().untyped(),
            #[cfg(feature = "ui")]
            Self::Element(material) => material.id().untyped(),
        }
    }

    /// The material running a game's shader, where it is one.
    fn shaded(&self) -> Option<&Handle<ShaderMaterial>> {
        match self {
            Self::Standard(_) => None,
            Self::Mesh(material) | Self::Sprite(material) => Some(material),
            #[cfg(feature = "ui")]
            Self::Element(material) => Some(material),
        }
    }

    /// The same, drawing `material` in its place.
    fn with(&self, material: Handle<ShaderMaterial>) -> Self {
        match self {
            Self::Standard(_) | Self::Mesh(_) => Self::Mesh(material),
            Self::Sprite(_) => Self::Sprite(material),
            #[cfg(feature = "ui")]
            Self::Element(_) => Self::Element(material),
        }
    }

    /// Its value `name`: one of Bevy's own surface's, or one its shader takes; none where it has no
    /// value of that name, or one that is a matrix.
    pub(crate) fn value(&self, world: &World, name: &str) -> Option<MaterialValue> {
        let value = match self {
            Self::Standard(material) => MaterialValue::Standard {
                material: material.id(),
                value: StandardValue::named(name)?,
            },
            _ => {
                let material = self.shaded()?;
                let running = world.get_resource::<Assets<ShaderMaterial>>()?.get(material)?;
                let param = running.params.iter().find(|param| param.name == name)?.clone();
                MaterialValue::Shaded { material: material.id(), param }
            }
        };
        (value.count() <= MOST_PARTS).then_some(value)
    }
}

/// The material `entity` is drawn with, as the registry finds it (`crate::asset::material_of`):
/// a mesh's, a UI element's or a sprite's.
pub(crate) fn drawn(world: &World, entity: Entity) -> Option<Drawn> {
    let found = world.get_entity(entity).ok()?;
    if let Some(material) = found.get::<MeshMaterial3d<SurfaceMaterial>>() {
        return Some(Drawn::Standard(material.0.clone()));
    }
    #[cfg(feature = "ui")]
    if let Some(material) = found.get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
    {
        return Some(Drawn::Element(material.0.clone()));
    }
    if let Some(shading) = found.get::<crate::sprite::material::SpriteShading>()
        && shading.material != Handle::default()
    {
        return Some(Drawn::Sprite(shading.material.clone()));
    }
    found.get::<MeshMaterial3d<ShaderMaterial>>().map(|material| Drawn::Mesh(material.0.clone()))
}

/// A copy of the material `drawn` is, drawn as it is; none once the material is gone.
pub(crate) fn copy(world: &mut World, drawn: &Drawn) -> Option<Drawn> {
    if let Drawn::Standard(material) = drawn {
        let mut materials = world.get_resource_mut::<Assets<SurfaceMaterial>>()?;
        let copy = materials.get(material)?.clone();
        return Some(Drawn::Standard(materials.add(copy)));
    }
    let material = drawn.shaded()?;
    let mut materials = world.get_resource_mut::<Assets<ShaderMaterial>>()?;
    let copy = materials.get(material)?.clone();
    Some(drawn.with(materials.add(copy)))
}

/// Makes the copy `copy` what the material `of` is now, as a pose does each frame; false where
/// either is gone, or they are not of one kind.
#[cfg_attr(not(feature = "editor"), allow(dead_code, reason = "only the editor poses a clip"))]
pub(crate) fn refresh(world: &mut World, of: &Drawn, copy: &Drawn) -> bool {
    if let (Drawn::Standard(of), Drawn::Standard(copy)) = (of, copy) {
        let Some(mut materials) = world.get_resource_mut::<Assets<SurfaceMaterial>>() else {
            return false;
        };
        let Some(now) = materials.get(of).cloned() else {
            return false;
        };
        return materials.get_mut(copy).map(|mut held| *held = now).is_some();
    }
    let (Some(of), Some(copy)) = (of.shaded(), copy.shaded()) else {
        return false;
    };
    let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() else {
        return false;
    };
    let Some(now) = materials.get(of).cloned() else {
        return false;
    };
    materials.get_mut(copy).map(|mut held| *held = now).is_some()
}

/// Draws `entity` with `drawn`, in place of the material it is drawn with by the same means.
pub(crate) fn put(world: &mut World, entity: Entity, drawn: &Drawn) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };
    match drawn {
        Drawn::Standard(material) => {
            if let Some(mut held) = found.get_mut::<MeshMaterial3d<SurfaceMaterial>>() {
                held.0 = material.clone();
            }
        }
        Drawn::Mesh(material) => {
            if let Some(mut held) = found.get_mut::<MeshMaterial3d<ShaderMaterial>>() {
                held.0 = material.clone();
            }
        }
        Drawn::Sprite(material) => {
            if let Some(mut held) = found.get_mut::<crate::sprite::material::SpriteShading>() {
                held.material = material.clone();
            }
        }
        #[cfg(feature = "ui")]
        Drawn::Element(material) => {
            if let Some(mut held) =
                found.get_mut::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>()
            {
                held.0 = material.clone();
            }
        }
    }
}

/// The numbers `value` holds with `number` the one at `part`: its only one where `part` is none.
/// None where the value has no such part, or is more than one number and no part is said.
pub(crate) fn with_part(
    value: &MaterialValue,
    mut numbers: Vec<f32>,
    part: Option<usize>,
    number: f32,
) -> Option<Vec<f32>> {
    let at = match part {
        None if value.count() == 1 => 0,
        Some(at) if at < value.count() => at,
        _ => return None,
    };
    *numbers.get_mut(at)? = number;
    Some(numbers)
}

/// What a curve keying `field` would start from on `entity`: the number of its material's value
/// there. None where it is drawn with no material, or one with no such value or part.
pub(crate) fn shown(world: &World, entity: Entity, field: &str) -> Option<f32> {
    let (name, part) = split(field)?;
    let value = drawn(world, entity)?.value(world, name)?;
    let numbers = value.read(world)?;
    let number = match part {
        None if value.count() == 1 => numbers.first().copied(),
        Some(at) if at < value.count() => numbers.get(at).copied(),
        _ => None,
    }?;
    Some(if keyed_srgb(&value, part) {
        crate::material_values::linear_to_srgb(number)
    } else {
        number
    })
}

/// Whether the number at `part` of `value` is keyed in sRGB: a color's red, green or blue.
fn keyed_srgb(value: &MaterialValue, part: Option<usize>) -> bool {
    value.is_color() && part.is_some_and(|at| at < 3)
}

/// The objects clips gave a material of their own, the copies made since the registry last took
/// them in, and what clips wrote into materials' values. See the module's notes.
#[derive(Resource, Default)]
pub(crate) struct ClipMaterials {
    /// The copy each object was given, by the object: the material's asset alone, so the copy goes
    /// with the object.
    own: HashMap<Entity, UntypedAssetId>,
    /// Each copy made since [`take_in`], and the material it is a copy of.
    made: Vec<(Drawn, Drawn)>,
    /// What clips wrote into a value, and what is underneath it, by the object and the value.
    held: HashMap<(Entity, String), Kept>,
}

/// A value a clip wrote: which, the numbers it wrote, and what is underneath them.
struct Kept {
    value: MaterialValue,
    written: Vec<f32>,
    under: Vec<f32>,
}

impl ClipMaterials {
    /// Whether no clip holds a value: nothing to put back.
    pub(crate) fn is_idle(&self) -> bool {
        self.held.is_empty()
    }

    /// Writes `number` into the part `part` of the value `name` of `target`'s material, giving it
    /// its own copy first where it has none, and notes what is underneath it as the frame's first
    /// curve to write the value finds it; `wrote` is the frame's values written so far.
    pub(crate) fn write(
        &mut self,
        world: &mut World,
        wrote: &mut HashSet<(Entity, String)>,
        target: Entity,
        name: &str,
        part: Option<usize>,
        number: f32,
    ) {
        let Some(mut drawn) = drawn(world, target) else {
            return;
        };
        // Copied only for a value it has, so a curve naming none leaves the material shared.
        if drawn.value(world, name).is_none() {
            return;
        }
        if self.own.get(&target) != Some(&drawn.id()) {
            let Some(copy) = copy(world, &drawn) else {
                return;
            };
            put(world, target, &copy);
            self.own.insert(target, copy.id());
            self.made.push((copy.clone(), drawn));
            drawn = copy;
        }

        let Some(value) = drawn.value(world, name) else {
            return;
        };
        let Some(current) = value.read(world) else {
            return;
        };
        let key = (target, name.to_owned());
        if wrote.insert(key.clone()) {
            match self.held.get_mut(&key) {
                Some(kept) if kept.value == value => {
                    if kept.written != current {
                        kept.under.clone_from(&current);
                    }
                }
                _ => {
                    self.held.insert(
                        key.clone(),
                        Kept {
                            value: value.clone(),
                            written: current.clone(),
                            under: current.clone(),
                        },
                    );
                }
            }
        }

        let number = if keyed_srgb(&value, part) {
            crate::material_values::srgb_to_linear(number)
        } else {
            number
        };
        let Some(now) = with_part(&value, current.clone(), part, number) else {
            return;
        };
        if now != current {
            value.write(world, &now);
        }
        if let Some(kept) = self.held.get_mut(&key) {
            kept.written = value.read(world).unwrap_or(now);
        }
    }

    /// Puts back each value no clip wrote this frame, as `wrote` says, unless something else wrote
    /// it after the clip did; and forgets the copies of objects gone.
    pub(crate) fn release(&mut self, world: &mut World, wrote: &HashSet<(Entity, String)>) {
        self.held.retain(|key, kept| {
            if wrote.contains(key) {
                return true;
            }
            if kept.value.read(world).as_ref() == Some(&kept.written) && kept.under != kept.written
            {
                kept.value.write(world, &kept.under);
            }
            false
        });
        if !self.own.is_empty() {
            self.own.retain(|&entity, _| world.get_entity(entity).is_ok());
        }
    }
}

/// Gives every copy clips made since it last ran an id, kept as a copy game code makes is, and lets
/// go of it at once, so it goes with the object drawn with it. Run as a frame begins, before any
/// game code. See the module's notes.
pub(crate) fn take_in(world: &mut World, registry: &mut AssetRegistry) {
    let Some(mut materials) = world.get_resource_mut::<ClipMaterials>() else {
        return;
    };
    if materials.made.is_empty() {
        return;
    }
    for (copy, original) in std::mem::take(&mut materials.made) {
        match (copy, original) {
            (Drawn::Standard(copy), Drawn::Standard(original)) => {
                registry.take_in_copy(&original, copy);
            }
            (copy, original) => {
                if let (Some(copy), Some(original)) = (copy.shaded(), original.shaded()) {
                    registry.take_in_shaded_copy(original, copy.clone());
                }
            }
        }
    }
}

/// Forgets what clips wrote into materials and which copies objects were given, as Stop puts every
/// entity and material back; the copies made are still given ids.
pub(crate) fn forget(world: &mut World) {
    if let Some(mut materials) = world.get_resource_mut::<ClipMaterials>() {
        materials.held.clear();
        materials.own.clear();
    }
}

#[cfg(test)]
mod tests;
