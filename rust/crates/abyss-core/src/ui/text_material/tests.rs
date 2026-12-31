use bevy_math::UVec4;
use bevy_render::MainWorld;
use bevy_render::sync_world::MainEntity;
use bevy_ui_render::{ExtractedUiMaterialNode, ExtractedUiNode};

use super::*;
use crate::asset::AlphaKind;
use crate::shading::variants::{Compiler, Device, Variant};
use crate::shading::{ShaderVariants, layout};
use crate::ui::text_effects::{GlyphLooks, ShadowGlyphs, apply_looks, laid};
use crate::world::{AbyssWorld, WorldSetup};

/// A font of two levels in one mask, as a game's text shader decodes one: the letter's outline
/// where the mask passes the outline's level, its fill where it passes the fill's, the fill in the
/// text's color and the outline in the material's.
const TWO_LEVEL: &str = "import abyss::text::{TextVertexOutput, glyph};

struct Params {
    @color outline: vec4<f32>,
    @default(0.25) outline_level: f32,
    @default(0.75) fill_level: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: TextVertexOutput) -> @location(0) vec4<f32> {
    let mask = glyph(in).a;
    let edge = max(fwidth(mask), 0.0001);
    let coverage = smoothstep(params.outline_level - edge, params.outline_level + edge, mask);
    let fill = smoothstep(params.fill_level - edge, params.fill_level + edge, mask);
    let color = mix(params.outline.rgb, in.color.rgb, fill);
    return vec4<f32>(color, coverage * mix(params.outline.a, 1.0, fill) * in.color.a);
}
";

/// A text shader is told by importing `abyss::text`, not a module whose name only starts so, and
/// its values are read as any material's.
#[test]
fn a_text_shader_is_told_by_what_it_imports() {
    assert_eq!(ShaderKind::of(TWO_LEVEL), ShaderKind::Text);
    assert_eq!(ShaderKind::of("import abyss::textures::noise;\n"), ShaderKind::Mesh);
    assert_eq!(ShaderKind::of("// import abyss::text::glyph;\n"), ShaderKind::Mesh);
    let read = layout::read(TWO_LEVEL).unwrap();
    assert_eq!(read.kind, ShaderKind::Text);
    assert!(read.param("outline").is_some_and(|outline| outline.color));
    assert_eq!(ShaderKind::named("text"), Some(ShaderKind::Text));
    assert_eq!(ShaderKind::Text.name(), "text");
}

/// What stands in for Bevy's own view and time modules, which a world with no renderer has none
/// of: what `abyss::text` takes from them.
fn bevy_stand_ins() -> [Shader; 2] {
    [
        Shader::from_wesl(
            "struct View { clip_from_world: mat4x4<f32>, }\n",
            "embedded://bevy_render/view.wesl",
        ),
        Shader::from_wesl(
            "struct Globals { time: f32, delta_time: f32, frame_count: u32, }\n",
            "embedded://bevy_render/globals.wesl",
        ),
    ]
}

/// A text shader composes with `abyss::text` and validates for a native GPU, WebGPU and WebGL2, as
/// its variants are compiled ahead for a built game.
#[test]
fn a_text_shader_compiles_for_every_gpu() {
    let folder = std::env::temp_dir().join("abyss-text-material-compiles");
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(&folder).unwrap();
    std::fs::write(folder.join("two_level.wesl"), TWO_LEVEL).unwrap();
    let library = || {
        let [view, globals] = bevy_stand_ins();
        [view, globals, Shader::from_wesl(include_str!("../shaders/text.wesl"), LIBRARY_PATH)]
    };
    let variant = Variant::parse("MATERIAL_BIND_GROUP=1u").unwrap();
    for device in [Device::native(), Device::webgpu(), Device::webgl2()] {
        let mut compiler =
            Compiler::new(library(), device, &[(String::new(), folder.clone())]).unwrap();
        let compiled = compiler.compile("two_level.wesl", &variant);
        assert!(compiled.is_ok_and(|bytes| !bytes.is_empty()), "{device:?}");
    }
}

/// A material whose shader draws `kind`.
fn material(kind: ShaderKind) -> ShaderMaterial {
    ShaderMaterial {
        values: [UVec4::ZERO; 16],
        texture_0: None,
        texture_1: None,
        texture_2: None,
        texture_3: None,
        shader: Handle::default(),
        variants: ShaderVariants::default(),
        kind,
        prepass: false,
        vertex: false,
        particle: false,
        alpha: AlphaKind::Opaque,
        double_sided: false,
        mirrored: false,
        default_prepass: None,
        params: Default::default(),
    }
}

/// A batch of letters at `xs` along a line, as Bevy extracts one.
fn batch(xs: &[f32]) -> ExtractedUiNode {
    ExtractedUiNode {
        z_order: 1.06,
        image: AssetId::default(),
        clip: None,
        transform: Affine2::from_translation(Vec2::new(100.0, 50.0)),
        item: ExtractedUiItem::Glyphs {
            glyphs: xs
                .iter()
                .map(|&x| ExtractedGlyph {
                    color: bevy_color::LinearRgba::WHITE,
                    translation: Vec2::new(x, 0.0),
                    rect: bevy_math::Rect::new(0.0, 0.0, 8.0, 12.0),
                })
                .collect(),
        },
    }
}

/// The letters of a node: their positions on it.
fn letters(node: &ExtractedUiNode) -> Vec<f32> {
    match &node.item {
        ExtractedUiItem::Glyphs { glyphs } => {
            glyphs.iter().map(|glyph| glyph.translation.x).collect()
        }
        ExtractedUiItem::Node { .. } => Vec::new(),
    }
}

/// A render world given `main` to extract from.
fn render_world(main: World) -> World {
    let mut render = World::new();
    let mut extracted = MainWorld::default();
    *extracted = main;
    render.insert_resource(extracted);
    render.init_resource::<ExtractedUiNodes>();
    render.init_resource::<ShadowGlyphs>();
    render.init_resource::<TextMaterialNodes>();
    render
}

/// Gives `render` the nodes of `element`, each made an entity of its own there, extracted again
/// this frame; their entities.
fn extracted(render: &mut World, element: Entity, nodes: Vec<ExtractedUiNode>) -> Vec<Entity> {
    let made: Vec<(Entity, ExtractedUiNode)> =
        nodes.into_iter().map(|node| (render.spawn_empty().id(), node)).collect();
    let entities = made.iter().map(|(entity, _)| *entity).collect();
    let main = MainEntity::from(element);
    let mut ui = render.resource_mut::<ExtractedUiNodes>();
    ui.uinodes.insert(main, (Entity::PLACEHOLDER, made.into_iter().collect()));
    ui.changed.insert(main);
    entities
}

/// A letter sized, turned or leaned is drawn by a node of its own, through its own transform, and
/// its batch is cut around it, so every letter keeps its place in the order they are drawn; a
/// shadow's letter on its own is a shadow's still.
#[test]
fn a_reshaped_letter_is_drawn_alone_in_its_place() {
    let mut main = World::new();
    let mut spun = laid(Vec2::new(20.0, 0.0));
    spun.turn = 1.0;
    spun.scale = 2.0;
    let looks = GlyphLooks {
        letters: vec![laid(Vec2::new(10.0, 0.0)), spun, laid(Vec2::new(30.0, 0.0))],
        still: false,
    };
    let element = main.spawn(looks).id();
    let mut render = render_world(main);
    let made = extracted(
        &mut render,
        element,
        vec![batch(&[10.0, 20.0, 30.0]), batch(&[10.0, 20.0, 30.0])],
    );
    let (shadow, text) = (made[0], made[1]);
    render.resource_mut::<ShadowGlyphs>().0.insert(MainEntity::from(element), vec![shadow]);
    let system = render.register_system(apply_looks);
    render.run_system(system).unwrap();

    let main = MainEntity::from(element);
    let nodes = &render.resource::<ExtractedUiNodes>().uinodes[&main].1;
    let drawn: Vec<(Entity, Vec<f32>)> =
        nodes.iter().map(|(render, node)| (*render, letters(node))).collect();
    assert_eq!(drawn.len(), 6, "each batch cut in three");
    assert_eq!(drawn[0], (shadow, vec![10.0]));
    assert_eq!(drawn[1].1, vec![0.0], "the turned letter, at its own transform's place");
    assert_eq!(drawn[2].1, vec![30.0]);
    assert_eq!(drawn[3], (text, vec![10.0]));
    let alone = nodes.get_index(4).unwrap().1;
    let expected = Affine2::from_translation(Vec2::new(100.0, 50.0))
        * Affine2::from_translation(Vec2::new(20.0, 0.0))
        * Affine2::from_mat2(bevy_math::Mat2::from_angle(1.0) * 2.0);
    assert!(alone.transform.abs_diff_eq(expected, 1e-5));
    let shadows = &render.resource::<ShadowGlyphs>().0[&main];
    assert_eq!(shadows, &vec![shadow, drawn[1].0, drawn[2].0]);
}

/// An element whose material draws text has its text's letters taken out of what Bevy draws,
/// numbered in order, and kept until it changes; its shadow and its box stay Bevy's. Given a UI
/// material, Bevy draws its letters again.
#[test]
fn a_text_material_takes_its_element_s_letters() {
    let mut main = World::new();
    let mut materials = Assets::<ShaderMaterial>::default();
    let letters_drawn = materials.add(material(ShaderKind::Text));
    let box_drawn = materials.add(material(ShaderKind::Ui));
    main.insert_resource(materials);
    let element = main.spawn((Text::new("Hi"), MaterialNode(letters_drawn.clone()))).id();

    let mut render = render_world(main);
    let mut background_node = batch(&[]);
    background_node.item = ExtractedUiItem::Node {
        color: bevy_color::LinearRgba::BLACK,
        rect: bevy_math::Rect::new(0.0, 0.0, 10.0, 10.0),
        atlas_scaling: None,
        flip_x: false,
        flip_y: false,
        border_radius: bevy_ui::ResolvedBorderRadius::default(),
        border: bevy_sprite::BorderRect::default(),
        node_type: bevy_ui_render::NodeType::Rect,
    };
    let made = extracted(
        &mut render,
        element,
        vec![background_node, batch(&[1.0, 2.0]), batch(&[1.0]), batch(&[2.0])],
    );
    let (background, shadow, first, second) = (made[0], made[1], made[2], made[3]);
    let main_entity = MainEntity::from(element);
    render.resource_mut::<ShadowGlyphs>().0.insert(main_entity, vec![shadow]);
    let system = render.register_system(taken);
    render.run_system(system).unwrap();

    let left: Vec<Entity> =
        render.resource::<ExtractedUiNodes>().uinodes[&main_entity].1.keys().copied().collect();
    assert_eq!(left, [background, shadow], "the box and the shadow stay Bevy's");
    let kept = &render.resource::<TextMaterialNodes>().nodes[&main_entity].1;
    let numbered: Vec<(Entity, Vec<u32>)> = kept
        .iter()
        .map(|(render, run)| (*render, run.glyphs.iter().map(|(_, index)| *index).collect()))
        .collect();
    assert_eq!(numbered, [(first, vec![0]), (second, vec![1])]);
    assert_eq!(kept[0].1.material, letters_drawn.id());

    // A frame the element did not change keeps them.
    render.resource_mut::<ExtractedUiNodes>().changed.clear();
    render.run_system(system).unwrap();
    assert!(render.resource::<TextMaterialNodes>().nodes.contains_key(&main_entity));

    // Given a UI material, it changes, and what was kept goes.
    render.resource_mut::<MainWorld>().entity_mut(element).insert(MaterialNode(box_drawn));
    render.resource_mut::<ExtractedUiNodes>().changed.insert(main_entity);
    render.run_system(system).unwrap();
    assert!(!render.resource::<TextMaterialNodes>().nodes.contains_key(&main_entity));
    assert!(render.get_entity(first).is_err() && render.get_entity(second).is_err());
}

/// What Bevy would draw of a text material as an element's box is taken out of what it draws with
/// materials; a UI material's stays.
#[test]
fn a_text_material_draws_no_box() {
    let mut main = World::new();
    let mut materials = Assets::<ShaderMaterial>::default();
    let letters_drawn = materials.add(material(ShaderKind::Text));
    let box_drawn = materials.add(material(ShaderKind::Ui));
    main.insert_resource(materials);
    let (text_element, ui_element) =
        (MainEntity::from(main.spawn_empty().id()), MainEntity::from(main.spawn_empty().id()));

    let mut render = render_world(main);
    let node = |material: &Handle<ShaderMaterial>| ExtractedUiMaterialNode::<ShaderMaterial> {
        stack_index: 0,
        transform: Affine2::IDENTITY,
        rect: bevy_math::Rect::new(0.0, 0.0, 10.0, 10.0),
        border: bevy_sprite::BorderRect::default(),
        border_radius: [[0.0; 4]; 2],
        material: material.id(),
        clip: None,
    };
    let (text_box, ui_box) = (render.spawn_empty().id(), render.spawn_empty().id());
    let mut boxes = ExtractedUiMaterialNodes::<ShaderMaterial>::default();
    boxes.uinodes.insert(
        text_element,
        (Entity::PLACEHOLDER, [(text_box, node(&letters_drawn))].into_iter().collect()),
    );
    boxes.uinodes.insert(
        ui_element,
        (Entity::PLACEHOLDER, [(ui_box, node(&box_drawn))].into_iter().collect()),
    );
    render.insert_resource(boxes);

    let system = render.register_system(unboxed);
    render.run_system(system).unwrap();
    let boxes = render.resource::<ExtractedUiMaterialNodes<ShaderMaterial>>();
    assert!(!boxes.uinodes.contains_key(&text_element));
    assert!(boxes.uinodes.contains_key(&ui_element));
    assert!(render.get_entity(text_box).is_err() && render.get_entity(ui_box).is_ok());
}

/// A text is extracted again as its material comes, changes or goes, and not in a frame where
/// nothing about it did.
#[test]
fn a_text_is_drawn_again_as_its_material_changes() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let element = world.bevy_world_mut().spawn((bevy_ui::Node::default(), Text::new("Hi"))).id();
    world.update_bevy().unwrap();
    let touched = |world: &AbyssWorld| {
        world.bevy_world().entity(element).get_ref::<ComputedNode>().unwrap().last_changed()
    };
    let mut before = touched(&world);
    let mut step = |world: &mut AbyssWorld, what: &str, expect: bool| {
        world.update_bevy().unwrap();
        let now = touched(world);
        assert_eq!(now != before, expect, "{what}");
        before = now;
    };
    step(&mut world, "nothing happened", false);

    let handle = world
        .bevy_world_mut()
        .resource_mut::<Assets<ShaderMaterial>>()
        .add(material(ShaderKind::Text));
    world.bevy_world_mut().entity_mut(element).insert(MaterialNode(handle.clone()));
    step(&mut world, "given a material", true);
    step(&mut world, "nothing happened", false);

    world
        .bevy_world_mut()
        .resource_mut::<Assets<ShaderMaterial>>()
        .get_mut(&handle)
        .unwrap()
        .values[0] = UVec4::ONE;
    step(&mut world, "its material changed", true);

    world.bevy_world_mut().entity_mut(element).remove::<MaterialNode<ShaderMaterial>>();
    step(&mut world, "its material gone", true);
    step(&mut world, "nothing happened", false);
}
