//! Shaders a game writes: WESL files in its `shaders` folder, run by one material type.
//!
//! # One material type runs every shader
//!
//! A Bevy material is a Rust type with its own shader, and a game's shader is a file nobody
//! compiled a type for. So the engine has one type, [`ShaderMaterial`], whose shader is a field: a
//! block of [`PARAMS_BYTES`] for the shader's values, four textures, and the handle of the shader
//! to run. The handle is part of the pipeline key, which Bevy keys pipelines by
//! (bevy_material 0.20.1, `src/key.rs:94-96` requires only `Clone + Hash + PartialEq`), so
//! materials running different shaders get different pipelines and materials running one share it.
//!
//! The shader replaces only the type's own placeholder. A material's `specialize` runs for its
//! prepass and shadows as well as its main pass (bevy_pbr 0.20.1, `src/prepass/mod.rs:380-387`),
//! and the prepass draws with Bevy's own shaders, whose inputs a game's fragment shader does not
//! take, except for a cut-out one's (below). The type's fragment shader is [`PLACEHOLDER`], used
//! only by the main pass (`src/material.rs:534-536`), so that is the one replaced.
//!
//! # What a shader file is
//!
//! A WESL fragment shader, the language Bevy 0.20 composes, with an entry point named `fragment`,
//! as Bevy's are, taking Bevy's `VertexOutput`. Its values are the struct at the material's binding
//! 0, and its textures are at bindings 1, 3, 5 and 7, each followed by its sampler; see [`layout`]
//! for how they are read. It may `import` Bevy's shader library (`bevy_pbr::render::pbr_functions`
//! lights a surface as Bevy does) and other game shaders by path, `package::water::waves`
//! ([`game_shader`]). A `.wgsl` file is read as WESL too, which plain WGSL is; one written in the
//! dialect Bevy read before 0.20, with `#import` and `#ifdef`, is refused with a message
//! ([`old_dialect`]).
//!
//! # Blending
//!
//! Each material says how it blends with what is behind it, as Bevy's surface does ([`AlphaKind`]):
//! opaque; cut out, where its shader discards pixels; or blended, premultiplied, additive or
//! multiplied, drawn after everything opaque. A cut-out material casts the shadow of what it keeps:
//! its depth and shadows are drawn with its own shader too, with Bevy's `PREPASS_PIPELINE` defined,
//! which it answers by discarding the same pixels; the prepass's fragment shader is
//! [`PREPASS_PLACEHOLDER`], replaced like the main pass's ([`run_prepass`]). Only a shader whose
//! text mentions `PREPASS_PIPELINE` is used there, and it must answer with a fragment taking the
//! prepass's `VertexOutput`, as the Lit Shader template does; any other material casts the shadow
//! of everything it draws, through Bevy's own prepass shader, which needs nothing from the
//! material. Every prepass of a game shader binds its material, as Bevy binds any material with its
//! own prepass shader (`src/material.rs:1836-1845`).
//!
//! # Vertex stage
//!
//! A shader whose text mentions `@vertex` positions the mesh's vertices itself: Bevy's mesh shader
//! entry point is `vertex`, so a shader declaring that name, taking Bevy's `Vertex` and writing a
//! `VertexOutput`, replaces it in the main pass ([`run_vertex`]), for waves on water or wind in
//! grass. If it also answers `PREPASS_PIPELINE`, its depth and shadows use it too, so displaced
//! geometry casts its shadow where it moved; otherwise they are Bevy's, where the mesh is. A shader
//! writing its own `VertexOutput` can choose its interpolation, centroid included, which
//! multisampling needs for faces seen edge-on.
//!
//! # UI elements
//!
//! The same type is Bevy's UI material too (bevy_ui_render 0.20.1, `src/ui_material.rs:103-126`),
//! so a material file draws a UI element as it draws a mesh: on an element it is a
//! `MaterialNode<ShaderMaterial>`, drawn above the element's background and image and below its
//! text. A UI shader takes Bevy's `UiVertexOutput` (the pixel's position on the element, its size,
//! borders and corners), and its values and textures are where a mesh shader's are, in the group
//! `constants::MATERIAL_BIND_GROUP` names, which the UI pipeline sets to 1. Its fragment shader is
//! [`UI_PLACEHOLDER`], replaced like the mesh's.
//!
//! A shader of one kind is never given to the other kind's pipeline, which would fail when the
//! pipeline is made and make the renderer end the game. Such a material is drawn by the
//! pipeline's placeholder in magenta ([`ShaderKind`]), and the engine logs it when the material is
//! given to an entity ([`crate::asset::attach_material`]).
//!
//! # Sprites
//!
//! A sprite is drawn with a material file through Bevy's own sprite material, extended by the
//! file's shader, whose values and textures are past the sprite's own, from binding 20; see
//! [`sprite`]. A sprite's shader takes the `VertexOutput` of Bevy's 2D meshes.
//!
//! # The engine reads the file
//!
//! The engine reads shader files itself, not through the asset server, so a shader is available
//! as soon as it is requested, its values are known at once, and it is reread exactly when told
//! the file changed (by the editor, on save). The `shaders` folder is the one beside the asset
//! root, where a game's project keeps it and a built game is given it.

pub mod layout;
pub mod sprite;
pub mod variants;

#[cfg(test)]
pub(crate) mod composed;
#[cfg(test)]
mod tests;

use std::path::{Path, PathBuf};
use std::sync::Arc;

use bevy_app::{App, Plugin};
use bevy_asset::{Asset, AssetApp, Assets, Handle};
use bevy_image::Image;
use bevy_math::UVec4;
use bevy_mesh::MeshVertexBufferLayoutRef;
use bevy_pbr::{Material, MaterialPipeline, MaterialPipelineKey};
use bevy_reflect::TypePath;
use bevy_render::render_resource::{
    AsBindGroup, RenderPipelineDescriptor, SpecializedMeshPipelineError,
};
use bevy_shader::{Shader, ShaderDefVal, ShaderRef};
#[cfg(feature = "ui")]
use bevy_ui_render::ui_material::{UiMaterial, UiMaterialKey};

pub use variants::ShaderVariants;

pub use layout::{PARAMS_BYTES, ShaderKind, ShaderLayout, ShaderParam, TEXTURES};

use crate::asset::AlphaKind;
use crate::error::{AbyssError, AbyssResult};

/// How many four-word vectors the value block is.
const VECTORS: usize = (PARAMS_BYTES / 16) as usize;

/// A material running a shader a game wrote.
///
/// The value block is words rather than floats so that an integer a shader takes crosses as the
/// bits it was given: a float register may quietly change a NaN's bits, and an integer's bits read
/// as a float are often one.
#[derive(Asset, TypePath, AsBindGroup, Debug, Clone)]
#[bind_group_data(ShaderKey)]
pub struct ShaderMaterial {
    /// The shader's values, laid out as its struct at binding 0 says.
    #[uniform(0)]
    pub values: [UVec4; VECTORS],
    /// The texture at binding 1, its sampler at 2; white where none is given.
    #[texture(1)]
    #[sampler(2)]
    pub texture_0: Option<Handle<Image>>,
    /// The texture at binding 3, its sampler at 4.
    #[texture(3)]
    #[sampler(4)]
    pub texture_1: Option<Handle<Image>>,
    /// The texture at binding 5, its sampler at 6.
    #[texture(5)]
    #[sampler(6)]
    pub texture_2: Option<Handle<Image>>,
    /// The texture at binding 7, its sampler at 8.
    #[texture(7)]
    #[sampler(8)]
    pub texture_3: Option<Handle<Image>>,
    /// The shader to run.
    pub shader: Handle<Shader>,
    /// Where the variants of the shader it is drawn with are written down, and what it draws them
    /// with while compiled ones are used; see [`variants`].
    pub variants: ShaderVariants,
    /// What its shader draws, as the shader's text says: which pipeline it is drawn in by.
    pub kind: ShaderKind,
    /// Whether its shader draws a cut-out material's prepass itself, as its text says; see
    /// [`ShaderLayout::prepass`].
    pub prepass: bool,
    /// Whether its shader has a vertex stage of its own, as its text says; see
    /// [`ShaderLayout::vertex`].
    pub vertex: bool,
    /// Whether it draws a particle emitter's particles: a copy of a material the emitter names,
    /// whose squares the particle shader places (`crate::particles::draw`) and which is blended
    /// premultiplied. False for every material a file makes.
    pub particle: bool,
    /// How it is drawn over what is behind it: opaque until a file or a script says otherwise; see
    /// the module docs. A particle's is premultiplied while this says opaque.
    pub alpha: AlphaKind,
    /// Whether its back faces are drawn too, in every pass, where a material drawn from one side
    /// has them culled: false until a file or a script says otherwise.
    pub double_sided: bool,
    /// Whether it is the renderer's copy for a mesh whose transform mirrors it, which culls the
    /// other face; see [`crate::mirror`]. False for every material in the world.
    pub mirrored: bool,
    /// Bevy's own prepass shader, which every prepass but a cut-out material's draws with: the
    /// world's [`DefaultPrepass`], none with no renderer.
    pub default_prepass: Option<Handle<Shader>>,
    /// The values its shader takes, as [`ShaderLayout::params`] says: what a value is found by
    /// where the registry is not at hand, as a clip's curve is (`crate::animation::material`). A
    /// built game's shaders share one handle (`crate::shading::PLACEHOLDER`), so the shader's
    /// handle cannot say.
    pub params: Arc<[ShaderParam]>,
}

/// What a [`ShaderMaterial`]'s pipelines are told apart by: the shader it runs, what its variants
/// are drawn with, and what the shader draws.
#[derive(Debug, Clone, PartialEq, Eq, Hash)]
pub struct ShaderKey {
    shader: Handle<Shader>,
    variants: ShaderVariants,
    kind: ShaderKind,
    prepass: bool,
    vertex: bool,
    particle: bool,
    alpha: AlphaKind,
    double_sided: bool,
    mirrored: bool,
    default_prepass: Option<Handle<Shader>>,
}

impl From<&ShaderMaterial> for ShaderKey {
    fn from(material: &ShaderMaterial) -> Self {
        Self {
            shader: material.shader.clone(),
            variants: material.variants.clone(),
            kind: material.kind,
            prepass: material.prepass,
            vertex: material.vertex,
            particle: material.particle,
            alpha: material.alpha,
            double_sided: material.double_sided,
            mirrored: material.mirrored,
            default_prepass: material.default_prepass.clone(),
        }
    }
}

/// The fragment shader [`ShaderMaterial`] names, which its main pass replaces with the material's
/// own; see the module docs. Drawn magenta, should anything ever draw it.
pub const PLACEHOLDER: Handle<Shader> =
    bevy_asset::uuid_handle!("5e1d0a6c-2b7e-4f4b-9c1a-3a7b0d2f8e61");

const PLACEHOLDER_SOURCE: &str = "import bevy_pbr::render::forward_io::VertexOutput;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(1.0, 0.0, 1.0, 1.0);
}
";

/// The prepass fragment shader [`ShaderMaterial`] names, which a cut-out material's prepass
/// replaces with the material's own and every other's with Bevy's ([`DefaultPrepass`]); see the
/// module docs. Discards nothing, should anything ever draw it.
pub const PREPASS_PLACEHOLDER: Handle<Shader> =
    bevy_asset::uuid_handle!("3c8e1f52-7a94-4b6d-9e0a-5d2b7c41f8e6");

const PREPASS_PLACEHOLDER_SOURCE: &str = "@fragment
fn fragment() {}
";

/// Bevy's own prepass shader, as the world's asset server knows it (bevy_pbr 0.20.1,
/// `src/prepass/mod.rs:79` embeds it and `:341` loads it by the same path): what every prepass of
/// a [`ShaderMaterial`] but a cut-out one's draws with, given to each material as it is made.
#[derive(bevy_ecs::resource::Resource, Clone, Debug)]
pub struct DefaultPrepass(pub Handle<Shader>);

/// The fragment shader [`ShaderMaterial`] names as a UI material, which the UI's pipeline replaces
/// with the material's own; see the module docs. Drawn magenta, as for a mesh.
pub const UI_PLACEHOLDER: Handle<Shader> =
    bevy_asset::uuid_handle!("8f3b2c1d-6a4e-4d0b-b7f2-1c9e5a3d7b48");

#[cfg(feature = "ui")]
const UI_PLACEHOLDER_SOURCE: &str = "import bevy_ui_render::ui_vertex_output::UiVertexOutput;

@fragment
fn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(1.0, 0.0, 1.0, 1.0);
}
";

/// The group a UI material's values and textures are in: Bevy's UI pipeline puts the view at 0 and
/// the material at 1 (bevy_ui_render 0.20.1, `src/ui_material_pipeline.rs:174-178`), and says so to
/// no shader (`:153`).
#[cfg(feature = "ui")]
const UI_MATERIAL_GROUP: u32 = 1;

#[cfg(feature = "ui")]
impl UiMaterial for ShaderMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(UI_PLACEHOLDER)
    }

    fn specialize(descriptor: &mut RenderPipelineDescriptor, key: UiMaterialKey<Self>) {
        run_ui(descriptor, &key.bind_group_data);
    }
}

/// Tells the UI's pipeline which group a UI material is in, as Bevy tells a mesh's
/// (`constants::MATERIAL_BIND_GROUP`), and puts the material's shader where it draws the
/// placeholder: the variant of it the switches ask for, compiled or not. A mesh's shader is left as
/// the placeholder.
#[cfg(feature = "ui")]
fn run_ui(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    let group = ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), UI_MATERIAL_GROUP);
    descriptor.vertex.shader_defs.push(group.clone());
    let Some(fragment) = descriptor.fragment.as_mut() else {
        return;
    };
    fragment.shader_defs.push(group);
    if fragment.shader != UI_PLACEHOLDER || key.kind != ShaderKind::Ui {
        return;
    }
    let picked = key.variants.pick(&key.shader, &fragment.shader_defs, &UI_PLACEHOLDER);
    // A packed shader's own handle is a mesh's placeholder, never to be drawn here.
    fragment.shader = if picked == PLACEHOLDER { UI_PLACEHOLDER } else { picked };
}

/// The fragment shader the pipeline drawing a text's letters with a material names
/// (`crate::ui::text_material`), which it replaces with the material's own. Drawn magenta, as for a
/// mesh.
pub const TEXT_PLACEHOLDER: Handle<Shader> =
    bevy_asset::uuid_handle!("c7e2a5d9-1f84-4b6a-93d0-6e5b2f8a4c17");

#[cfg(feature = "ui")]
const TEXT_PLACEHOLDER_SOURCE: &str = "import abyss::text::TextVertexOutput;

@fragment
fn fragment(in: TextVertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(1.0, 0.0, 1.0, 1.0);
}
";

/// Tells the pipeline drawing a text's letters with a material which group the material is in, the
/// UI's, and puts the material's shader where it draws the placeholder, as [`run_ui`] does for an
/// element's: the variant of it the switches ask for, compiled or not. A shader of another kind is
/// left as the placeholder.
#[cfg(feature = "ui")]
pub(crate) fn run_text(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    let group = ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), UI_MATERIAL_GROUP);
    descriptor.vertex.shader_defs.push(group.clone());
    let Some(fragment) = descriptor.fragment.as_mut() else {
        return;
    };
    fragment.shader_defs.push(group);
    if fragment.shader != TEXT_PLACEHOLDER || key.kind != ShaderKind::Text {
        return;
    }
    let picked = key.variants.pick(&key.shader, &fragment.shader_defs, &TEXT_PLACEHOLDER);
    // A packed shader's own handle is a mesh's placeholder, never to be drawn here.
    fragment.shader = if picked == PLACEHOLDER { TEXT_PLACEHOLDER } else { picked };
}

impl Material for ShaderMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(PLACEHOLDER)
    }

    /// As the material says, opaque until it says otherwise; premultiplied for particles whose
    /// material says opaque, so a shader says how opaque each of them is and adds where it gives no
    /// opacity, and as the material says for the rest - a cut-out one's particles cut out, writing
    /// their depth, as Bevy's own surface's are. A cut-out material's threshold is its shader's
    /// own, which discards what it leaves out, so the one Bevy is given is never read.
    fn alpha_mode(&self) -> bevy_material::AlphaMode {
        if self.particle && self.alpha == AlphaKind::Opaque {
            bevy_material::AlphaMode::Premultiplied
        } else {
            self.alpha.to_bevy(0.5)
        }
    }

    /// The placeholder a cut-out material's prepass replaces with the material's own shader, and
    /// every other's with Bevy's; see the module docs.
    fn prepass_fragment_shader() -> ShaderRef {
        ShaderRef::Handle(PREPASS_PLACEHOLDER)
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        layout: &MeshVertexBufferLayoutRef,
        key: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        cull(descriptor, &key.bind_group_data);
        run_vertex(descriptor, &key.bind_group_data);
        run(descriptor, &key.bind_group_data);
        run_prepass(descriptor, &key.bind_group_data);
        if key.bind_group_data.particle {
            crate::particles::draw::place_particles(descriptor, layout)?;
        }
        Ok(())
    }
}

/// Puts the material's shader in a pipeline's vertex stage where its text has a vertex stage of its
/// own (`@vertex`): every main pass's, and its prepasses' - depth and shadows - where it answers
/// `PREPASS_PIPELINE` too, so what it moves casts the shadow of where it is moved to; Bevy's own
/// stays in every other's. The variant the vertex stage's switches ask for, as the fragment's; a
/// compiled one holds every entry point of the module (`variants::write_spirv`), and one not
/// compiled leaves Bevy's.
///
/// **A vertex stage is all or nothing for a pass.** Bevy's vertex stage writes the `VertexOutput`
/// its fragment shaders take, so a shader that writes its own - another struct, centroid
/// interpolation - draws both stages of a pass, which this does where it draws either: the main
/// pass's fragment is always the material's, and a prepass's only a cut-out shader's that answers
/// `PREPASS_PIPELINE`, whose vertex stage this then is too. A shader with a vertex stage drawn in a
/// prepass whose fragment is Bevy's writes the prepass's `VertexOutput` there.
pub(crate) fn run_vertex(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    if !key.vertex || key.kind != ShaderKind::Mesh || key.particle {
        return;
    }

    let prepass =
        descriptor.vertex.shader_defs.iter().any(
            |def| matches!(def, ShaderDefVal::Bool(name, true) if name == layout::PREPASS_SWITCH),
        );
    if prepass && !key.prepass {
        return;
    }

    let bevy = descriptor.vertex.shader.clone();
    descriptor.vertex.shader =
        key.variants.pick(&key.shader, &descriptor.vertex.shader_defs, &bevy);
}

/// Draws a double-sided material's back faces too, in each of its pipelines - main pass, prepass
/// and shadows - as Bevy's own surface does (bevy_pbr 0.20.1, `src/pbr_material.rs:1604`); culls
/// the other face of a mirrored mesh's, the face its outside shows once mirrored (see
/// [`crate::mirror`]); and leaves every other's culled as Bevy made it.
pub(crate) fn cull(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    if key.double_sided {
        descriptor.primitive.cull_mode = None;
    } else if key.mirrored {
        descriptor.primitive.cull_mode = crate::mirror::turned(descriptor.primitive.cull_mode);
    }
}

/// Puts the material's shader where a pipeline draws the placeholder - the variant of it the
/// pipeline's switches ask for, compiled or not; see [`ShaderVariants::pick`] - and leaves any
/// other pipeline alone.
///
/// **The switches are all there by now.** Bevy adds the material's bind group's before this runs,
/// and after it only `BINDLESS`, for a material that is bindless (bevy_pbr 0.20.1,
/// `src/material.rs:520-572`), which this one, declaring no `#[bindless]`, is not.
///
/// A UI element's shader is left as the placeholder: it takes what a mesh's pipeline does not give.
fn run(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    if let Some(fragment) = descriptor.fragment.as_mut()
        && fragment.shader == PLACEHOLDER
        && key.kind == ShaderKind::Mesh
    {
        fragment.shader = key.variants.pick(&key.shader, &fragment.shader_defs, &PLACEHOLDER);
    }
}

/// Puts the shader a prepass draws with in place of [`PREPASS_PLACEHOLDER`]: a cut-out material's
/// own (the variant the pipeline's switches request, as for the main pass) when its shader draws
/// one, and Bevy's own, or none, otherwise. Only a prepass names the placeholder, so other
/// pipelines are untouched.
///
/// Bevy requests a fragment shader for two reasons (bevy_pbr 0.20.1,
/// `src/prepass/mod.rs:621-626`): to write normals or motion vectors or compensate for depth it
/// cannot clip, where it defines `PREPASS_FRAGMENT` (`:482-491`, `:583-590`); and to discard, for
/// every material except an opaque one's shadows (`src/render/light.rs:2585-2592`) and a cut-out
/// one's depth. Bevy's own shader has no fragment to discard with (`src/prepass/prepass.wesl:175`),
/// so a prepass that requests one only to discard, and is not a cut-out shader's that draws its
/// own, gets none, its depth drawn whole. Either wrong shader would end the game when the pipeline
/// is made (Bevy's, which has no fragment there, or one that never answers `PREPASS_PIPELINE`,
/// whose inputs are not the prepass's), and a built game without a compiled prepass variant falls
/// back the same way.
pub(crate) fn run_prepass(descriptor: &mut RenderPipelineDescriptor, key: &ShaderKey) {
    let Some(fragment) = descriptor.fragment.as_mut() else {
        return;
    };
    if fragment.shader != PREPASS_PLACEHOLDER {
        return;
    }

    if key.alpha == AlphaKind::Mask && key.kind == ShaderKind::Mesh && key.prepass && !key.particle
    {
        let own = key.variants.pick(&key.shader, &fragment.shader_defs, &PREPASS_PLACEHOLDER);
        if own != PREPASS_PLACEHOLDER {
            fragment.shader = own;
            return;
        }
    }

    let writes = fragment
        .shader_defs
        .iter()
        .any(|def| matches!(def, ShaderDefVal::Bool(name, true) if name == "PREPASS_FRAGMENT"));
    if !writes {
        descriptor.fragment = None;
    } else if let Some(bevy) = &key.default_prepass {
        fragment.shader = bevy.clone();
    }
}

impl ShaderMaterial {
    /// A material running `shader`, its values what `layout` says they start as.
    pub fn new(shader: Handle<Shader>, layout: &ShaderLayout) -> Self {
        let mut material = Self {
            values: [UVec4::ZERO; VECTORS],
            texture_0: None,
            texture_1: None,
            texture_2: None,
            texture_3: None,
            shader,
            variants: ShaderVariants::default(),
            kind: layout.kind,
            prepass: layout.prepass,
            vertex: layout.vertex,
            particle: false,
            alpha: AlphaKind::Opaque,
            double_sided: false,
            mirrored: false,
            default_prepass: None,
            params: layout.params.clone().into(),
        };

        for param in &layout.params {
            material.write(param, &param.start);
        }

        material
    }

    /// Writes a value's words at its place in the block.
    ///
    /// Words past what the value holds are left alone, and a value short of words keeps the rest
    /// as they were: the caller checks a value's size, and this only puts words where they go.
    pub fn write(&mut self, param: &ShaderParam, words: &[u32]) {
        for (lane, &word) in words.iter().take(param.count as usize).enumerate() {
            let at = (param.offset / 4) as usize + lane_offset(param, lane);
            if let Some(slot) = self.values.get_mut(at / 4) {
                slot[at % 4] = word;
            }
        }
    }

    /// The words a value holds now.
    pub fn read(&self, param: &ShaderParam) -> Vec<u32> {
        (0..param.count as usize)
            .map(|lane| {
                let at = (param.offset / 4) as usize + lane_offset(param, lane);
                self.values.get(at / 4).map_or(0, |slot| slot[at % 4])
            })
            .collect()
    }

    /// The texture in slot `slot`.
    pub fn texture_mut(&mut self, slot: usize) -> Option<&mut Option<Handle<Image>>> {
        match slot {
            0 => Some(&mut self.texture_0),
            1 => Some(&mut self.texture_1),
            2 => Some(&mut self.texture_2),
            3 => Some(&mut self.texture_3),
            _ => None,
        }
    }

    /// The material as it should be once its shader says `now` where it said `was`: each value
    /// whose name, kind and size are the same keeps what it held, and the rest start as `now` says.
    ///
    /// What a script's fields do when the script is built again, for the same reason: somebody
    /// saving a shader to change how it draws has not asked for every material to start over.
    pub fn carried(&self, was: &ShaderLayout, now: &ShaderLayout) -> Self {
        let mut carried = Self::new(self.shader.clone(), now);
        carried.variants = self.variants.clone();
        carried.alpha = self.alpha;
        carried.double_sided = self.double_sided;
        carried.default_prepass = self.default_prepass.clone();

        for param in &now.params {
            if let Some(old) = was.param(&param.name)
                && old.kind == param.kind
                && old.count == param.count
            {
                carried.write(param, &self.read(old));
            }
        }

        for (slot, name) in now.textures.iter().enumerate() {
            let kept = name
                .as_deref()
                .and_then(|name| was.texture(name))
                .and_then(|old| self.texture(old).cloned());

            if let Some(texture) = carried.texture_mut(slot) {
                *texture = kept;
            }
        }

        carried
    }

    /// The texture in slot `slot`, if it holds one.
    pub fn texture(&self, slot: usize) -> Option<&Handle<Image>> {
        match slot {
            0 => self.texture_0.as_ref(),
            1 => self.texture_1.as_ref(),
            2 => self.texture_2.as_ref(),
            3 => self.texture_3.as_ref(),
            _ => None,
        }
    }
}

/// Where a lane of a value sits, in words from the value's start.
///
/// A 4x4 matrix is four columns of four, each sixteen bytes, so its lanes are contiguous; a
/// vector's are too. Kept as a function because a 3x3 matrix, should one ever be taken, would not
/// be.
fn lane_offset(_: &ShaderParam, lane: usize) -> usize {
    lane
}

/// Installs the type, and the placeholder its main pass replaces.
///
/// `MaterialPlugin::<ShaderMaterial>` draws it and is the renderer's to add; this is what a world
/// with no renderer needs too - the asset types, and the component reflected so a snapshot can
/// copy it, as `crate::render::enable_assets` does for Bevy's own material.
pub(crate) struct ShadingPlugin;

impl Plugin for ShadingPlugin {
    fn build(&self, app: &mut App) {
        // `init_asset` replaces a collection that is there rather than keeping it
        // (bevy_asset 0.20.1, `src/lib.rs:656-676`), so these happen before anything is made: the
        // renderer and `MaterialPlugin` do it again as they are built, which is before any asset
        // exists too.
        app.init_asset::<Shader>();
        app.init_asset::<ShaderMaterial>();
        app.register_type::<bevy_pbr::MeshMaterial3d<ShaderMaterial>>();
        #[cfg(feature = "ui")]
        app.register_type::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>();
    }

    fn finish(&self, app: &mut App) {
        // Last, after every plugin that might have made the collection again.
        app.world_mut()
            .resource_mut::<Assets<Shader>>()
            .insert(
                PLACEHOLDER.id(),
                Shader::from_wesl(PLACEHOLDER_SOURCE, "embedded://abyss_core/placeholder.wesl"),
            )
            .ok();
        #[cfg(feature = "ui")]
        app.world_mut()
            .resource_mut::<Assets<Shader>>()
            .insert(
                UI_PLACEHOLDER.id(),
                Shader::from_wesl(
                    UI_PLACEHOLDER_SOURCE,
                    "embedded://abyss_core/ui_placeholder.wesl",
                ),
            )
            .ok();
        // What a text shader imports, `abyss::text`, which a variant compiled ahead finds among the
        // world's shaders too; the vertex stage of the letters it draws; its placeholder; and the
        // shader of outlines and glows around letters.
        #[cfg(feature = "ui")]
        {
            crate::ui::text_material::install_shaders(app);
            crate::ui::text_outline::install_shaders(app);
            app.world_mut()
                .resource_mut::<Assets<Shader>>()
                .insert(
                    TEXT_PLACEHOLDER.id(),
                    Shader::from_wesl(
                        TEXT_PLACEHOLDER_SOURCE,
                        "embedded://abyss_core/text_placeholder.wesl",
                    ),
                )
                .ok();
        }
        app.world_mut()
            .resource_mut::<Assets<Shader>>()
            .insert(
                sprite::SPRITE_PLACEHOLDER.id(),
                Shader::from_wesl(
                    sprite::SPRITE_PLACEHOLDER_SOURCE,
                    "embedded://abyss_core/sprite_placeholder.wesl",
                ),
            )
            .ok();
        app.world_mut()
            .resource_mut::<Assets<Shader>>()
            .insert(
                PREPASS_PLACEHOLDER.id(),
                Shader::from_wesl(
                    PREPASS_PLACEHOLDER_SOURCE,
                    "embedded://abyss_core/prepass_placeholder.wesl",
                ),
            )
            .ok();

        // Bevy's prepass shader, by the path Bevy loads it by, so it is the same asset; a world
        // with no renderer draws nothing and has no loader to read a shader with, and one without
        // 3D has no prepass. A renderer with no GPU has the loader, and compiles against it.
        #[cfg(feature = "3d")]
        if app.is_plugin_added::<bevy_render::RenderPlugin>()
            && let Some(server) = app.world().get_resource::<bevy_asset::AssetServer>()
        {
            let bevy = server.load::<Shader>("embedded://bevy_pbr/prepass/prepass.wesl");
            app.insert_resource(DefaultPrepass(bevy));
        }

        // And Bevy's shadows' module, the same asset by its path, for a browser to change; a game
        // without 3D has none, as it lights nothing.
        #[cfg(all(target_arch = "wasm32", feature = "3d"))]
        if let Some(server) = app.world().get_resource::<bevy_asset::AssetServer>() {
            let shadows = server.load::<Shader>("embedded://bevy_pbr/render/shadows.wesl");
            app.insert_resource(BevyShadows(shadows));
            app.add_systems(bevy_app::PreUpdate, without_soft_shadows_in_a_browser);
        }
    }
}

/// Bevy's shadows' module, held until it has loaded and been given without soft shadows.
#[cfg(all(target_arch = "wasm32", feature = "3d"))]
#[derive(bevy_ecs::resource::Resource)]
struct BevyShadows(Handle<Shader>);

/// Gives a browser Bevy's shadows' module without soft shadows ([`variants::without_soft_shadows`])
/// as soon as it has loaded, before anything lit is drawn, so the lighting of Bevy's own surface
/// compiles there as a game's own shaders, compiled so as the game was built, do. Once.
#[cfg(all(target_arch = "wasm32", feature = "3d"))]
fn without_soft_shadows_in_a_browser(
    mut commands: bevy_ecs::system::Commands,
    shadows: Option<bevy_ecs::system::Res<BevyShadows>>,
    mut shaders: bevy_ecs::system::ResMut<Assets<Shader>>,
) {
    let Some(shadows) = shadows else {
        return;
    };
    let Some(shader) = shaders.get(&shadows.0) else {
        return;
    };

    if let Some(text) = variants::without_soft_shadows("bevy_pbr::render::shadows", &shader.source)
        && let Some(mut shader) = shaders.get_mut(&shadows.0)
    {
        shader.source = bevy_shader::Source::Wesl(text.into());
    }
    commands.remove_resource::<BevyShadows>();
}

/// The `shaders` folder beside an asset root, or beside Bevy's own default root when none is given.
pub fn folder(asset_root: Option<&str>) -> PathBuf {
    let root = crate::asset::folder(asset_root);

    root.parent().map_or_else(|| PathBuf::from("shaders"), |parent| parent.join("shaders"))
}

/// The text of the shader file at `path` under `folder`.
///
/// # Errors
///
/// [`AbyssError::InvalidAssetPath`] for a path that leaves the folder, and
/// [`AbyssError::InvalidShader`] for a file that cannot be read.
pub fn read_file(folder: &Path, path: &str) -> AbyssResult<String> {
    crate::asset::validate_path(path)?;

    std::fs::read_to_string(folder.join(path)).map_err(|error| {
        AbyssError::InvalidShader(format!(
            "`{path}` cannot be read from {}: {error}",
            folder.display()
        ))
    })
}

/// The text of the shader file `path` names: in the project's `shaders` folder, or in its
/// package's (see [`crate::packages`]).
///
/// # Errors
///
/// As [`read_file`], and [`AbyssError::InvalidPackage`] for a path in a package the project does
/// not have.
pub fn read(roots: &crate::packages::Roots, path: &str) -> AbyssResult<String> {
    let file = roots.shader_file(path)?;

    let text = std::fs::read_to_string(&file).map_err(|error| {
        AbyssError::InvalidShader(format!(
            "`{path}` cannot be read from {}: {error}",
            file.display()
        ))
    })?;
    match old_dialect(&text) {
        Some(written) => Err(AbyssError::InvalidShader(format!(
            "`{path}` is written as shaders were before Bevy 0.20, with `{written}`: write it in WESL, \
             `import bevy_pbr::render::forward_io::VertexOutput;`, `@if(NAME)` and \
             `constants::MATERIAL_BIND_GROUP`; see the manual's Shaders"
        ))),
        None => Ok(text),
    }
}

/// What of Bevy 0.19's shader dialect `source` says outside its comments, `#import`, `#ifdef`,
/// `#{` and their kind, which Bevy 0.20 no longer reads (its migration guide `shaders_use_wesl`);
/// none where it says none of it.
pub fn old_dialect(source: &str) -> Option<&'static str> {
    let bare = layout::without_comments(source);
    let starts = ["#import", "#ifdef", "#ifndef", "#if ", "#else", "#endif", "#define_import_path"];
    starts
        .into_iter()
        .find(|word| bare.lines().any(|line| line.trim_start().starts_with(word)))
        .or_else(|| bare.contains("#{").then_some("#{"))
}

/// The module a game's shader file at `path` is, as [`game_shader`] names it: what another
/// file's import of it is.
pub fn game_module(path: &str) -> bevy_shader::ShaderImport {
    game_shader("", path).import_path
}

/// A shader file of a game's, `path` as a material names it, as Bevy 0.20 composes it: WESL, named
/// as a module by its path, so another file imports it by that name the same way in the editor, in
/// a variant compiled ahead and in a built game. The game's own, `water/waves.wesl`, is
/// `water::waves` from the root of its `shaders` folder, which another of its files imports as
/// `package::water::waves`; a package's, `acme.physics://noise.wesl`, is `acme_physics::noise`, the
/// package's id with what a name cannot hold as `_` (bevy_shader 0.20.1, `src/shader.rs:176-210`,
/// `src/shader_cache.rs:11-37`). The engine's attributes on its values (`@range`, `@color` and the
/// rest) are blanked out of it, as naga would refuse them; see [`layout`].
pub fn game_shader(source: impl Into<std::borrow::Cow<'static, str>>, path: &str) -> Shader {
    let source: std::borrow::Cow<'static, str> = source.into();
    let source = match layout::without_engine_attributes(&source) {
        Some(plain) => std::borrow::Cow::Owned(plain),
        None => source,
    };
    let named = match path.split_once("://") {
        Some((package, inside)) => {
            let package: String = package
                .chars()
                .map(|letter| if letter.is_ascii_alphanumeric() { letter } else { '_' })
                .collect();
            format!("embedded://{package}/{inside}")
        }
        None => path.to_owned(),
    };
    let mut shader = Shader::from_wesl(source, named);
    shader.path = path.to_owned();
    shader
}
