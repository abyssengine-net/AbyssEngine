//! A material's values by name, as numbers: what game code sets and reads by a key, and what a
//! tween moves.
//!
//! # Two kinds of material
//!
//! A material running a game's shader holds its values in a block of words, each where the
//! shader's struct puts it ([`ShaderParam`]); a float's word is its bits, an integer's its bits too.
//! Bevy's own surface, [`StandardMaterial`], holds fields of its own, which game code names as C#'s
//! `Shaders.Standard` keys do ([`StandardValue`]): its color and emissive linear, as Bevy holds
//! them and C#'s `Color` is made for them, and its tiling and offset what `uv_transform` scales and
//! moves a UV by (`asset.rs`, `MaterialSpec::build`).
//!
//! # What is written
//!
//! The asset alone. A standard material's spec, which a file and a scene save, stays what was
//! asked for (`AssetRegistry::material_spec`), so a value set or tweened as the game plays never
//! reaches a file; Play's snapshot puts the asset back at Stop (`crate::snapshot`).

use bevy_asset::{AssetId, Assets};
use bevy_color::{Color, ColorToComponents, LinearRgba};
use bevy_ecs::world::World;
use bevy_material::AlphaMode;
use bevy_math::{Affine2, Vec2};
use bevy_pbr::StandardMaterial;

use crate::layout::FieldKind;
use crate::shading::{ShaderMaterial, ShaderParam};
use crate::surface::SurfaceMaterial;

/// A value of Bevy's own surface, by the name game code gives it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum StandardValue {
    /// Its color, linear, alpha last: `base_color`.
    Color,
    /// The light it gives, linear, its fourth number Bevy's own: `emissive`.
    Emissive,
    /// How metal it is, from 0 to 1.
    Metallic,
    /// How rough it is, from 0 to 1: `perceptual_roughness`.
    Roughness,
    /// How much light its surface reflects head on, from 0 to 1.
    Reflectance,
    /// Where a cut-out material cuts: what its `AlphaMode::Mask` holds; nothing for any other.
    AlphaCutoff,
    /// How many times its textures repeat across it, each way: `uv_transform`'s scale.
    Tiling,
    /// How far its textures are moved across it, each way: `uv_transform`'s translation.
    Offset,
}

impl StandardValue {
    /// Every one, in the order C#'s `Shaders.Standard` lists them.
    pub const ALL: [Self; 8] = [
        Self::Color,
        Self::Emissive,
        Self::Metallic,
        Self::Roughness,
        Self::Reflectance,
        Self::AlphaCutoff,
        Self::Tiling,
        Self::Offset,
    ];

    /// What game code names it by.
    #[must_use]
    pub fn name(self) -> &'static str {
        match self {
            Self::Color => "color",
            Self::Emissive => "emissive",
            Self::Metallic => "metallic",
            Self::Roughness => "roughness",
            Self::Reflectance => "reflectance",
            Self::AlphaCutoff => "alpha_cutoff",
            Self::Tiling => "tiling",
            Self::Offset => "offset",
        }
    }

    /// The value `name` names; none for a name of no value of the surface's.
    #[must_use]
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|value| value.name() == name)
    }

    /// How many numbers it is.
    #[must_use]
    pub fn count(self) -> usize {
        match self {
            Self::Color | Self::Emissive => 4,
            Self::Tiling | Self::Offset => 2,
            Self::Metallic | Self::Roughness | Self::Reflectance | Self::AlphaCutoff => 1,
        }
    }

    /// What `material` holds of it, its numbers first in what comes back.
    #[must_use]
    pub fn read(self, material: &StandardMaterial) -> [f32; 4] {
        let scale = material.uv_transform.matrix2;
        match self {
            Self::Color => material.base_color.to_linear().to_f32_array(),
            Self::Emissive => material.emissive.to_f32_array(),
            Self::Metallic => [material.metallic, 0.0, 0.0, 0.0],
            Self::Roughness => [material.perceptual_roughness, 0.0, 0.0, 0.0],
            Self::Reflectance => [material.reflectance, 0.0, 0.0, 0.0],
            Self::AlphaCutoff => match material.alpha_mode {
                AlphaMode::Mask(cutoff) => [cutoff, 0.0, 0.0, 0.0],
                _ => [0.5, 0.0, 0.0, 0.0],
            },
            Self::Tiling => [scale.x_axis.x, scale.y_axis.y, 0.0, 0.0],
            Self::Offset => {
                let moved = material.uv_transform.translation;
                [moved.x, moved.y, 0.0, 0.0]
            }
        }
    }

    /// Gives `material` the numbers `numbers` begins with, as many as the value is.
    pub fn write(self, material: &mut StandardMaterial, numbers: &[f32]) {
        let at = |index: usize| numbers.get(index).copied().unwrap_or(0.0);
        let [tiling_x, tiling_y, _, _] = Self::Tiling.read(material);
        let [offset_x, offset_y, _, _] = Self::Offset.read(material);
        match self {
            Self::Color => material.base_color = Color::linear_rgba(at(0), at(1), at(2), at(3)),
            Self::Emissive => material.emissive = LinearRgba::new(at(0), at(1), at(2), at(3)),
            Self::Metallic => material.metallic = at(0),
            Self::Roughness => material.perceptual_roughness = at(0),
            Self::Reflectance => material.reflectance = at(0),
            Self::AlphaCutoff => {
                if let AlphaMode::Mask(_) = material.alpha_mode {
                    material.alpha_mode = AlphaMode::Mask(at(0));
                }
            }
            Self::Tiling => {
                material.uv_transform = Affine2::from_scale_angle_translation(
                    Vec2::new(at(0), at(1)),
                    0.0,
                    Vec2::new(offset_x, offset_y),
                );
            }
            Self::Offset => {
                material.uv_transform = Affine2::from_scale_angle_translation(
                    Vec2::new(tiling_x, tiling_y),
                    0.0,
                    Vec2::new(at(0), at(1)),
                );
            }
        }
    }
}

/// A value of one material's, found by its name, which can be read and written as numbers.
#[derive(Debug, Clone, PartialEq)]
pub enum MaterialValue {
    /// A value of a material running a game's shader, where its struct puts it.
    Shaded {
        /// The material's asset.
        material: AssetId<ShaderMaterial>,
        /// Where the value sits in its block, and what it is.
        param: ShaderParam,
    },
    /// A value of Bevy's own surface.
    Standard {
        /// The material's asset.
        material: AssetId<SurfaceMaterial>,
        /// Which of the surface's values it is.
        value: StandardValue,
    },
}

impl MaterialValue {
    /// How many numbers it is.
    #[must_use]
    pub fn count(&self) -> usize {
        match self {
            Self::Shaded { param, .. } => param.count as usize,
            Self::Standard { value, .. } => value.count(),
        }
    }

    /// Whether it is a color, which the material holds linear and a clip keys in sRGB.
    #[must_use]
    pub fn is_color(&self) -> bool {
        match self {
            Self::Shaded { param, .. } => param.color,
            Self::Standard { value, .. } => {
                matches!(value, StandardValue::Color | StandardValue::Emissive)
            }
        }
    }

    /// What it takes of the numbers given for it: all of them, but for C#'s `Color`, four numbers, given
    /// to a shader's color of three, which leaves out the alpha.
    #[must_use]
    pub fn fit<'a, T>(&self, given: &'a [T]) -> &'a [T] {
        match self {
            Self::Shaded { param, .. } if param.color && param.count == 3 && given.len() == 4 => {
                &given[..3]
            }
            _ => given,
        }
    }

    /// Whether its numbers are whole: an integer of a shader's, moved through the numbers between
    /// and rounded.
    #[must_use]
    pub fn whole(&self) -> bool {
        matches!(self, Self::Shaded { param, .. } if param.kind != FieldKind::F32)
    }

    /// What the material holds of it now, as numbers; none once the material is gone.
    #[must_use]
    pub fn read(&self, world: &World) -> Option<Vec<f32>> {
        match self {
            Self::Shaded { material, param } => {
                let running = world.get_resource::<Assets<ShaderMaterial>>()?.get(*material)?;
                Some(running.read(param).into_iter().map(|word| number(param.kind, word)).collect())
            }
            Self::Standard { material, value } => {
                let surface = world.get_resource::<Assets<SurfaceMaterial>>()?.get(*material)?;
                Some(value.read(&surface.base)[..value.count()].to_vec())
            }
        }
    }

    /// Gives the material `numbers` for it; false once the material is gone.
    pub fn write(&self, world: &mut World, numbers: &[f32]) -> bool {
        match self {
            Self::Shaded { material, param } => {
                let Some(mut materials) = world.get_resource_mut::<Assets<ShaderMaterial>>() else {
                    return false;
                };
                let Some(mut running) = materials.get_mut(*material) else {
                    return false;
                };
                let mut words = [0u32; 16];
                let count = (param.count as usize).min(words.len()).min(numbers.len());
                for (slot, &value) in words.iter_mut().zip(numbers).take(count) {
                    *slot = word(param.kind, value);
                }
                running.write(param, &words[..count]);
                true
            }
            Self::Standard { material, value } => {
                let Some(mut materials) = world.get_resource_mut::<Assets<SurfaceMaterial>>()
                else {
                    return false;
                };
                let Some(mut surface) = materials.get_mut(*material) else {
                    return false;
                };
                value.write(&mut surface.base, numbers);
                true
            }
        }
    }
}

/// A shader's word as the number it is: a float's bits, or an integer.
#[allow(clippy::cast_possible_wrap, clippy::cast_precision_loss)]
fn number(kind: FieldKind, word: u32) -> f32 {
    match kind {
        FieldKind::I32 => word as i32 as f32,
        FieldKind::U32 => word as f32,
        _ => f32::from_bits(word),
    }
}

/// A number as a shader's word: a float's bits, or the integer nearest it.
#[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
fn word(kind: FieldKind, number: f32) -> u32 {
    match kind {
        FieldKind::I32 => number.round() as i32 as u32,
        FieldKind::U32 => number.round().max(0.0) as u32,
        _ => number.to_bits(),
    }
}

/// A part of a color in sRGB as light adds it up, linear: bevy_color 0.20.1 srgba.rs:205
/// `gamma_function`, 0 and below left as they are and past 1 growing. In f64 as C#'s `Color`
/// works it out, so a file's 1 comes back 1 and either side reaches the same numbers.
#[must_use]
#[allow(clippy::cast_possible_truncation)]
pub fn srgb_to_linear(value: f32) -> f32 {
    let value = f64::from(value);
    let linear = if value <= 0.0 {
        value
    } else if value <= 0.04045 {
        value / 12.92
    } else {
        ((value + 0.055) / 1.055).powf(2.4)
    };
    linear as f32
}

/// A part of a linear color in sRGB, as a screen shows it: bevy_color 0.20.1 srgba.rs:217
/// `gamma_function_inverse`, in f64 as [`srgb_to_linear`] is.
#[must_use]
#[allow(clippy::cast_possible_truncation)]
pub fn linear_to_srgb(value: f32) -> f32 {
    let value = f64::from(value);
    let srgb = if value <= 0.0 {
        value
    } else if value <= 0.003_130_8 {
        value * 12.92
    } else {
        1.055 * value.powf(1.0 / 2.4) - 0.055
    };
    srgb as f32
}

#[cfg(test)]
mod tests;
