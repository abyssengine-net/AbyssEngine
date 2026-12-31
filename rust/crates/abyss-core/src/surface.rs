//! The material a game's surfaces are drawn with: Bevy's standard material, and whether a mesh's
//! vertex colors tint it.
//!
//! Bevy's mesh pipeline reads a mesh's vertex colors whenever the mesh has them, whatever its
//! material: it defines `VERTEX_COLORS` and gives `Mesh::ATTRIBUTE_COLOR` a location in the main
//! pass (bevy_pbr 0.20.1, `src/render/mesh.rs:3465-3468`) and in the prepass
//! (`src/prepass/mod.rs:565-568`), and the standard material multiplies its color by them. A
//! game's material multiplies only when it asks ([`MaterialSpec::vertex_colors`]):
//! [`SurfaceExtension`] takes both out of the pipelines of one that does not.
//!
//! The engine's own drawings, whose vertex colors are their colors - the interface painted into
//! the scene ([`crate::paint`]), scene drawings ([`crate::scene_drawing`]), particles - keep Bevy's
//! material.
//!
//! [`MaterialSpec::vertex_colors`]: crate::asset::MaterialSpec::vertex_colors

#[cfg(all(test, feature = "3d"))]
mod pictures;
#[cfg(test)]
mod tests;

use std::borrow::Cow;

use bevy_asset::Asset;
use bevy_mesh::{Mesh, MeshVertexBufferLayoutRef};
use bevy_pbr::{
    ExtendedMaterial, MaterialExtension, MaterialExtensionKey, MaterialExtensionPipeline,
    StandardMaterial,
};
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_render::render_resource::{
    AsBindGroup, AsBindGroupError, BindGroupBuilder, BindGroupLayout, BindGroupLayoutEntry,
    BindlessDescriptor, BindlessSlabResourceLimit, RenderPipelineDescriptor,
    SpecializedMeshPipelineError,
};
use bevy_render::renderer::RenderDevice;
use bevy_shader::ShaderDefVal;

/// A game's standard material: Bevy's, with [`SurfaceExtension`]. What a [`MaterialSpec`], a
/// material file and a model's materials are drawn with.
///
/// [`MaterialSpec`]: crate::asset::MaterialSpec
pub type SurfaceMaterial = ExtendedMaterial<StandardMaterial, SurfaceExtension>;

/// What [`SurfaceMaterial`] adds to Bevy's standard material: whether a mesh's vertex colors tint
/// it. Nothing of its own to bind.
#[derive(Asset, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Clone, Default, Debug, PartialEq)]
pub struct SurfaceExtension {
    /// Whether its color is multiplied by the vertex colors of a mesh drawn with it, where the
    /// mesh has them.
    pub vertex_colors: bool,
}

/// A surface material made of Bevy's standard material, its vertex colors on or off.
pub fn surface(base: StandardMaterial, vertex_colors: bool) -> SurfaceMaterial {
    SurfaceMaterial { base, extension: SurfaceExtension { vertex_colors } }
}

// Written out rather than derived, to be bindless: a combined material is bindless only if both
// halves are (bevy_render 0.20.1, `src/combined_bind_group.rs:18-26`), and Bevy's standard
// material is where the device allows it (bevy_pbr 0.20.1, `src/pbr_material.rs:25`). The derive
// is bindless only with an index table, which binds a buffer of its own; this binds nothing, so
// its table and slab are empty and the standard material's are the material's.
impl AsBindGroup for SurfaceExtension {
    /// Whether the mesh's vertex colors tint it, which its pipelines are told apart by.
    type Data = bool;
    type Param = ();

    fn bindless_slot_count() -> Option<BindlessSlabResourceLimit> {
        Some(BindlessSlabResourceLimit::Auto)
    }

    fn bindless_descriptor() -> Option<BindlessDescriptor> {
        Some(BindlessDescriptor {
            resources: Cow::Borrowed(&[]),
            buffers: Cow::Borrowed(&[]),
            index_tables: Cow::Borrowed(&[]),
        })
    }

    fn label() -> &'static str {
        "abyss_surface_material"
    }

    fn bind_group_data(&self) -> bool {
        self.vertex_colors
    }

    fn build_bind_group(
        &self,
        _: &BindGroupLayout,
        _: &RenderDevice,
        _: &mut (),
        _: bool,
        _: &mut BindGroupBuilder,
    ) -> Result<(), AsBindGroupError> {
        Ok(())
    }

    fn bind_group_layout_entries(_: &RenderDevice, _: bool) -> Vec<BindGroupLayoutEntry> {
        Vec::new()
    }
}

impl MaterialExtension for SurfaceExtension {
    fn specialize(
        _: &MaterialExtensionPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        key: MaterialExtensionKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        if !key.bind_group_data {
            leave_out_vertex_colors(descriptor, layout)?;
        }
        Ok(())
    }
}

/// Takes a mesh's vertex colors out of a pipeline Bevy made to read them: the shaders' switch, so
/// no stage reads or multiplies them, and the attribute, so the mesh's vertices are read as though
/// it had none. Nothing for a mesh with no colors.
pub(crate) fn leave_out_vertex_colors(
    descriptor: &mut RenderPipelineDescriptor,
    layout: &MeshVertexBufferLayoutRef,
) -> Result<(), SpecializedMeshPipelineError> {
    if !layout.0.contains(Mesh::ATTRIBUTE_COLOR) {
        return Ok(());
    }

    // Found by where the colors sit in a vertex rather than by their location, which differs
    // between the main pass and the prepass: in one interleaved buffer no two attributes start at
    // the same byte.
    let colors = layout.0.get_layout(&[Mesh::ATTRIBUTE_COLOR.at_shader_location(0)])?;
    let at = colors.attributes[0].offset;
    if let Some(vertices) = descriptor.vertex.buffers.first_mut() {
        vertices.attributes.retain(|attribute| attribute.offset != at);
    }

    let switch =
        |def: &ShaderDefVal| matches!(def, ShaderDefVal::Bool(name, _) if name == "VERTEX_COLORS");
    descriptor.vertex.shader_defs.retain(|def| !switch(def));
    if let Some(fragment) = descriptor.fragment.as_mut() {
        fragment.shader_defs.retain(|def| !switch(def));
    }
    Ok(())
}
