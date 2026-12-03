//! A game's shader drawing a sprite: Bevy's own sprite material, extended by it.
//!
//! # Bevy's sprite, then the game's shader
//!
//! Bevy 0.20 draws every sprite as a 2D mesh, with a material it makes from the sprite
//! (bevy_sprite_render 0.20.1, `src/sprite_mesh/mod.rs:166-203`), whose shader samples the image,
//! tints it and cuts it out as the sprite says. A sprite drawn with a material file is drawn with
//! that material and the file's shader in one, [`ShadedSprite`]: the sprite's own values stay at
//! the bindings Bevy's functions read (`src/sprite_mesh/bindings.wesl`), so the game's shader calls
//! `sample_final_color` and the sprite keeps its image, color, flip, slicing, tiling and sheet
//! slice. The game's shader replaces the fragment stage alone; the vertex stage is Bevy's, which
//! places the sprite's corners.
//!
//! What the file adds, [`SpriteShader`], is a [`ShaderMaterial`]'s values and textures, at
//! [`SPRITE_BINDINGS`] and after it, past the sprite's own, in the same bind group, joined as
//! Bevy joins an extended material's (bevy_render 0.20.1, `src/combined_bind_group.rs`). The
//! material is the engine's own rather than Bevy's `ExtendedMaterial2d`, whose key is a packed
//! struct needing both halves' keys to be `Copy` (`:177-179`), which one holding the shader's
//! handle is not. Its key is the file's material's, so pipelines are told apart by the shader they
//! run, and its fragment shader is [`SPRITE_PLACEHOLDER`], replaced as a mesh's is (`super::run`).
//! A mesh's or a UI element's shader is never given to a sprite's pipeline, which would fail when
//! it is made: such a sprite draws the placeholder, magenta.
//!
//! # Blending
//!
//! A sprite blends as its Alpha Mode says, whatever its material file says, except a material
//! that blends as light or pigment does: Add adds the sprite's color, by its alpha, to what is
//! behind it; Premultiplied and Multiply blend as a 3D material does (bevy_pbr 0.20.1,
//! `src/render/mesh.rs`), their shader returning its color multiplied by its alpha, which it is
//! told by Bevy's own switch for each, `BLEND_PREMULTIPLIED_ALPHA` or `BLEND_MULTIPLY`. Each of
//! the three is drawn among the blended sprites, sorted as they are.

use bevy_asset::{Asset, Handle};
use bevy_ecs::system::SystemParamItem;
use bevy_image::Image;
use bevy_math::UVec4;
use bevy_mesh::MeshVertexBufferLayoutRef;
use bevy_reflect::TypePath;
use bevy_render::combined_bind_group as joined;
use bevy_render::render_resource::{
    AsBindGroup, AsBindGroupError, BindGroupBuilder, BindGroupLayout, BindGroupLayoutEntry,
    BindlessDescriptor, BindlessSlabResourceLimit, BlendComponent, BlendFactor, BlendOperation,
    BlendState, RenderPipelineDescriptor, SpecializedMeshPipelineError,
};
use bevy_render::renderer::RenderDevice;
use bevy_shader::{Shader, ShaderDefVal, ShaderRef};
use bevy_sprite_render::{
    AlphaMode2d, Material2d, Material2dKey, Material2dPipeline, SpriteMeshMaterial,
};

use super::{PLACEHOLDER, ShaderKey, ShaderKind, ShaderMaterial, VECTORS};
use crate::asset::AlphaKind;

pub use super::layout::SPRITE_BINDINGS;

#[cfg(test)]
mod tests;

/// A sprite drawn with a material file: Bevy's material made from the sprite, and the file's
/// shader; see the module docs.
#[derive(Asset, TypePath, Debug, Clone)]
pub struct ShadedSprite {
    /// Bevy's material made from the sprite, at its own bindings.
    pub base: SpriteMeshMaterial,
    /// What the material file adds, past them.
    pub extension: SpriteShader,
}

/// What a material file adds to a sprite's own material: its shader's values and textures, past
/// the sprite's bindings, and what its pipelines are told apart by.
///
/// The bindings are [`SPRITE_BINDINGS`] and after it, written out because the derive takes numbers;
/// the build holds the first to it.
#[derive(TypePath, AsBindGroup, Debug, Clone)]
pub struct SpriteShader {
    /// The shader's values, laid out as its struct at binding 20 says.
    #[uniform(20)]
    pub values: [UVec4; VECTORS],
    /// The texture at binding 21, its sampler at 22; white where none is given.
    #[texture(21)]
    #[sampler(22)]
    pub texture_0: Option<Handle<Image>>,
    /// The texture at binding 23, its sampler at 24.
    #[texture(23)]
    #[sampler(24)]
    pub texture_1: Option<Handle<Image>>,
    /// The texture at binding 25, its sampler at 26.
    #[texture(25)]
    #[sampler(26)]
    pub texture_2: Option<Handle<Image>>,
    /// The texture at binding 27, its sampler at 28.
    #[texture(27)]
    #[sampler(28)]
    pub texture_3: Option<Handle<Image>>,
    /// The shader it runs, and the rest its pipelines are told apart by.
    pub key: ShaderKey,
}

// What `SpriteShader`'s bindings are written from: its values at 20, its textures after.
const _: () = assert!(SPRITE_BINDINGS == 20);

impl SpriteShader {
    /// What `material` adds to a sprite: its values, textures and shader as they are now.
    pub fn of(material: &ShaderMaterial) -> Self {
        Self {
            values: material.values,
            texture_0: material.texture_0.clone(),
            texture_1: material.texture_1.clone(),
            texture_2: material.texture_2.clone(),
            texture_3: material.texture_3.clone(),
            key: ShaderKey::from(material),
        }
    }

    /// Whether any of its textures is `image`.
    pub fn uses(&self, image: bevy_asset::AssetId<Image>) -> bool {
        [&self.texture_0, &self.texture_1, &self.texture_2, &self.texture_3]
            .into_iter()
            .any(|texture| texture.as_ref().is_some_and(|held| held.id() == image))
    }
}

/// The fragment shader [`ShadedSprite`] names, which a sprite's pipeline replaces with the
/// material's own; see the module docs. Drawn magenta, as a mesh's.
pub const SPRITE_PLACEHOLDER: Handle<Shader> =
    bevy_asset::uuid_handle!("b2d4e6f8-1a3c-4e5f-8b7d-9c0e2a4f6d81");

pub(super) const SPRITE_PLACEHOLDER_SOURCE: &str =
    "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(1.0, 0.0, 1.0, 1.0);
}
";

impl AsBindGroup for ShadedSprite {
    type Data = ShaderKey;
    type Param = (<SpriteMeshMaterial as AsBindGroup>::Param, <SpriteShader as AsBindGroup>::Param);

    fn bindless_slot_count() -> Option<BindlessSlabResourceLimit> {
        joined::bindless_slot_count::<SpriteMeshMaterial, SpriteShader>()
    }

    fn bindless_supported(render_device: &RenderDevice) -> bool {
        SpriteMeshMaterial::bindless_supported(render_device)
            && SpriteShader::bindless_supported(render_device)
    }

    fn label() -> &'static str {
        "abyss_shaded_sprite"
    }

    fn bind_group_data(&self) -> Self::Data {
        self.extension.key.clone()
    }

    fn build_bind_group(
        &self,
        layout: &BindGroupLayout,
        render_device: &RenderDevice,
        param: &mut SystemParamItem<'_, '_, Self::Param>,
        force_no_bindless: bool,
        output: &mut BindGroupBuilder,
    ) -> Result<(), AsBindGroupError> {
        joined::build_bind_group(
            &self.base,
            &self.extension,
            layout,
            render_device,
            param,
            force_no_bindless,
            output,
        )
    }

    fn bind_group_layout_entries(
        render_device: &RenderDevice,
        force_no_bindless: bool,
    ) -> Vec<BindGroupLayoutEntry>
    where
        Self: Sized,
    {
        joined::bind_group_layout_entries::<SpriteMeshMaterial, SpriteShader>(
            render_device,
            force_no_bindless,
        )
    }

    fn bindless_descriptor() -> Option<BindlessDescriptor> {
        joined::bindless_descriptor::<SpriteMeshMaterial, SpriteShader>()
    }
}

impl Material2d for ShadedSprite {
    fn vertex_shader() -> ShaderRef {
        SpriteMeshMaterial::vertex_shader()
    }

    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(SPRITE_PLACEHOLDER)
    }

    fn depth_bias(&self) -> f32 {
        self.base.depth_bias()
    }

    /// Blended, among the sprites sorted and blended, for a material that blends as light or
    /// pigment does; as the sprite says otherwise. See the module docs.
    fn alpha_mode(&self) -> AlphaMode2d {
        match blend_of(self.extension.key.alpha) {
            Some(_) => AlphaMode2d::Blend,
            None => self.base.alpha_mode(),
        }
    }

    fn specialize(
        pipeline: &Material2dPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        key: Material2dKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        SpriteMeshMaterial::specialize(
            pipeline,
            descriptor,
            layout,
            Material2dKey { mesh_key: key.mesh_key, bind_group_data: () },
        )?;
        run_sprite(descriptor, &key.bind_group_data);
        Ok(())
    }
}

/// Puts the material's shader where a sprite's pipeline draws [`SPRITE_PLACEHOLDER`] - the variant
/// of it the pipeline's switches ask for, compiled or not - after telling it how it blends; a
/// shader of another kind is left as the placeholder.
fn run_sprite(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    let Some(fragment) = descriptor.fragment.as_mut() else {
        return;
    };

    if let Some(blend) = blend_of(key.alpha) {
        for target in fragment.targets.iter_mut().flatten() {
            target.blend = Some(blend);
        }
    }
    let switch = match key.alpha {
        AlphaKind::Premultiplied => Some("BLEND_PREMULTIPLIED_ALPHA"),
        AlphaKind::Multiply => Some("BLEND_MULTIPLY"),
        _ => None,
    };
    if let Some(switch) = switch {
        fragment.shader_defs.push(ShaderDefVal::Bool(switch.into(), true));
    }

    if fragment.shader != SPRITE_PLACEHOLDER || key.kind != ShaderKind::Sprite {
        return;
    }
    let picked = key.variants.pick(&key.shader, &fragment.shader_defs, &SPRITE_PLACEHOLDER);
    // A packed shader's own handle is a mesh's placeholder, never to be drawn here.
    fragment.shader = if picked == PLACEHOLDER { SPRITE_PLACEHOLDER } else { picked };
}

/// How a sprite blends with what is behind it where its material says: added by its alpha for
/// Add, and as a 3D material does for Premultiplied and Multiply, its color multiplied by its
/// alpha; none where the sprite's own Alpha Mode says.
pub(crate) fn blend_of(alpha: AlphaKind) -> Option<BlendState> {
    match alpha {
        AlphaKind::Add => Some(BlendState {
            color: BlendComponent {
                src_factor: BlendFactor::SrcAlpha,
                dst_factor: BlendFactor::One,
                operation: BlendOperation::Add,
            },
            alpha: BlendComponent {
                src_factor: BlendFactor::Zero,
                dst_factor: BlendFactor::One,
                operation: BlendOperation::Add,
            },
        }),
        AlphaKind::Premultiplied => Some(BlendState::PREMULTIPLIED_ALPHA_BLENDING),
        AlphaKind::Multiply => Some(BlendState {
            color: BlendComponent {
                src_factor: BlendFactor::Dst,
                dst_factor: BlendFactor::OneMinusSrcAlpha,
                operation: BlendOperation::Add,
            },
            alpha: BlendComponent::OVER,
        }),
        AlphaKind::Opaque | AlphaKind::Mask | AlphaKind::Blend | AlphaKind::AlphaToCoverage => None,
    }
}
