//! What a shader takes, read out of its file; and materials that run one, made, set, copied, given
//! to an entity, read again as the file changes, and let go of.

use bevy_asset::Assets;
use bevy_pbr::MeshMaterial3d;
use bevy_render::render_resource::{FragmentState, RenderPipelineDescriptor};

use super::layout::{self, PARAMS_BYTES};
use super::variants::Variant;
use super::{
    PLACEHOLDER, PREPASS_PLACEHOLDER, ShaderKey, ShaderKind, ShaderMaterial, ShaderVariants,
    UI_PLACEHOLDER, cull, run, run_prepass, run_ui, run_vertex,
};
use crate::asset::{AlphaKind, AssetKind, MaterialSpec, NO_ASSET};
use crate::command::{CommandHeader, apply};
use crate::error::AbyssError;
use crate::layout::FieldKind;
use crate::surface::SurfaceMaterial;
use crate::world::{AbyssWorld, WorldSetup};

const GLOW: &str = "import bevy_pbr::render::forward_io::VertexOutput;

// What the material holds, read by name.
struct Params {
    @color color: vec4<f32>,
    @default(0.5) roughness: f32,
    @default(2, 3) tiling: vec2<f32>,
    @default(-4) count: i32,
    from_world: mat4x4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var base_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var base_sampler: sampler;
@group(constants::MATERIAL_BIND_GROUP) @binding(5) var detail: texture_2d<f32>;
// @group(constants::MATERIAL_BIND_GROUP) @binding(3) var commented_out: texture_2d<f32>;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

/// Every value, at the offset WGSL's own layout rules put it, as naga lays it out.
#[test]
fn a_shader_s_values_are_where_wgsl_puts_them() {
    let read = layout::read(GLOW).unwrap();
    let at: Vec<(&str, u32, FieldKind, u32)> = read
        .params
        .iter()
        .map(|param| (param.name.as_str(), param.offset, param.kind, param.count))
        .collect();

    assert_eq!(
        at,
        [
            ("color", 0, FieldKind::F32, 4),
            ("roughness", 16, FieldKind::F32, 1),
            // A vec2 is aligned to eight, so it starts after the float's four and not at twenty.
            ("tiling", 24, FieldKind::F32, 2),
            ("count", 32, FieldKind::I32, 1),
            // A matrix is aligned to sixteen.
            ("from_world", 48, FieldKind::F32, 16),
        ]
    );
    assert_eq!(read.size, 112);
}

/// A value starts as its comment says, a color white, anything else zero.
#[test]
fn a_value_starts_as_its_comment_says() {
    let read = layout::read(GLOW).unwrap();
    let start = |name: &str| read.param(name).unwrap().start.clone();

    assert!(read.param("color").unwrap().color);
    assert!(!read.param("tiling").unwrap().color);
    assert_eq!(start("color"), [1.0f32.to_bits(); 4]);
    assert_eq!(start("roughness"), [0.5f32.to_bits()]);
    assert_eq!(start("tiling"), [2.0f32.to_bits(), 3.0f32.to_bits()]);
    assert_eq!(start("count"), [(-4i32) as u32]);
    assert_eq!(start("from_world"), [0; 16]);
}

/// A color is three or four floats the shader marks `@color`, whatever it is called: a name holding
/// `color` makes none.
#[test]
fn a_color_is_what_the_shader_marks_one() {
    let read = layout::read(
        "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    @color rim: vec3<f32>,
    @color tint: vec4<f32>,
    uv_color: vec2<f32>,
    base_color: vec4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.tint;
}
",
    )
    .unwrap();
    let color = |name: &str| read.param(name).unwrap().color;

    assert!(color("rim"));
    assert!(color("tint"));
    assert!(!color("uv_color"));
    assert!(!color("base_color"));
}

/// Textures are named by their bindings, commented-out ones are not there, and a sampler is not a
/// texture.
#[test]
fn a_shader_s_textures_are_named_by_their_bindings() {
    let read = layout::read(GLOW).unwrap();

    assert_eq!(
        read.textures,
        [Some("base_texture".to_owned()), None, Some("detail".to_owned()), None]
    );
    assert_eq!(read.texture("detail"), Some(2));
    assert_eq!(read.texture("base_sampler"), None);
}

/// A shader with no binding 0 takes no values, which is not a mistake; and a group that is not the
/// material's is somebody else's.
#[test]
fn a_shader_with_no_values_takes_none() {
    let unlit = "@group(0) @binding(0) var<uniform> view: View;\n\
                 @fragment fn fragment() -> @location(0) vec4<f32> { return vec4(1.0); }";

    let read = layout::read(unlit).unwrap();
    assert!(read.params.is_empty());
    assert_eq!(read.size, 0);

    let numbered = "struct P { a: f32 }\n@group(3) @binding(0) var<uniform> p: P;";
    assert_eq!(layout::read(numbered).unwrap().params.len(), 1, "group 3 is the material's");
}

/// What a shader cannot take is refused, saying which and why.
#[test]
fn what_a_shader_cannot_take_is_refused_by_name() {
    let refused = |source: &str| match layout::read(source) {
        Err(AbyssError::InvalidShader(why)) => why,
        other => panic!("{source} must be refused, not {other:?}"),
    };

    let storage = "struct P { a: f32 }\n@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<storage> p: P;";
    assert!(refused(storage).contains("var<uniform>"));

    let missing = "@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: Nowhere;";
    assert!(refused(missing).contains("Nowhere"));

    let array = "struct P { weights: array<vec4<f32>, 2> }\n\
                 @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;";
    assert!(refused(array).contains("weights"));

    let big = format!(
        "struct P {{ {} }}\n@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;",
        (0..5).map(|n| format!("m{n}: mat4x4<f32>,")).collect::<String>()
    );
    assert!(refused(&big).contains(&PARAMS_BYTES.to_string()), "five matrices are 320 bytes");

    let broken = "struct P { a: f32 b: f32 }\n@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;";
    assert!(refused(broken).contains("cannot be read"));
}

/// The layout crosses as JSON, which is how the C# side reads it.
#[test]
fn a_layout_is_written_for_the_other_side() {
    let json: serde_json::Value =
        serde_json::from_str(&layout::read(GLOW).unwrap().to_json()).unwrap();

    assert_eq!(json["size"], 112);
    assert_eq!(json["params"][2]["name"], "tiling");
    assert_eq!(json["params"][2]["offset"], 24);
    assert_eq!(json["params"][3]["kind"], FieldKind::I32 as u32);
    assert_eq!(json["params"][0]["color"], true);
    assert_eq!(json["textures"][2], "detail");
    assert!(json["textures"][1].is_null());
}

/// The material's shader replaces the placeholder its main pass draws, and nothing else: a prepass
/// keeps the shader it was given, which [`run_prepass`] decides.
#[test]
fn the_shader_runs_where_the_placeholder_is_and_only_there() {
    let shader = bevy_asset::uuid_handle!("0b9a8c7d-6e5f-4a3b-2c1d-0e9f8a7b6c5d");
    let key = ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind: ShaderKind::Mesh,
        prepass: false,
        vertex: false,
        particle: false,
        alpha: AlphaKind::Opaque,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
    };

    let mut main = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: PLACEHOLDER, ..Default::default() }),
        ..Default::default()
    };
    run(&mut main, &key);
    assert_eq!(main.fragment.unwrap().shader, shader);

    let prepass_shader = bevy_asset::uuid_handle!("1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f");
    let mut prepass = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: prepass_shader.clone(), ..Default::default() }),
        ..Default::default()
    };
    run(&mut prepass, &key);
    assert_eq!(prepass.fragment.unwrap().shader, prepass_shader);

    let mut depth_only = RenderPipelineDescriptor::default();
    run(&mut depth_only, &key);
    assert!(depth_only.fragment.is_none());
}

/// Where the placeholder was, the pipeline is given the variant its switches ask for - written
/// down, and the compiled one while compiled ones are used - and the material's key carries what
/// it draws its variants with.
#[test]
fn the_placeholder_is_given_the_variant_its_switches_ask_for() {
    use std::sync::Arc;

    use super::variants::{CompiledVariants, DrawnVariants};

    let text = bevy_asset::uuid_handle!("2d3e4f5a-6b7c-4d8e-9f0a-1b2c3d4e5f6a");
    let compiled = bevy_asset::uuid_handle!("3e4f5a6b-7c8d-4e9f-0a1b-2c3d4e5f6a7b");
    let drawn = Arc::new(DrawnVariants::default());
    let warm = Variant::parse("WARM").unwrap();
    let variants = ShaderVariants::new(
        Some(drawn.clone()),
        Some(Arc::new(CompiledVariants::new(
            "glow.wgsl",
            std::collections::HashMap::from([(warm.clone(), compiled.clone())]),
        ))),
    );

    let mut material = ShaderMaterial::new(text.clone(), &layout::read(GLOW).unwrap());
    material.variants = variants.clone();
    let key = ShaderKey::from(&material);
    assert_eq!(
        key,
        ShaderKey {
            shader: text,
            variants,
            kind: ShaderKind::Mesh,
            prepass: false,
            vertex: false,
            particle: false,
            alpha: AlphaKind::Opaque,
            double_sided: false,
            mirrored: false,
            default_prepass: None,
        }
    );

    let mut main = RenderPipelineDescriptor {
        fragment: Some(FragmentState {
            shader: PLACEHOLDER,
            shader_defs: warm.defs().to_vec(),
            ..Default::default()
        }),
        ..Default::default()
    };
    run(&mut main, &key);

    assert_eq!(main.fragment.unwrap().shader, compiled);
    assert_eq!(drawn.take(), vec![warm]);
}

/// The shader a prepass placeholder becomes for a material key, or none: asked for to write normals
/// and the rest (`PREPASS_FRAGMENT`), with the switches `words`, or only to discard.
fn prepass_of(key: &ShaderKey, words: &str) -> Option<bevy_asset::Handle<bevy_shader::Shader>> {
    let mut prepass = RenderPipelineDescriptor {
        fragment: Some(FragmentState {
            shader: PREPASS_PLACEHOLDER,
            shader_defs: Variant::parse(words).unwrap().defs().to_vec(),
            ..Default::default()
        }),
        ..Default::default()
    };
    run_prepass(&mut prepass, key);
    prepass.fragment.map(|fragment| fragment.shader)
}

/// A cut-out mesh's prepass - its depth, and its shadows - runs its own shader where the shader
/// draws one, and every other's Bevy's where it writes something and none where it would only
/// discard; a fragment that is not the placeholder, or none, is left as it is.
#[test]
fn a_cut_out_material_s_shadow_runs_its_own_shader() {
    let shader = bevy_asset::uuid_handle!("4f5a6b7c-8d9e-4f0a-1b2c-3d4e5f6a7b8c");
    let bevy = bevy_asset::uuid_handle!("5a6b7c8d-9e0f-4a1b-2c3d-4e5f6a7b8c9d");
    let key = |alpha, kind, particle| ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind,
        prepass: true,
        vertex: false,
        particle,
        alpha,
        double_sided: false,
        mirrored: false,
        default_prepass: Some(bevy.clone()),
    };
    let cut_out = key(AlphaKind::Mask, ShaderKind::Mesh, false);

    for words in ["PREPASS_PIPELINE MAY_DISCARD", "PREPASS_PIPELINE MAY_DISCARD PREPASS_FRAGMENT"] {
        assert_eq!(prepass_of(&cut_out, words), Some(shader.clone()), "{words}");
    }

    let others = [
        (key(AlphaKind::Opaque, ShaderKind::Mesh, false), "opaque"),
        (key(AlphaKind::Blend, ShaderKind::Mesh, false), "blended"),
        (key(AlphaKind::AlphaToCoverage, ShaderKind::Mesh, false), "to coverage"),
        (key(AlphaKind::Add, ShaderKind::Mesh, false), "added"),
        (key(AlphaKind::Mask, ShaderKind::Mesh, true), "a particle"),
        (key(AlphaKind::Mask, ShaderKind::Ui, false), "a UI element"),
        (ShaderKey { prepass: false, ..cut_out.clone() }, "a shader drawing no prepass"),
    ];
    for (other, what) in &others {
        assert_eq!(prepass_of(other, "MAY_DISCARD"), None, "{what} only discarding");
        assert_eq!(prepass_of(other, "MAY_DISCARD PREPASS_FRAGMENT"), Some(bevy.clone()), "{what}");
    }
    assert_eq!(
        prepass_of(&ShaderKey { default_prepass: None, ..others[0].0.clone() }, "PREPASS_FRAGMENT"),
        Some(PREPASS_PLACEHOLDER),
        "a world with no renderer has none to give"
    );

    let other = bevy_asset::uuid_handle!("6b7c8d9e-0f1a-4b2c-3d4e-5f6a7b8c9d0e");
    let mut given = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: other.clone(), ..Default::default() }),
        ..Default::default()
    };
    run_prepass(&mut given, &key(AlphaKind::Opaque, ShaderKind::Mesh, false));
    assert_eq!(given.fragment.unwrap().shader, other);

    let mut depth_only = RenderPipelineDescriptor::default();
    run_prepass(&mut depth_only, &cut_out);
    assert!(depth_only.fragment.is_none());
}

/// A cut-out material's prepass draws the variant its switches ask for, and a built game with none
/// compiled for them draws it as it would an opaque one's.
#[test]
fn a_cut_out_material_s_shadow_is_drawn_from_compiled_variants_too() {
    use std::sync::Arc;

    use super::variants::CompiledVariants;

    let text = bevy_asset::uuid_handle!("7c8d9e0f-1a2b-4c3d-4e5f-6a7b8c9d0e1f");
    let compiled = bevy_asset::uuid_handle!("8d9e0f1a-2b3c-4d4e-5f6a-7b8c9d0e1f2a");
    let bevy = bevy_asset::uuid_handle!("9e0f1a2b-3c4d-4e5f-6a7b-8c9d0e1f2a3b");
    let shadow = Variant::parse("MAY_DISCARD PREPASS_PIPELINE").unwrap();
    let key = ShaderKey {
        shader: text,
        variants: ShaderVariants::new(
            None,
            Some(Arc::new(CompiledVariants::new(
                "leaves.wgsl",
                std::collections::HashMap::from([(shadow, compiled.clone())]),
            ))),
        ),
        kind: ShaderKind::Mesh,
        prepass: true,
        vertex: false,
        particle: false,
        alpha: AlphaKind::Mask,
        double_sided: false,
        mirrored: false,
        default_prepass: Some(bevy.clone()),
    };

    assert_eq!(prepass_of(&key, "MAY_DISCARD PREPASS_PIPELINE"), Some(compiled));
    assert_eq!(prepass_of(&key, "MAY_DISCARD PREPASS_PIPELINE WARM"), None, "none compiled");
    assert_eq!(
        prepass_of(&key, "MAY_DISCARD PREPASS_PIPELINE PREPASS_FRAGMENT"),
        Some(bevy),
        "nor for normals"
    );
}

/// What a shader's text says it draws: its prepass where it says `PREPASS_PIPELINE` outside a
/// comment, and a pack keeps it.
#[test]
fn a_shader_says_whether_it_draws_its_prepass() {
    let lit = format!("{GLOW}\n@if(PREPASS_PIPELINE)\nconst PREPASS: u32 = 1u;\n");
    let commented = format!("// PREPASS_PIPELINE is not asked for here\n{GLOW}");
    assert!(layout::read(&lit).unwrap().prepass);
    assert!(!layout::read(&commented).unwrap().prepass);
    assert!(!layout::read(GLOW).unwrap().prepass);

    let packed = |source: &str| {
        let entry = crate::pack::layout_entry(&layout::read(source).unwrap());
        crate::pack::layout_of("shaders/x.wgsl", &entry).unwrap().prepass
    };
    assert_eq!((packed(&lit), packed(GLOW)), (true, false));

    let material = ShaderMaterial::new(Default::default(), &layout::read(&lit).unwrap());
    assert!(ShaderKey::from(&material).prepass);
}

/// A double-sided material's pipelines cull nothing, whichever pass they draw, and every other's
/// keep what Bevy gave them.
#[test]
fn a_double_sided_material_culls_nothing() {
    let shader = bevy_asset::uuid_handle!("0a1b2c3d-4e5f-4a6b-7c8d-9e0f1a2b3c4d");
    let key = |double_sided| ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind: ShaderKind::Mesh,
        prepass: false,
        vertex: false,
        particle: false,
        alpha: AlphaKind::Opaque,
        double_sided,
        mirrored: false,
        default_prepass: None,
    };
    let culled = || {
        let mut descriptor = RenderPipelineDescriptor::default();
        descriptor.primitive.cull_mode = Some(bevy_render::render_resource::Face::Back);
        descriptor
    };

    let mut both = culled();
    cull(&mut both, &key(true));
    assert_eq!(both.primitive.cull_mode, None);

    let mut one = culled();
    cull(&mut one, &key(false));
    assert_eq!(one.primitive.cull_mode, Some(bevy_render::render_resource::Face::Back));

    let mut material = ShaderMaterial::new(Default::default(), &layout::read(GLOW).unwrap());
    assert!(!ShaderKey::from(&material).double_sided, "as it starts");
    material.double_sided = true;
    assert!(ShaderKey::from(&material).double_sided);
}

/// The renderer's copy for a mirrored mesh culls the other face in each pass, and a double-sided
/// one's culls neither; see `crate::mirror`.
#[test]
fn a_mirrored_materials_pipelines_cull_the_other_face() {
    use bevy_render::render_resource::Face;

    let material = ShaderMaterial::new(Default::default(), &layout::read(GLOW).unwrap());
    let copy = ShaderMaterial { mirrored: true, ..material.clone() };
    assert_ne!(
        ShaderKey::from(&copy),
        ShaderKey::from(&material),
        "drawn with pipelines of its own"
    );

    for (culled, double_sided, made) in [
        (Some(Face::Back), false, Some(Face::Front)),
        (Some(Face::Front), false, Some(Face::Back)),
        (Some(Face::Back), true, None),
    ] {
        let mut descriptor = RenderPipelineDescriptor::default();
        descriptor.primitive.cull_mode = culled;
        cull(&mut descriptor, &ShaderKey::from(&ShaderMaterial { double_sided, ..copy.clone() }));
        assert_eq!(descriptor.primitive.cull_mode, made, "{culled:?} {double_sided}");
    }
}

/// The vertex shader a pipeline runs for a material key: its own in place of Bevy's where its
/// shader has one, as `specialize` asks with the switches `words`.
fn vertex_of(key: &ShaderKey, words: &str) -> bevy_asset::Handle<bevy_shader::Shader> {
    let bevy = bevy_asset::uuid_handle!("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    let mut descriptor = RenderPipelineDescriptor::default();
    descriptor.vertex.shader = bevy;
    descriptor.vertex.shader_defs = Variant::parse(words).unwrap().defs().to_vec();
    run_vertex(&mut descriptor, key);
    descriptor.vertex.shader
}

/// A shader with a vertex stage of its own draws every main pass's, and its prepasses' where it
/// answers PREPASS_PIPELINE; Bevy's stays everywhere else: a shader without one, a UI element's,
/// a particle's, whose squares the particles' own placing puts.
#[test]
fn a_shader_with_a_vertex_stage_places_the_mesh_s_corners() {
    let shader = bevy_asset::uuid_handle!("2b3c4d5e-6f7a-4b8c-9d0e-1f2a3b4c5d6e");
    let bevy = bevy_asset::uuid_handle!("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");
    let key = |vertex, prepass, kind, particle| ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind,
        prepass,
        vertex,
        particle,
        alpha: AlphaKind::Opaque,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
    };

    let waves = key(true, false, ShaderKind::Mesh, false);
    assert_eq!(vertex_of(&waves, "MATERIAL_BIND_GROUP=3u"), shader, "the main pass");
    assert_eq!(vertex_of(&waves, "PREPASS_PIPELINE"), bevy, "a prepass it does not answer");

    let shadowed = key(true, true, ShaderKind::Mesh, false);
    assert_eq!(vertex_of(&shadowed, "PREPASS_PIPELINE"), shader, "a prepass it answers");
    assert_eq!(vertex_of(&shadowed, "MATERIAL_BIND_GROUP=3u"), shader);

    for (other, what) in [
        (key(false, true, ShaderKind::Mesh, false), "no vertex stage"),
        (key(true, true, ShaderKind::Ui, false), "a UI element"),
        (key(true, true, ShaderKind::Mesh, true), "a particle"),
    ] {
        assert_eq!(vertex_of(&other, "MATERIAL_BIND_GROUP=3u"), bevy, "{what}");
    }
}

/// A vertex stage is drawn from compiled variants as a fragment is, Bevy's left where none was
/// compiled for its switches.
#[test]
fn a_vertex_stage_is_drawn_from_compiled_variants_too() {
    use std::sync::Arc;

    use super::variants::CompiledVariants;

    let text = bevy_asset::uuid_handle!("3c4d5e6f-7a8b-4c9d-0e1f-2a3b4c5d6e7f");
    let compiled = bevy_asset::uuid_handle!("4d5e6f7a-8b9c-4d0e-1f2a-3b4c5d6e7f8a");
    let warm = Variant::parse("MATERIAL_BIND_GROUP=3u WARM").unwrap();
    let key = ShaderKey {
        shader: text,
        variants: ShaderVariants::new(
            None,
            Some(Arc::new(CompiledVariants::new(
                "waves.wgsl",
                std::collections::HashMap::from([(warm, compiled.clone())]),
            ))),
        ),
        kind: ShaderKind::Mesh,
        prepass: false,
        vertex: true,
        particle: false,
        alpha: AlphaKind::Opaque,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
    };

    assert_eq!(vertex_of(&key, "MATERIAL_BIND_GROUP=3u WARM"), compiled);
    assert_eq!(
        vertex_of(&key, "MATERIAL_BIND_GROUP=3u"),
        bevy_asset::uuid_handle!("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d"),
        "none compiled"
    );
}

/// What a shader's text says of its vertex stage: one where it says `@vertex` outside a comment,
/// kept by a pack, and none for a pack made before.
#[test]
fn a_shader_says_whether_it_has_a_vertex_stage() {
    let waves = format!(
        "{GLOW}
@vertex
fn vertex() -> @builtin(position) vec4<f32> {{ return vec4(0.0); }}
"
    );
    let commented = format!(
        "// @vertex comes later
{GLOW}"
    );
    assert!(layout::read(&waves).unwrap().vertex);
    assert!(!layout::read(&commented).unwrap().vertex);
    assert!(!layout::read(GLOW).unwrap().vertex);

    let entry = crate::pack::layout_entry(&layout::read(&waves).unwrap());
    assert!(crate::pack::layout_of("shaders/x.wgsl", &entry).unwrap().vertex);
    let before = br#"{"size": 0, "params": [], "textures": []}"#;
    assert!(!crate::pack::layout_of("shaders/x.wgsl", before).unwrap().vertex);

    let material = ShaderMaterial::new(Default::default(), &layout::read(&waves).unwrap());
    assert!(ShaderKey::from(&material).vertex);
}

/// A material is drawn as its transparency says, and a particle's premultiplied while it says opaque.
#[test]
fn a_material_is_blended_as_its_transparency_says() {
    use bevy_material::AlphaMode;
    use bevy_pbr::Material;

    let mut material = ShaderMaterial::new(Default::default(), &layout::read(GLOW).unwrap());
    assert_eq!(material.alpha_mode(), AlphaMode::Opaque, "as it starts");

    material.alpha = AlphaKind::Mask;
    assert!(matches!(material.alpha_mode(), AlphaMode::Mask(_)));
    material.alpha = AlphaKind::Blend;
    assert_eq!(material.alpha_mode(), AlphaMode::Blend);
    assert_eq!(ShaderKey::from(&material).alpha, AlphaKind::Blend, "its pipelines' key says too");

    material.particle = true;
    assert_eq!(material.alpha_mode(), AlphaMode::Blend, "a particle's as its material says");
    material.alpha = AlphaKind::Mask;
    assert!(matches!(material.alpha_mode(), AlphaMode::Mask(_)), "cut out, writing its depth");
    material.alpha = AlphaKind::Opaque;
    assert_eq!(material.alpha_mode(), AlphaMode::Premultiplied, "and opaque, premultiplied");
}

/// A UI element's shader: what Bevy gives a UI material, and a fill to set.
const FILL: &str = "import bevy_ui_render::ui_vertex_output::UiVertexOutput;

struct Params {
    @color color: vec4<f32>,
    @default(1) fill: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

/// A shader says what it draws by what it imports: a UI element's where it imports what Bevy gives
/// one, outside a comment, and a mesh's otherwise; and the other side is told.
#[test]
fn a_shader_says_what_it_draws() {
    assert_eq!(ShaderKind::of(GLOW), ShaderKind::Mesh);
    assert_eq!(ShaderKind::of(FILL), ShaderKind::Ui);
    assert_eq!(
        ShaderKind::of("// import bevy_ui_render::ui_vertex_output::UiVertexOutput;\n"),
        ShaderKind::Mesh,
        "a comment imports nothing"
    );
    assert_eq!(
        ShaderKind::of("/* a /* b */ import bevy_ui_render::ui_vertex_output */\n"),
        ShaderKind::Mesh,
        "a comment nested in one ends inside it"
    );
    assert_eq!(layout::read(FILL).unwrap().kind, ShaderKind::Ui);
    assert_eq!(layout::read(GLOW).unwrap().kind, ShaderKind::Mesh);

    let json = |source: &str| -> serde_json::Value {
        serde_json::from_str(&layout::read(source).unwrap().to_json()).unwrap()
    };
    assert_eq!(
        (json(FILL)["draws"].as_str(), json(GLOW)["draws"].as_str()),
        (Some("ui"), Some("mesh"))
    );
    assert_eq!(
        (ShaderKind::named("ui"), ShaderKind::named("mesh"), ShaderKind::named("surface")),
        (Some(ShaderKind::Ui), Some(ShaderKind::Mesh), None)
    );

    // A pack's layout says what it draws, and one made before shaders drew UI drew meshes.
    let packed = |draws: &str| {
        crate::pack::layout_of(
            "shaders/x.wgsl",
            format!(r#"{{"size": 0, "params": [], "textures": []{draws}}}"#).as_bytes(),
        )
        .unwrap()
        .kind
    };
    assert_eq!((packed(r#", "draws": "ui""#), packed("")), (ShaderKind::Ui, ShaderKind::Mesh));
}

/// A UI material's pipeline is told the group its values are in, and its shader replaces the UI's
/// placeholder - compiled, or the UI's placeholder where nothing was - where it is a UI element's;
/// a mesh's shader is left as the placeholder there, and a UI element's in a mesh's pipeline.
#[test]
fn a_ui_material_runs_its_shader_in_the_ui_s_pipeline_alone() {
    use std::sync::Arc;

    use super::variants::CompiledVariants;

    let shader = bevy_asset::uuid_handle!("4f5a6b7c-8d9e-4f0a-1b2c-3d4e5f6a7b8c");
    let key = |kind| ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind,
        prepass: false,
        vertex: false,
        particle: false,
        alpha: AlphaKind::Opaque,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
    };
    let group = bevy_shader::ShaderDefVal::UInt("MATERIAL_BIND_GROUP".into(), 1);
    let ui = || RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: UI_PLACEHOLDER, ..Default::default() }),
        ..Default::default()
    };

    let mut drawn = ui();
    run_ui(&mut drawn, &key(ShaderKind::Ui));
    assert!(drawn.vertex.shader_defs.contains(&group));
    let fragment = drawn.fragment.unwrap();
    assert_eq!(fragment.shader, shader);
    assert!(fragment.shader_defs.contains(&group));

    let mut meshes = ui();
    run_ui(&mut meshes, &key(ShaderKind::Mesh));
    assert_eq!(meshes.fragment.unwrap().shader, UI_PLACEHOLDER, "a mesh's shader in the UI's");

    let mut mesh = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: PLACEHOLDER, ..Default::default() }),
        ..Default::default()
    };
    run(&mut mesh, &key(ShaderKind::Ui));
    assert_eq!(mesh.fragment.unwrap().shader, PLACEHOLDER, "a UI element's in a mesh's");

    // Compiled ones used, and none compiled: the UI's own placeholder, and a packed shader's own
    // handle - a mesh's placeholder - never.
    let none = ShaderVariants::new(
        None,
        Some(Arc::new(CompiledVariants::new("fill.wgsl", std::collections::HashMap::new()))),
    );
    let mut missing = ui();
    run_ui(
        &mut missing,
        &ShaderKey {
            shader: shader.clone(),
            variants: none,
            kind: ShaderKind::Ui,
            prepass: false,
            vertex: false,
            particle: false,
            alpha: AlphaKind::Opaque,
            double_sided: false,
            mirrored: false,
            default_prepass: None,
        },
    );
    assert_eq!(missing.fragment.unwrap().shader, UI_PLACEHOLDER);
    let mut packed = ui();
    run_ui(
        &mut packed,
        &ShaderKey {
            shader: PLACEHOLDER,
            variants: ShaderVariants::default(),
            kind: ShaderKind::Ui,
            prepass: false,
            vertex: false,
            particle: false,
            alpha: AlphaKind::Opaque,
            double_sided: false,
            mirrored: false,
            default_prepass: None,
        },
    );
    assert_eq!(packed.fragment.unwrap().shader, UI_PLACEHOLDER);
}

/// A UI element is drawn with a material running a shader by a `MaterialNode`, the mesh's material
/// taken away, a UI shader's material saying it draws one and given without a word; one running
/// Bevy's own surface is refused; and one running a shader of the other kind is given, and said in
/// the log to draw magenta - as a UI shader's given to a mesh is.
#[test]
fn a_ui_element_is_drawn_with_a_shader_s_material() {
    use bevy_ui_render::ui_material::MaterialNode;

    let (mut world, _root) = project("ui-element", &[("fill.wgsl", FILL), ("glow.wgsl", GLOW)]);
    let fill = world.load_shader("fill.wgsl").unwrap();
    let glow = world.load_shader("glow.wgsl").unwrap();
    let shaded = world.create_shader_material(fill).unwrap();
    let meshes = world.create_shader_material(glow).unwrap();
    let standard = world.create_material(&MaterialSpec::default()).unwrap();
    let element = world
        .bevy_world_mut()
        .spawn((
            bevy_ui::Node::default(),
            bevy_ecs::name::Name::new("Fill"),
            MeshMaterial3d::<SurfaceMaterial>::default(),
        ))
        .id();
    let give = |world: &mut AbyssWorld, entity: bevy_ecs::entity::Entity, material: u64| {
        let mut data = entity.to_bits().to_ne_bytes().to_vec();
        data.extend_from_slice(&material.to_ne_bytes());
        let headers = [CommandHeader { kind: 7, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one entity id and one material id.
        unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.map(|_| true)
    };
    // What the log has said since `mark`.
    let said_since = |mark| {
        let mut said = Vec::new();
        let mut after = mark;
        while let Some((sequence, message)) =
            crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
        {
            said.push(message);
            after = sequence;
        }
        said
    };

    let quiet = crate::log::latest();
    assert_eq!(give(&mut world, element, shaded), Ok(true));
    let node = world.bevy_world().get::<MaterialNode<ShaderMaterial>>(element).unwrap().0.clone();
    assert_eq!(world.assets().shaded_id(&node), Some(shaded));
    assert_eq!(world.material_of(element), Some(shaded));
    assert!(world.bevy_world().get::<MeshMaterial3d<ShaderMaterial>>(element).is_none());
    assert!(world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(element).is_none());
    let made = world.bevy_world().resource::<bevy_asset::Assets<ShaderMaterial>>();
    assert_eq!(made.get(&node).map(|material| material.kind), Some(ShaderKind::Ui));
    let said = said_since(quiet);
    assert!(!said.iter().any(|message| message.contains("'Fill' draws it magenta")), "{said:?}");

    assert!(matches!(give(&mut world, element, standard), Err(AbyssError::InvalidMaterial(_))));
    assert_eq!(world.material_of(element), Some(shaded), "kept");

    let mark = crate::log::latest();
    assert_eq!(give(&mut world, element, meshes), Ok(true));
    assert_eq!(world.material_of(element), Some(meshes));
    let said = said_since(mark);
    assert!(
        said.iter().any(|message| message.contains("a mesh's shader, so 'Fill' draws it magenta")),
        "{said:?}"
    );

    let rock = world.bevy_world_mut().spawn(bevy_ecs::name::Name::new("Rock")).id();
    let mark = crate::log::latest();
    assert_eq!(give(&mut world, rock, shaded), Ok(true));
    assert_eq!(world.material_of(rock), Some(shaded));
    let said = said_since(mark);
    assert!(
        said.iter().any(|message| message.contains("a UI shader, so 'Rock' draws it magenta")),
        "{said:?}"
    );
}

/// A world reading files from a project folder of its own: `assets`, and `shaders` beside it.
fn project(name: &str, shaders: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-shading-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).expect("a temp directory");
    std::fs::create_dir_all(root.join("shaders")).expect("a temp directory");

    for (file, text) in shaders {
        std::fs::write(root.join("shaders").join(file), text).expect("the fixture");
    }

    let assets = root.join("assets");
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

fn floats(world: &AbyssWorld, material: u64, name: &str) -> Vec<f32> {
    world.get_value(material, name).unwrap().into_iter().map(f32::from_bits).collect()
}

/// A shader importing files of the game's has them read with it, found by the module each one's
/// path makes it, and the files those import; one never imported is not read, and a shader read
/// again importing another reads that one too. Bevy draws a shader only once it holds every
/// import it uses.
#[test]
fn a_shader_s_imports_of_the_game_s_files_are_read_with_it() {
    const RIM: &str = "import package::fresnel;

fn rim_light(x: f32) -> f32 {
    return fresnel::fresnel(x);
}
";
    const FRESNEL: &str = "fn fresnel(x: f32) -> f32 {
    return x * x;
}
";
    const PULSE: &str = "fn pulse(x: f32) -> f32 {
    return x;
}
";
    let lit = PLAIN.replace("struct Params", "import package::rim;\n\nstruct Params").replace(
        "} @else {\n        return params.color;",
        "} @else {\n        return params.color * rim::rim_light(1.0);",
    );
    let (mut world, root) = project(
        "imports",
        &[("lit.wgsl", &lit), ("rim.wgsl", RIM), ("fresnel.wgsl", FRESNEL), ("pulse.wgsl", PULSE)],
    );
    let held = |world: &AbyssWorld| {
        let mut names: Vec<String> = world
            .bevy_world()
            .resource::<Assets<bevy_shader::Shader>>()
            .iter()
            .filter_map(|(_, shader)| match &shader.import_path {
                bevy_shader::ShaderImport::AssetPath(module) if module != "/lit" => {
                    Some(module.clone())
                }
                _ => None,
            })
            .collect();
        names.sort();
        names
    };

    world.load_shader("lit.wgsl").unwrap();
    assert_eq!(held(&world), ["/fresnel", "/rim"]);

    let more = lit
        .replace("import package::rim;", "import package::rim;\nimport package::pulse;")
        .replace("rim::rim_light(1.0)", "rim::rim_light(pulse::pulse(1.0))");
    assert_ne!(more, lit);
    std::fs::write(root.join("shaders").join("lit.wgsl"), more).unwrap();
    assert!(world.reload_shader("lit.wgsl").unwrap());
    assert_eq!(held(&world), ["/fresnel", "/pulse", "/rim"]);
}

/// A file of the game's that a shader imports stays while the shader does, though Stop lets go of
/// everything the game read: Bevy keeps a shader its pipelines were made with, the next Play is
/// given that shader again with nothing of it read, and an import let go of would leave it waiting
/// silently for a module Bevy no longer holds, drawn nowhere from the second Play on. It goes with
/// the shader, once nothing else holds that.
#[test]
fn a_shader_s_imports_stay_while_it_does() {
    const SHINE: &str = "fn shine(x: f32) -> f32 {
    return x;
}
";
    let lit = PLAIN.replace("struct Params", "import package::shine;\n\nstruct Params").replace(
        "} @else {\n        return params.color;",
        "} @else {\n        return params.color * shine::shine(1.0);",
    );
    let (mut world, _root) = project("imports-kept", &[("lit.wgsl", &lit), ("shine.wgsl", SHINE)]);
    let held = |world: &AbyssWorld| {
        world.bevy_world().resource::<Assets<bevy_shader::Shader>>().iter().any(|(_, shader)| {
            shader.import_path == bevy_shader::ShaderImport::AssetPath("/shine".into())
        })
    };
    let frames = |world: &mut AbyssWorld| {
        for _ in 0..3 {
            world.tick();
            world.update_bevy().unwrap();
        }
    };

    let mut played = world.snapshot(&[]).unwrap();
    let shader = world.load_shader("lit.wgsl").unwrap();
    // What Bevy's pipelines keep of a shader they were made with.
    let pipelines = world.assets().shader_handle(shader).unwrap();
    world.restore(&mut played).unwrap();
    frames(&mut world);

    assert!(held(&world), "kept while the shader is");
    assert_eq!(world.load_shader("lit.wgsl").unwrap(), shader, "the same shader, played again");

    world.release_asset(shader).unwrap();
    drop(pipelines);
    frames(&mut world);
    assert!(!held(&world), "let go of with the shader");
}

/// A shader is read from the `shaders` folder beside the assets, once for one file.
#[test]
fn a_shader_is_read_from_the_folder_beside_the_assets() {
    let (mut world, _root) = project("read", &[("glow.wgsl", GLOW)]);

    let shader = world.load_shader("glow.wgsl").unwrap();

    assert_eq!(AssetKind::of(shader), Some(AssetKind::Shader));
    assert_eq!(world.load_shader("glow.wgsl").unwrap(), shader, "one file, one id");
    assert_eq!(world.asset_path(shader).unwrap(), "glow.wgsl");
    assert_eq!(world.asset_state(shader).unwrap(), crate::asset::AssetState::Loaded);
    assert!(world.shader_layout_json(shader).unwrap().contains("roughness"));

    let shaders = world.bevy_world().resource::<Assets<bevy_shader::Shader>>();
    assert!(shaders.contains(&world.assets().shader_handle(shader).unwrap()));

    assert!(matches!(world.load_shader("missing.wgsl"), Err(AbyssError::InvalidShader(_))));
    assert!(matches!(world.load_shader("../assets/x.wgsl"), Err(AbyssError::InvalidAssetPath(_))));
}

/// A material running a shader starts as the shader says, and its values are set and read by name.
#[test]
fn a_material_s_values_are_set_and_read_by_name() {
    let (mut world, _root) = project("values", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();

    let material = world.create_shader_material(shader).unwrap();

    assert_eq!(AssetKind::of(material), Some(AssetKind::ShaderMaterial));
    assert_eq!(world.shader_of(material).unwrap(), Some(shader));
    assert_eq!(floats(&world, material, "color"), [1.0; 4]);
    assert_eq!(floats(&world, material, "roughness"), [0.5]);

    world.set_value(material, "tiling", &[7.0f32.to_bits(), 8.0f32.to_bits()]).unwrap();
    world.set_value(material, "count", &[(-9i32) as u32]).unwrap();

    assert_eq!(floats(&world, material, "tiling"), [7.0, 8.0]);
    assert_eq!(world.get_value(material, "count").unwrap(), [(-9i32) as u32]);
    assert_eq!(floats(&world, material, "roughness"), [0.5], "its neighbors as they were");

    // What Bevy draws with: the words at the offsets the shader's struct has them.
    let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
    let drawn = materials.get(&world.assets().shaded_handle(material).unwrap()).unwrap();
    assert_eq!(
        drawn.values[1][2],
        7.0f32.to_bits(),
        "tiling.x is the third word of the second vector"
    );
    assert_eq!(drawn.values[2][0], (-9i32) as u32, "count is the first word of the third");

    let Err(AbyssError::InvalidMaterial(why)) = world.set_value(material, "speed", &[0]) else {
        panic!("a name the shader does not take is refused");
    };
    assert!(why.contains("glow.wgsl") && why.contains("`roughness`"), "{why}");
    assert!(matches!(
        world.set_value(material, "tiling", &[0]),
        Err(AbyssError::InvalidMaterial(_))
    ));
}

/// Bevy's own surface is described by a spec and a shader's material by its shader's names: a shader's has no
/// spec, and Bevy's takes only its own names, those of `Shaders.Standard`, refusing a shader's.
#[test]
fn a_shader_s_material_has_no_spec_and_bevy_s_has_only_its_own_names() {
    let (mut world, _root) = project("kinds", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let shaded = world.create_shader_material(shader).unwrap();
    let standard = world.create_material(&MaterialSpec::default()).unwrap();

    let Err(AbyssError::InvalidMaterial(why)) = world.material_spec(shaded) else {
        panic!("a shader's material has no spec");
    };
    assert!(why.contains("glow.wgsl"), "{why}");
    assert!(matches!(
        world.update_material(shaded, &MaterialSpec::default()),
        Err(AbyssError::InvalidMaterial(_))
    ));
    assert!(matches!(
        world.set_value(standard, "speed", &[0]),
        Err(AbyssError::InvalidMaterial(_))
    ));
    world.set_value(standard, "color", &[0; 4]).unwrap();
    assert_eq!(world.shader_of(standard).unwrap(), None);
    assert!(matches!(world.create_shader_material(standard), Err(AbyssError::AssetNotFound(_))));
}

/// A shader's material starts opaque and is drawn as it is told from then on, a copy of it too;
/// Bevy's own surface says its own in its spec, and is refused.
#[test]
fn a_shader_s_material_is_told_how_it_blends() {
    let (mut world, _root) = project("alpha", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let material = world.create_shader_material(shader).unwrap();
    assert_eq!(world.shader_alpha(material).unwrap(), AlphaKind::Opaque);

    world.set_shader_alpha(material, AlphaKind::Mask).unwrap();
    assert_eq!(world.shader_alpha(material).unwrap(), AlphaKind::Mask);
    let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
    let drawn = materials.get(&world.assets().shaded_handle(material).unwrap()).unwrap();
    assert_eq!(drawn.alpha, AlphaKind::Mask, "what Bevy draws with");

    let copy = world.copy_material(material).unwrap();
    assert_eq!(world.shader_alpha(copy).unwrap(), AlphaKind::Mask);
    world.set_shader_alpha(copy, AlphaKind::Blend).unwrap();
    assert_eq!(world.shader_alpha(material).unwrap(), AlphaKind::Mask, "the copy is its own");

    assert!(!world.shader_double_sided(material).unwrap());
    world.set_shader_double_sided(material, true).unwrap();
    assert!(world.shader_double_sided(material).unwrap());
    let sided = world.copy_material(material).unwrap();
    assert!(world.shader_double_sided(sided).unwrap(), "a copy keeps it");

    let standard = world.create_material(&MaterialSpec::default()).unwrap();
    assert!(matches!(
        world.set_shader_alpha(standard, AlphaKind::Blend),
        Err(AbyssError::InvalidMaterial(_))
    ));
    assert!(matches!(world.shader_alpha(standard), Err(AbyssError::InvalidMaterial(_))));
    assert!(matches!(
        world.set_shader_double_sided(standard, true),
        Err(AbyssError::InvalidMaterial(_))
    ));
}

/// A texture is given by the name the shader binds it by, and taken away with no asset.
#[test]
fn a_texture_is_given_by_name() {
    let (mut world, _root) = project("textures", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let material = world.create_shader_material(shader).unwrap();
    let image = world.create_image(1, 1, &[1, 2, 3, 255], crate::asset::ImageColor::Srgb).unwrap();

    world.set_texture(material, "detail", image).unwrap();

    let drawn = |world: &AbyssWorld| {
        let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
        materials.get(&world.assets().shaded_handle(material).unwrap()).unwrap().texture_2.clone()
    };
    assert_eq!(drawn(&world), Some(world.assets().image(image).unwrap()));

    world.set_texture(material, "detail", NO_ASSET).unwrap();
    assert_eq!(drawn(&world), None);

    let Err(AbyssError::InvalidMaterial(why)) = world.set_texture(material, "nope", image) else {
        panic!("a texture the shader does not bind is refused");
    };
    assert!(why.contains("`base_texture` and `detail`"), "{why}");
}

/// An entity given a shader's material is drawn with that and not with Bevy's own, and the other
/// way round, given a material alone or with a mesh; it is read back as the id it was given.
#[test]
fn an_entity_is_drawn_with_one_material_or_the_other() {
    let (mut world, _root) = project("entity", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let shaded = world.create_shader_material(shader).unwrap();
    let standard = world.create_material(&MaterialSpec::default()).unwrap();
    let mesh = world.mesh_by_name("Cube").unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entity = world.spawn_batch(&[transform], 1).unwrap()[0];

    let give = |world: &mut AbyssWorld, kind: u32, assets: &[u64]| {
        let mut data = entity.to_bits().to_ne_bytes().to_vec();
        for asset in assets {
            data.extend_from_slice(&asset.to_ne_bytes());
        }
        let headers = [CommandHeader { kind, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one entity id and the asset ids the kind takes.
        unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.unwrap();
    };

    give(&mut world, 6, &[mesh, shaded]);
    assert_eq!(world.mesh_of(entity), Some((mesh, shaded)));
    assert!(world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(entity).is_none());

    give(&mut world, 7, &[standard]);
    assert_eq!(world.material_of(entity), Some(standard));
    assert!(
        world.bevy_world().get::<MeshMaterial3d<ShaderMaterial>>(entity).is_none(),
        "one or the other"
    );

    give(&mut world, 7, &[shaded]);
    assert_eq!(world.material_of(entity), Some(shaded));
    assert!(world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(entity).is_none());

    // Given again with its mesh, a material of the other kind takes the one it had away, either way.
    give(&mut world, 6, &[mesh, standard]);
    assert_eq!(world.mesh_of(entity), Some((mesh, standard)));
    assert!(world.bevy_world().get::<MeshMaterial3d<ShaderMaterial>>(entity).is_none());

    give(&mut world, 6, &[mesh, shaded]);
    assert_eq!(world.mesh_of(entity), Some((mesh, shaded)));
    assert!(world.bevy_world().get::<MeshMaterial3d<SurfaceMaterial>>(entity).is_none());
}

/// A copy of a shader's material runs the same shader and keeps values of its own.
#[test]
fn a_copy_of_a_shader_s_material_is_its_own() {
    let (mut world, _root) = project("copy", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let original = world.create_shader_material(shader).unwrap();
    world.set_value(original, "roughness", &[0.25f32.to_bits()]).unwrap();

    let copy = world.copy_material(original).unwrap();
    world.set_value(copy, "roughness", &[0.75f32.to_bits()]).unwrap();

    assert_eq!(AssetKind::of(copy), Some(AssetKind::ShaderMaterial));
    assert_eq!(world.shader_of(copy).unwrap(), Some(shader));
    assert_eq!(floats(&world, original, "roughness"), [0.25]);
    assert_eq!(floats(&world, copy, "roughness"), [0.75]);
}

/// A shader read again keeps every value whose name, kind and size are the same, starts the rest
/// as the file now says, and is the same asset, so everything drawn with it is drawn with the new.
#[test]
fn a_shader_read_again_carries_its_materials_values_by_name() {
    let (mut world, root) = project("reload", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let material = world.create_shader_material(shader).unwrap();
    world.set_value(material, "roughness", &[0.9f32.to_bits()]).unwrap();
    world.set_value(material, "tiling", &[4.0f32.to_bits(), 4.0f32.to_bits()]).unwrap();
    let image = world.create_image(1, 1, &[9, 9, 9, 255], crate::asset::ImageColor::Srgb).unwrap();
    world.set_texture(material, "detail", image).unwrap();

    // Roughness moves and stays a float; tiling becomes three numbers; glow is new.
    let edited = GLOW.replace(
        "    @color color: vec4<f32>,\n    @default(0.5) roughness: f32,\n    @default(2, 3) tiling: vec2<f32>,\n",
        "    @default(3) glow: f32,\n    @color color: vec4<f32>,\n    @default(1) tiling: vec3<f32>,\n    roughness: f32,\n",
    );
    assert_ne!(edited, GLOW);
    std::fs::write(root.join("shaders").join("glow.wgsl"), &edited).unwrap();

    assert!(world.reload_shader("glow.wgsl").unwrap());

    assert_eq!(floats(&world, material, "roughness"), [0.9], "kept by name, at its new place");
    assert_eq!(floats(&world, material, "tiling"), [1.0; 3], "a different size starts again");
    assert_eq!(floats(&world, material, "glow"), [3.0], "new, as the file says");

    // And a texture keeps its slot by its name.
    let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
    let kept =
        materials.get(&world.assets().shaded_handle(material).unwrap()).unwrap().texture_2.clone();
    assert_eq!(kept, Some(world.assets().image(image).unwrap()));

    let shaders = world.bevy_world().resource::<Assets<bevy_shader::Shader>>();
    let now = shaders.get(&world.assets().shader_handle(shader).unwrap()).unwrap();
    assert!(now.source.as_str().contains("glow: f32"), "the same asset, holding the new text");

    assert!(!world.reload_shader("other.wgsl").unwrap(), "a file never read is not read now");
}

/// A shader saved with a struct that cannot be read is refused, and keeps what it was.
#[test]
fn a_shader_saved_half_typed_keeps_what_it_was() {
    let (mut world, root) = project("half", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let material = world.create_shader_material(shader).unwrap();
    world.set_value(material, "roughness", &[0.9f32.to_bits()]).unwrap();

    std::fs::write(
        root.join("shaders").join("glow.wgsl"),
        GLOW.replace("roughness: f32,", "roughness f32,"),
    )
    .unwrap();

    assert!(matches!(world.reload_shader("glow.wgsl"), Err(AbyssError::InvalidShader(_))));
    assert_eq!(floats(&world, material, "roughness"), [0.9]);
}

/// A shader let go of stays while a material runs it, and goes with the last.
#[test]
fn a_shader_stays_while_a_material_runs_it() {
    let (mut world, _root) = project("release", &[("glow.wgsl", GLOW)]);
    let shader = world.load_shader("glow.wgsl").unwrap();
    let material = world.create_shader_material(shader).unwrap();

    world.release_asset(shader).unwrap();
    world.tick();
    assert!(world.assets().shader_handle(shader).is_ok(), "the material holds it");

    world.release_asset(material).unwrap();
    world.tick();
    world.update_bevy().unwrap();
    world.tick();

    assert_eq!(world.asset_state(shader).unwrap(), crate::asset::AssetState::Unloaded);
    assert_eq!(world.asset_state(material).unwrap(), crate::asset::AssetState::Unloaded);

    let again = world.load_shader("glow.wgsl").unwrap();
    assert_ne!(again, shader, "read afresh under a new id");
}

/// A shader that composes with nothing of Bevy's, as a world with no renderer can compile it.
const PLAIN: &str = "struct Params {
    @color @default(1, 0, 0, 1) color: vec4<f32>,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment() -> @location(0) vec4<f32> {
    @if(WARM) {
        return params.color * 2.0;
    } @else {
        return params.color;
    }
}
";

const WARM: &str = "MATERIAL_BIND_GROUP=3u WARM";
const COLD: &str = "MATERIAL_BIND_GROUP=3u";

/// The shader a pipeline made for a material would run, asked for the switches `words`, as
/// `specialize` asks: the material's own text, a compiled variant, or the placeholder.
fn draw(world: &AbyssWorld, material: u64, words: &str) -> bevy_asset::Handle<bevy_shader::Shader> {
    let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
    let held = materials.get(&world.assets().shaded_handle(material).unwrap()).unwrap();
    held.variants.pick(&held.shader, Variant::parse(words).unwrap().defs(), &PLACEHOLDER)
}

/// Every variant drawing asks a shader for is told once, a line each, however many materials run
/// it - and kept until the caller says it read them, so asking how long they are first loses none.
#[test]
fn the_variants_a_shader_is_drawn_with_are_told_once_each() {
    let (mut world, root) = project("drawn", &[("plain.wgsl", PLAIN)]);
    let shader = world.load_shader("plain.wgsl").unwrap();
    let one = world.create_shader_material(shader).unwrap();
    let other = world.create_shader_material(shader).unwrap();

    draw(&world, one, WARM);
    draw(&world, other, WARM);
    draw(&world, one, COLD);

    let told = "plain.wgsl\tMATERIAL_BIND_GROUP=3u WARM\nplain.wgsl\tMATERIAL_BIND_GROUP=3u\n";
    assert_eq!(world.drawn_variants(), told);
    assert_eq!(world.drawn_variants(), told, "not read yet");
    world.drawn_variants_read();
    assert_eq!(world.drawn_variants(), "");

    // Read again from its file, its materials write down where they did.
    std::fs::write(root.join("shaders/plain.wgsl"), PLAIN.replace("2.0", "3.0")).unwrap();
    assert!(world.reload_shader("plain.wgsl").unwrap());
    draw(&world, one, WARM);
    assert_eq!(world.drawn_variants(), "", "drawn before");
    draw(&world, one, "MATERIAL_BIND_GROUP=3u ORANGE");
    assert_eq!(
        world.drawn_variants(),
        "plain.wgsl\tMATERIAL_BIND_GROUP=3u ORANGE\n",
        "still written down"
    );
    world.drawn_variants_read();

    world.forget_variants("plain.wgsl");
    draw(&world, one, WARM);
    assert_eq!(world.drawn_variants(), "plain.wgsl\tMATERIAL_BIND_GROUP=3u WARM\n");
}

/// While compiled variants are used, a material draws a variant compiled from its SPIR-V, one
/// nobody compiled magenta - before it was given any, and after - and one made later the same;
/// and from its text again once they are not.
#[test]
fn compiled_variants_are_drawn_from_as_a_built_game_would() {
    let (mut world, root) = project("compiled", &[("plain.wgsl", PLAIN)]);
    let shader = world.load_shader("plain.wgsl").unwrap();
    let before = world.create_shader_material(shader).unwrap();
    let text = world.assets().shader_handle(shader).unwrap();

    assert_eq!(draw(&world, before, WARM), text);
    world.use_compiled_shaders(true).unwrap();
    assert_eq!(draw(&world, before, WARM), PLACEHOLDER, "nothing compiled yet");

    let artifact = root.join("cache").join("warm.spv");
    let warm = Variant::parse(WARM).unwrap();
    world
        .shader_compiler(crate::shading::variants::Target::Native)
        .unwrap()
        .compile_to("plain.wgsl", &warm, &artifact)
        .unwrap();
    assert!(world.use_compiled_variants("plain.wgsl", &[(warm, artifact.clone())]).unwrap());

    let compiled = draw(&world, before, WARM);
    assert_ne!(compiled, text);
    assert_ne!(compiled, PLACEHOLDER);
    let shaders = world.bevy_world().resource::<Assets<bevy_shader::Shader>>();
    assert!(
        matches!(&shaders.get(&compiled).unwrap().source, bevy_shader::Source::SpirV(bytes) if **bytes == *std::fs::read(&artifact).unwrap())
    );
    assert_eq!(draw(&world, before, COLD), PLACEHOLDER, "not compiled");

    let after = world.create_shader_material(shader).unwrap();
    assert_eq!(draw(&world, after, WARM), compiled);

    world.use_compiled_shaders(false).unwrap();
    assert_eq!(draw(&world, before, WARM), text);
    assert_eq!(draw(&world, after, COLD), text);
    assert!(
        !world
            .use_compiled_variants("plain.wgsl", &[(Variant::parse(WARM).unwrap(), artifact)])
            .unwrap(),
        "kept nowhere while shaders are drawn from their text"
    );
    assert_eq!(draw(&world, after, WARM), text);
}

#[test]
fn a_compiled_variant_that_cannot_be_read_is_refused() {
    let (mut world, root) = project("unread", &[("plain.wgsl", PLAIN)]);
    world.use_compiled_shaders(true).unwrap();
    let gone = root.join("cache").join("gone.spv");

    assert!(matches!(
        world.use_compiled_variants("plain.wgsl", &[(Variant::parse(WARM).unwrap(), gone)]),
        Err(AbyssError::InvalidShader(said)) if said.contains("gone.spv") && said.contains("plain.wgsl")
    ));
}

/// A compiler is the game's files as they are when it is made, loaded or not: one the world has
/// loaded, a library of the game's among them, is read from its file and not taken for Bevy's.
#[test]
fn a_compiler_reads_the_shaders_folder_as_it_is_now() {
    let rim = "fn rim_light(x: f32) -> f32 {\n    return x;\n}\n";
    let (mut world, root) = project("compiler", &[("plain.wgsl", PLAIN), ("rim.wgsl", rim)]);

    let before = world
        .shader_compiler(crate::shading::variants::Target::Native)
        .unwrap()
        .stamp("plain.wgsl")
        .unwrap();
    std::fs::write(root.join("shaders/plain.wgsl"), PLAIN.replace("2.0", "3.0")).unwrap();
    let after = world.shader_compiler(crate::shading::variants::Target::Native).unwrap();

    assert_ne!(after.stamp("plain.wgsl").unwrap(), before);
    assert!(world.load_shader("plain.wgsl").is_ok());
    assert!(world.load_shader("rim.wgsl").is_ok());
    assert_eq!(
        world
            .shader_compiler(crate::shading::variants::Target::Native)
            .unwrap()
            .stamp("plain.wgsl")
            .unwrap(),
        after.stamp("plain.wgsl").unwrap()
    );
}

/// A UI element's material is kept among its choices as its file, as its image is: none as it
/// starts, a material file read and found by its path, none again; one running Bevy's own surface
/// is refused, and what names no file in that way; an element without the component given it; and
/// with the files' identities known, one found by its identity where it has moved, and written with
/// it.
#[test]
fn a_ui_element_s_material_is_kept_as_its_file() {
    use bevy_ui_render::ui_material::MaterialNode;

    let (mut world, root) = project("ui-choice", &[("fill.wgsl", FILL)]);
    std::fs::create_dir_all(root.join("assets").join("ui")).unwrap();
    std::fs::write(
        root.join("assets").join("ui").join("fill.mat"),
        r#"{"abyssMaterial": 1, "shader": "shaders/fill.wgsl", "values": {"fill": 0.5}}"#,
    )
    .unwrap();
    std::fs::write(
        root.join("assets").join("ui").join("plain.mat"),
        r#"{"abyssMaterial": 1, "shader": "standard"}"#,
    )
    .unwrap();
    let element = world
        .bevy_world_mut()
        .spawn((bevy_ui::Node::default(), MaterialNode::<ShaderMaterial>::default()))
        .id();
    let node = world
        .bevy_world()
        .components()
        .component_id::<MaterialNode<ShaderMaterial>>()
        .unwrap()
        .index() as u32;
    let bits = element.to_bits();
    let held = |world: &AbyssWorld| world.read_choices(bits, node).unwrap();
    let listed = world.component_choices(node).unwrap();
    let last = listed.last().unwrap();
    assert_eq!((last.path.as_str(), last.variants.len()), ("material", 0));
    assert_eq!(
        world.component_traits(node).unwrap() & crate::inspect::COMPONENT_IS_PARTIAL,
        0,
        "all of it kept: the material, as its file"
    );

    assert_eq!(held(&world), vec![("material".to_owned(), "null".to_owned())]);

    world.write_choice(bits, node, "material", r#"{"material":"ui/fill.mat"}"#).unwrap();
    let material = world.material_of(element).unwrap();
    assert_eq!(world.asset_path(material).unwrap(), "ui/fill.mat");
    assert_eq!(floats(&world, material, "fill"), vec![0.5]);
    let written: serde_json::Value = serde_json::from_str(&held(&world)[0].1).unwrap();
    assert_eq!(written["material"], "ui/fill.mat");

    world.write_choice(bits, node, "material", "null").unwrap();
    assert_eq!(world.material_of(element), None);
    assert_eq!(held(&world), vec![("material".to_owned(), "null".to_owned())]);

    assert!(matches!(
        world.write_choice(bits, node, "material", r#"{"material":"ui/plain.mat"}"#),
        Err(AbyssError::InvalidMaterial(_))
    ));
    assert!(matches!(
        world.write_choice(bits, node, "material", "[1]"),
        Err(AbyssError::InvalidChoice(_))
    ));
    assert!(matches!(
        world.write_choice(bits, node, "material", "{}"),
        Err(AbyssError::InvalidChoice(_))
    ));
    assert!(matches!(
        world.write_choice(bits, node, "material", "{"),
        Err(AbyssError::InvalidChoice(_))
    ));

    let bare = world.bevy_world_mut().spawn(bevy_ui::Node::default()).id();
    world.write_choice(bare.to_bits(), node, "material", r#"{"material":"ui/fill.mat"}"#).unwrap();
    assert_eq!(world.asset_path(world.material_of(bare).unwrap()).unwrap(), "ui/fill.mat");

    let fill = crate::asset::index::FileId([9; 16]);
    let mut index = crate::asset::index::AssetIndex::default();
    index.insert(fill, "ui/fill.mat");
    world.use_asset_index(index);
    let moved = format!(r#"{{"material":"ui/old.mat","guid":"{}"}}"#, fill.text());
    world.write_choice(bits, node, "material", &moved).unwrap();
    assert_eq!(world.asset_path(world.material_of(element).unwrap()).unwrap(), "ui/fill.mat");
    let written: serde_json::Value = serde_json::from_str(&held(&world)[0].1).unwrap();
    assert_eq!(
        (written["material"].as_str(), written["guid"].as_str()),
        (Some("ui/fill.mat"), Some(fill.text().as_str()))
    );
}

/// A scene writes a UI element's material where a load would not give it as it is: none is what a
/// load gives, a material file is not.
#[test]
fn a_ui_element_s_material_is_written_where_a_load_does_not_give_it() {
    use bevy_ui_render::ui_material::MaterialNode;

    let (mut world, root) = project("ui-given", &[("fill.wgsl", FILL)]);
    std::fs::create_dir_all(root.join("assets").join("ui")).unwrap();
    std::fs::write(
        root.join("assets").join("ui").join("fill.mat"),
        r#"{"abyssMaterial": 1, "shader": "shaders/fill.wgsl"}"#,
    )
    .unwrap();
    let element = world
        .bevy_world_mut()
        .spawn((bevy_ui::Node::default(), MaterialNode::<ShaderMaterial>::default()))
        .id();
    let node = world
        .bevy_world()
        .components()
        .component_id::<MaterialNode<ShaderMaterial>>()
        .unwrap()
        .index() as u32;
    let at =
        world.component_choices(node).unwrap().iter().position(|c| c.path == "material").unwrap();
    let bits = element.to_bits();
    let same = |world: &mut AbyssWorld| world.given(bits, &[node], &[node]).unwrap()[0].choices[at];

    assert!(same(&mut world), "none, as a load gives it");
    world.write_choice(bits, node, "material", r#"{"material":"ui/fill.mat"}"#).unwrap();
    assert!(!same(&mut world), "a material file, which a load does not give");
}

/// A UI element's material file rewritten to run Bevy's own surface leaves the element none, as
/// that draws no element; another element, drawn with another file, keeps its own.
#[test]
fn a_ui_element_s_material_switched_to_the_surface_leaves_it_none() {
    use bevy_ui_render::ui_material::MaterialNode;

    let (mut world, root) = project("ui-switch", &[("fill.wgsl", FILL)]);
    let ui = root.join("assets").join("ui");
    std::fs::create_dir_all(&ui).unwrap();
    let shaded = r#"{"abyssMaterial": 1, "shader": "shaders/fill.wgsl"}"#;
    std::fs::write(ui.join("fill.mat"), shaded).unwrap();
    std::fs::write(ui.join("other.mat"), shaded).unwrap();
    let fill = world.load_material("ui/fill.mat").unwrap();
    let other = world.load_material("ui/other.mat").unwrap();
    let fill_drawn = world.assets().shaded_handle(fill).unwrap();
    let other_drawn = world.assets().shaded_handle(other).unwrap();
    let first =
        world.bevy_world_mut().spawn((bevy_ui::Node::default(), MaterialNode(fill_drawn))).id();
    let second = world
        .bevy_world_mut()
        .spawn((bevy_ui::Node::default(), MaterialNode(other_drawn.clone())))
        .id();

    std::fs::write(ui.join("fill.mat"), r#"{"abyssMaterial": 1, "shader": "standard"}"#).unwrap();
    world.reload_material("ui/fill.mat").unwrap();

    let drawn = |world: &AbyssWorld, element| {
        world.bevy_world().get::<MaterialNode<ShaderMaterial>>(element).unwrap().0.clone()
    };
    assert_eq!(drawn(&world, first), bevy_asset::Handle::default());
    assert_eq!(world.material_of(first), None);
    assert_eq!(drawn(&world, second), other_drawn);
    assert_eq!(world.material_of(second), Some(other));
}

/// A pack keeps what a shader draws with its layout, and gives it back.
#[test]
fn a_pack_keeps_what_a_shader_draws() {
    let packed = |source: &str| {
        let entry = crate::pack::layout_entry(&layout::read(source).unwrap());
        crate::pack::layout_of("shaders/x.wgsl", &entry).unwrap().kind
    };
    assert_eq!((packed(FILL), packed(GLOW)), (ShaderKind::Ui, ShaderKind::Mesh));
}

/// A particle emitter's material is one of its choices, kept as a UI element's is: none; a file of
/// Bevy's own surface; one running a game's shader; and none again. Neither is a particle's copy,
/// which the drawing makes of it.
#[test]
fn a_particle_emitter_s_material_is_one_of_its_choices() {
    use crate::particles::material::MATERIAL_CHOICE;
    use crate::particles::{EmitterMaterial, ParticleEmitter};

    let (mut world, root) = project("particle-material", &[("glow.wgsl", GLOW)]);
    let effects = root.join("assets").join("effects");
    std::fs::create_dir_all(&effects).unwrap();
    std::fs::write(effects.join("smoke.mat"), r#"{"abyssMaterial": 1, "shader": "standard"}"#)
        .unwrap();
    std::fs::write(
        effects.join("glow.mat"),
        r#"{"abyssMaterial": 1, "shader": "shaders/glow.wgsl"}"#,
    )
    .unwrap();

    let (emitter, ..) = world.component_lookup("ParticleEmitter").unwrap();
    assert!(world.component_choices(emitter).unwrap().iter().any(|c| c.path == MATERIAL_CHOICE));
    let entity = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld| {
        let read = world.read_choices(bits, emitter).unwrap();
        read.iter().find(|(path, _)| path == MATERIAL_CHOICE).map(|(_, json)| json.clone())
    };
    let drawn = |world: &AbyssWorld| {
        world.bevy_world().get::<ParticleEmitter>(entity).unwrap().material.clone()
    };
    assert_eq!(read(&world).as_deref(), Some("null"));

    world
        .write_choice(bits, emitter, MATERIAL_CHOICE, r#"{"material":"effects/smoke.mat"}"#)
        .unwrap();
    assert_eq!(read(&world).as_deref(), Some(r#"{"material":"effects/smoke.mat"}"#));
    assert!(matches!(drawn(&world), EmitterMaterial::Standard(_)));

    world
        .write_choice(bits, emitter, MATERIAL_CHOICE, r#"{"material":"effects/glow.mat"}"#)
        .unwrap();
    assert_eq!(read(&world).as_deref(), Some(r#"{"material":"effects/glow.mat"}"#));
    let EmitterMaterial::Shaded(shaded) = drawn(&world) else { panic!("a shader's material") };
    let read_from_file = world.bevy_world().resource::<bevy_asset::Assets<ShaderMaterial>>();
    assert!(
        !read_from_file.get(&shaded).unwrap().particle,
        "the file's own, not a particle's copy"
    );

    let other = world.bevy_world_mut().spawn(ParticleEmitter::default()).id();
    world
        .write_choice(
            other.to_bits(),
            emitter,
            MATERIAL_CHOICE,
            r#"{"material":"effects/glow.mat"}"#,
        )
        .unwrap();
    assert!(crate::particles::material::same_material(world.bevy_world(), entity, other));

    world.write_choice(bits, emitter, MATERIAL_CHOICE, "null").unwrap();
    assert_eq!(drawn(&world), EmitterMaterial::None);
    assert!(world.write_choice(bits, emitter, MATERIAL_CHOICE, "7").is_err());
}

/// A game's shader lit as Bevy lights, importing what Bevy's renderer loads.
const LIT: &str = "import bevy_pbr::render::{forward_io::VertexOutput, mesh_view_bindings::view};

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4(in.world_position.xyz - view.world_position, 1.0);
}
";

/// A world built with Bevy's renderer and no GPU - as a game is built on a computer with none -
/// needs no window, runs its frames drawing nothing, and holds Bevy's shader library: a game's
/// shader importing Bevy's lighting compiles there, where a world with only assets has none of it.
#[test]
fn a_world_with_no_gpu_compiles_a_shader_lit_as_bevy_lights() {
    let (plain, root) = project("no-gpu", &[("lit.wesl", LIT)]);
    let variant = Variant::parse(
        "MESH_PIPELINE VERTEX_NORMALS VERTEX_POSITIONS VERTEX_UVS VIEW_PROJECTION_PERSPECTIVE",
    )
    .unwrap();
    let artifact = root.join("cache").join("lit.spv");
    assert!(
        plain
            .shader_compiler(crate::shading::variants::Target::Native)
            .unwrap()
            .compile_to("lit.wesl", &variant, &artifact)
            .is_err(),
        "no library without a renderer"
    );
    drop(plain);

    let from = crate::log::latest();
    let mut world = AbyssWorld::with(&WorldSetup {
        assets: Some(crate::world::AssetSpec {
            root: Some(root.join("assets").to_str().unwrap().to_owned()),
        }),
        rendering: Some(crate::render::RenderSpec { gpu: false, ..Default::default() }),
        ..Default::default()
    })
    .expect("no window, and no GPU");
    assert!(!world.is_rendering(), "nothing drawn");
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }

    // And Bevy's error for each resource with no render world to go to is not said.
    let mut after = from;
    while let Some((sequence, target)) =
        crate::log::read_after(after, |entry, _| (entry.sequence, entry.target.clone()))
    {
        after = sequence;
        assert_ne!(target, "bevy_extract::extract_resource");
    }

    let made = world
        .shader_compiler(crate::shading::variants::Target::Native)
        .unwrap()
        .compile_to("lit.wesl", &variant, &artifact)
        .unwrap();
    assert!(made.bytes > 0);
    assert_eq!(std::fs::metadata(&artifact).unwrap().len(), u64::from(made.bytes));

    // And the interface's boxes are the engine's, as a game's interface shader imports them where
    // they are drawn; Bevy's box shadows, which it adds only with a renderer's world, are not asked for.
    let server = world.bevy_world().resource::<bevy_asset::AssetServer>().clone();
    let ui: bevy_asset::Handle<bevy_shader::Shader> =
        server.load("embedded://bevy_ui_render/ui.wesl");
    let shaders = world.bevy_world().resource::<Assets<bevy_shader::Shader>>();
    assert!(matches!(
        &shaders.get(&ui).expect("Bevy's boxes loaded").source,
        bevy_shader::Source::Wesl(text) if text == include_str!("../ui/shaders/ui.wesl")
    ));
}

/// A world with assets and no renderer - a game played headless, a dedicated server - has no
/// loader to read a shader with, so it asks for none of Bevy's: no prepass to fall back on, and no
/// load failing in its log.
#[cfg(feature = "3d")]
#[test]
fn a_world_with_no_renderer_asks_for_no_shader_of_bevy_s() {
    let from = crate::log::latest();
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }

    assert!(world.bevy_world().get_resource::<super::DefaultPrepass>().is_none());
    let mut after = from;
    while let Some((sequence, message)) =
        crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
    {
        after = sequence;
        assert!(!message.contains("bevy_pbr/prepass/prepass.wesl"), "{message}");
    }
}
