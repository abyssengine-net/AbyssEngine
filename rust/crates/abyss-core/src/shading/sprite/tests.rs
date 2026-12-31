//! A sprite's shader: read from binding 20, run in a sprite's pipeline alone, and blended as its
//! material says where it blends as light or pigment does.

use bevy_render::render_resource::{
    BlendState, ColorTargetState, FragmentState, RenderPipelineDescriptor, TextureFormat,
};
use bevy_shader::ShaderDefVal;
use bevy_sprite_render::{AlphaMode2d, Material2d, SpriteMeshMaterial};

use super::super::layout::{self, ShaderKind};
use super::super::{
    PLACEHOLDER, ShaderKey, ShaderMaterial, ShaderVariants, UI_PLACEHOLDER, run, run_ui,
};
use super::*;
use crate::asset::AlphaKind;

/// A sprite's shader: a flash amount and a color at binding 20, a texture at 21, and what it
/// declares at the sprite's own bindings, which is not its.
const FLASH: &str = "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;
import bevy_sprite_render::sprite_mesh::functions::sample_final_color;

struct Sprite { color: vec4<f32>, }
struct Params {
    @color @default(1, 0, 0, 1) flash_color: vec4<f32>,
    @default(0.25) flash: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> mine: Sprite;
@group(constants::MATERIAL_BIND_GROUP) @binding(20) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(21) var glow_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(22) var glow_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return sample_final_color(in.uv, in.instance_index);
}
";

/// A sprite's shader is read as one, from binding 20: its values the struct there, its texture
/// the one at 21, and what it declares below 20 the sprite's own, none of its; the C# side and a
/// pack call it `sprite`, and a pack gives it back as one.
#[test]
fn a_sprite_s_shader_is_read_from_binding_20() {
    let read = layout::read(FLASH).unwrap();
    assert_eq!(read.kind, ShaderKind::Sprite);
    assert_eq!(read.kind.first_binding(), SPRITE_BINDINGS);
    assert_eq!(
        read.params.iter().map(|param| param.name.as_str()).collect::<Vec<_>>(),
        ["flash_color", "flash"]
    );
    assert_eq!(read.textures[0].as_deref(), Some("glow_texture"));
    assert_eq!(read.textures[1..], [None, None, None]);

    let json: serde_json::Value = serde_json::from_str(&read.to_json()).unwrap();
    assert_eq!(json["draws"], "sprite");
    assert_eq!(ShaderKind::named("sprite"), Some(ShaderKind::Sprite));
    let entry = crate::pack::layout_entry(&read);
    assert_eq!(
        crate::pack::layout_of("shaders/flash.wesl", &entry).unwrap().kind,
        ShaderKind::Sprite
    );

    assert_eq!(
        ShaderKind::of("// import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;\n"),
        ShaderKind::Mesh,
        "a comment imports nothing"
    );
    let unvalued = layout::read(
        "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var mine: texture_2d<f32>;
",
    )
    .unwrap();
    assert_eq!((unvalued.size, unvalued.textures[0].clone()), (0, None), "the sprite's own image");
}

/// A shader's key, for a shader of `kind` blending as `alpha`.
fn key(shader: &Handle<Shader>, kind: ShaderKind, alpha: AlphaKind) -> ShaderKey {
    ShaderKey {
        shader: shader.clone(),
        variants: ShaderVariants::default(),
        kind,
        prepass: false,
        vertex: false,
        particle: false,
        alpha,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
    }
}

/// A sprite's pipeline, drawing the placeholder into one target that blends as a sprite does.
fn sprite_pipeline() -> RenderPipelineDescriptor {
    RenderPipelineDescriptor {
        fragment: Some(FragmentState {
            shader: SPRITE_PLACEHOLDER,
            targets: vec![Some(ColorTargetState {
                format: TextureFormat::Rgba8UnormSrgb,
                blend: Some(BlendState::ALPHA_BLENDING),
                write_mask: Default::default(),
            })],
            ..Default::default()
        }),
        ..Default::default()
    }
}

/// A sprite's material runs its shader in a sprite's pipeline, in place of the placeholder; a
/// mesh's or a UI element's shader is left as the placeholder there, and a sprite's is left as
/// the placeholder in a mesh's pipeline and a UI element's; a packed shader's own handle, a mesh's
/// placeholder, is never drawn there.
#[test]
fn a_sprite_s_material_runs_its_shader_in_a_sprite_s_pipeline_alone() {
    let shader = bevy_asset::uuid_handle!("6a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    let mut drawn = sprite_pipeline();
    run_sprite(&mut drawn, &key(&shader, ShaderKind::Sprite, AlphaKind::Opaque));
    assert_eq!(drawn.fragment.unwrap().shader, shader);

    for other in [ShaderKind::Mesh, ShaderKind::Ui] {
        let mut drawn = sprite_pipeline();
        run_sprite(&mut drawn, &key(&shader, other, AlphaKind::Opaque));
        assert_eq!(drawn.fragment.unwrap().shader, SPRITE_PLACEHOLDER, "{other:?} in a sprite's");
    }

    let mut mesh = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: PLACEHOLDER, ..Default::default() }),
        ..Default::default()
    };
    run(&mut mesh, &key(&shader, ShaderKind::Sprite, AlphaKind::Opaque));
    assert_eq!(mesh.fragment.unwrap().shader, PLACEHOLDER, "a sprite's in a mesh's");
    let mut ui = RenderPipelineDescriptor {
        fragment: Some(FragmentState { shader: UI_PLACEHOLDER, ..Default::default() }),
        ..Default::default()
    };
    run_ui(&mut ui, &key(&shader, ShaderKind::Sprite, AlphaKind::Opaque));
    assert_eq!(ui.fragment.unwrap().shader, UI_PLACEHOLDER, "a sprite's in a UI element's");

    let mut packed = sprite_pipeline();
    run_sprite(&mut packed, &key(&PLACEHOLDER, ShaderKind::Sprite, AlphaKind::Opaque));
    assert_eq!(packed.fragment.unwrap().shader, SPRITE_PLACEHOLDER);
}

/// A sprite blends as it says for every material but one that blends as light or pigment does:
/// Add adds it by its alpha, Premultiplied and Multiply blend as a 3D material does and tell the
/// shader so by Bevy's own switch for each; each of the three drawn among the blended sprites.
#[test]
fn a_sprite_blends_as_its_material_says_for_light_and_pigment_alone() {
    let shader = bevy_asset::uuid_handle!("6a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    let blended = |alpha| {
        let mut drawn = sprite_pipeline();
        run_sprite(&mut drawn, &key(&shader, ShaderKind::Sprite, alpha));
        let fragment = drawn.fragment.unwrap();
        let switches: Vec<String> = fragment
            .shader_defs
            .iter()
            .filter_map(|def| match def {
                ShaderDefVal::Bool(name, true) => Some(name.to_string()),
                _ => None,
            })
            .collect();
        (fragment.targets[0].as_ref().unwrap().blend, switches)
    };

    for own in [AlphaKind::Opaque, AlphaKind::Mask, AlphaKind::Blend, AlphaKind::AlphaToCoverage] {
        assert_eq!(blended(own), (Some(BlendState::ALPHA_BLENDING), vec![]), "{own:?}");
    }
    let (add, switches) = blended(AlphaKind::Add);
    assert_eq!(add.unwrap().color.dst_factor, bevy_render::render_resource::BlendFactor::One);
    assert!(switches.is_empty());
    assert_eq!(
        blended(AlphaKind::Premultiplied),
        (
            Some(BlendState::PREMULTIPLIED_ALPHA_BLENDING),
            vec!["BLEND_PREMULTIPLIED_ALPHA".to_owned()]
        )
    );
    assert_eq!(blended(AlphaKind::Multiply).1, vec!["BLEND_MULTIPLY".to_owned()]);

    let drawn = |alpha, own: AlphaMode2d| {
        let mut material = ShaderMaterial::new(shader.clone(), &layout::read(FLASH).unwrap());
        material.alpha = alpha;
        ShadedSprite {
            base: SpriteMeshMaterial { alpha_mode: own, ..SpriteMeshMaterial::default() },
            extension: SpriteShader::of(&material),
        }
        .alpha_mode()
    };
    assert_eq!(drawn(AlphaKind::Opaque, AlphaMode2d::Mask(0.5)), AlphaMode2d::Mask(0.5));
    assert_eq!(drawn(AlphaKind::Blend, AlphaMode2d::Opaque), AlphaMode2d::Opaque);
    assert_eq!(drawn(AlphaKind::Add, AlphaMode2d::Opaque), AlphaMode2d::Blend);
}

/// What a material file adds to a sprite is the material as it is: its values, textures and key.
#[test]
fn a_sprite_s_shader_is_its_material_as_it_is() {
    let shader = bevy_asset::uuid_handle!("6a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    let read = layout::read(FLASH).unwrap();
    let mut material = ShaderMaterial::new(shader.clone(), &read);
    let glow = Handle::<Image>::default();
    material.texture_0 = Some(glow.clone());
    material.alpha = AlphaKind::Add;

    let added = SpriteShader::of(&material);
    assert_eq!(added.values, material.values);
    assert_eq!(added.key, ShaderKey::from(&material));
    assert!(added.uses(glow.id()));
    assert_eq!(
        f32::from_bits(material.read(read.param("flash").unwrap())[0]),
        0.25,
        "as the shader says it starts"
    );
}
