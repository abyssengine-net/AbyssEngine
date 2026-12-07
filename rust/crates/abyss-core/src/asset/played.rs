//! What a game played in an editor did to the world's materials, put back as it stops.
//!
//! A material is an asset, outside the entities a snapshot keeps, and game code changes it as it
//! plays - a value set by its key, a spec updated, a tween - for everything drawn with it. Play
//! copies every material the world holds ([`MaterialCopies`]); Stop puts back each one that is not
//! as it was. A material file's is read again from its file rather than from the copy, since the
//! Inspector saves every change made to it as it is made, during play too, and that change stays;
//! any other material - a scene's own, a model's - is as it was when play began, as the rest of the
//! scene is.

use bevy_reflect::PartialReflect;

use super::*;

/// Every material a world held as a game began to play, as each was.
#[derive(Default)]
pub struct MaterialCopies {
    standard: Vec<(u64, StandardMaterial)>,
    shaded: Vec<(u64, ShaderMaterial)>,
}

impl MaterialCopies {
    /// How many materials are kept.
    #[must_use]
    pub fn len(&self) -> usize {
        self.standard.len() + self.shaded.len()
    }

    /// Whether none is.
    #[must_use]
    pub fn is_empty(&self) -> bool {
        self.len() == 0
    }
}

impl AssetRegistry {
    /// A copy of every material the registry holds, as each is in `world` now.
    pub fn material_copies(&self, world: &World) -> MaterialCopies {
        let mut copies = MaterialCopies::default();
        if let Some(assets) = world.get_resource::<Assets<StandardMaterial>>() {
            for (id, handle, _) in self.materials.holds() {
                if let Some(material) = assets.get(&handle) {
                    copies.standard.push((id, material.clone()));
                }
            }
        }
        if let Some(assets) = world.get_resource::<Assets<ShaderMaterial>>() {
            for (id, handle, _) in self.shaded.holds() {
                if let Some(material) = assets.get(&handle) {
                    copies.shaded.push((id, material.clone()));
                }
            }
        }
        copies
    }

    /// Puts back each material `copies` kept that is not as it was: a material file's read again
    /// from its file, any other given its copy. Returns how many were put back.
    pub fn put_back_materials(&mut self, world: &mut World, copies: &MaterialCopies) -> usize {
        let mut reread = Vec::new();
        let mut put_back = 0;

        for (id, copy) in &copies.standard {
            let Ok(handle) = self.materials.handle(*id) else {
                continue;
            };
            let Some(mut assets) = world.get_resource_mut::<Assets<StandardMaterial>>() else {
                break;
            };
            if assets.get(&handle).is_none_or(|now| copy.reflect_partial_eq(now) == Some(true)) {
                continue;
            }
            put_back += 1;
            match self.file_of(*id) {
                Some(path) => reread.push((*id, path)),
                None => {
                    if let Some(mut slot) = assets.get_mut(&handle) {
                        *slot = copy.clone();
                    }
                }
            }
        }

        for (id, copy) in &copies.shaded {
            let Ok(handle) = self.shaded.handle(*id) else {
                continue;
            };
            let Some(mut assets) = world.get_resource_mut::<Assets<ShaderMaterial>>() else {
                break;
            };
            if assets.get(&handle).is_none_or(|now| same_shaded(copy, now)) {
                continue;
            }
            put_back += 1;
            match self.file_of(*id) {
                Some(path) => reread.push((*id, path)),
                None => {
                    if let Some(mut slot) = assets.get_mut(&handle) {
                        *slot = copy.clone();
                    }
                }
            }
        }

        // A file that cannot be read as it stops - deleted, or half typed in another editor - is
        // the copy's to put back instead.
        for (id, path) in reread {
            if self.reload_material(world, &path).is_err() {
                self.put_back_copy(world, id, copies);
            }
        }
        put_back
    }

    /// The material file a material was read from; none for one that was not.
    fn file_of(&self, id: u64) -> Option<String> {
        self.paths.get(&id).filter(|path| material_file::is_material_file(path)).cloned()
    }

    /// Gives material `id` its copy in `copies`, whichever kind it is.
    fn put_back_copy(&self, world: &mut World, id: u64, copies: &MaterialCopies) {
        if let Some((_, copy)) = copies.standard.iter().find(|(kept, _)| *kept == id)
            && let Ok(handle) = self.materials.handle(id)
            && let Some(mut assets) = world.get_resource_mut::<Assets<StandardMaterial>>()
            && let Some(mut slot) = assets.get_mut(&handle)
        {
            *slot = copy.clone();
        }
        if let Some((_, copy)) = copies.shaded.iter().find(|(kept, _)| *kept == id)
            && let Ok(handle) = self.shaded.handle(id)
            && let Some(mut assets) = world.get_resource_mut::<Assets<ShaderMaterial>>()
            && let Some(mut slot) = assets.get_mut(&handle)
        {
            *slot = copy.clone();
        }
    }
}

/// Whether two materials running a shader draw the same: the same shader, values, textures and
/// way of being drawn. What game code can change of one.
fn same_shaded(a: &ShaderMaterial, b: &ShaderMaterial) -> bool {
    a.shader == b.shader
        && a.values == b.values
        && a.texture_0 == b.texture_0
        && a.texture_1 == b.texture_1
        && a.texture_2 == b.texture_2
        && a.texture_3 == b.texture_3
        && a.alpha == b.alpha
        && a.double_sided == b.double_sided
}
