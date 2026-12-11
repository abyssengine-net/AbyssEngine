//! Outlines and glows: how far each pixel is from a letter's edge, how sheets and tags say them,
//! what each laid out letter is drawn with, and where its outline goes among what Bevy draws.

use bevy_camera::{Camera, Camera2d, RenderTargetInfo};
use bevy_color::Alpha;
use bevy_flair::parser::cssparser::ParserInput;
use bevy_render::MainWorld;
use bevy_render::sync_world::MainEntity;
use bevy_text::{GlyphAtlasInfo, PositionedGlyph};
use bevy_ui::Node;
use bevy_ui_render::{ExtractedGlyph, ExtractedUiNode};

use super::*;
use crate::ui::opacity::Faded;
use crate::ui::rich_text::parse;
use crate::ui::text_effects::{ShadowGlyphs, laid};
use crate::world::{AbyssWorld, WorldSetup};

/// A row's distances from an edge: a pixel half covered is on it, and one further out or in by as
/// many pixels as it is from it, below 0 inside.
#[test]
fn distances_are_signed_from_the_edge() {
    let row = [0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 0.5, 0.0, 0.0, 0.0];
    let found = distance::signed(&row, row.len(), 1);
    let expected = [3.0, 2.0, 1.0, 0.0, -1.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0];
    for (at, (found, expected)) in found.iter().zip(expected).enumerate() {
        assert!((found - expected).abs() < 1e-4, "pixel {at}: {found}, not {expected}");
    }

    // Down a column as along a row, and across both: the nearest of a square's pixels, wherever.
    let mut square = vec![0.0; 7 * 7];
    for y in 2..5 {
        for x in 2..5 {
            square[y * 7 + x] = 1.0;
        }
    }
    let found = distance::signed(&square, 7, 7);
    assert!((found[3] - 2.0).abs() < 1e-4, "above the square");
    assert!((found[0] - 8f32.sqrt()).abs() < 1e-4, "off its corner");
    assert!(found[3 * 7 + 3] < 0.0, "its middle is inside it");
}

/// A tile reaches its spread around its letter, bright inside it, about half on its edge, and dark
/// from its spread outside on, so what is empty around it is far from any letter.
#[test]
fn a_tile_is_bright_inside_and_dark_far_out() {
    let spread = 4;
    let tile = distance::tile(&[1.0], 1, 1, spread);
    let side = 1 + 2 * spread;
    assert_eq!(tile.len(), side * side);
    let middle = tile[spread * side + spread];
    assert!(middle > 128, "inside, {middle}");
    assert_eq!(tile[0], 0, "a corner is further than the spread");
    let row = &tile[spread * side..(spread + 1) * side];
    assert!(row[..=spread].windows(2).all(|pair| pair[0] <= pair[1]), "{row:?}");
    assert!(row[spread..].windows(2).all(|pair| pair[0] >= pair[1]), "{row:?}");
}

/// A text reaching further is given a wider spread, in steps, never past the most.
#[test]
fn the_spread_follows_the_reach() {
    assert_eq!(spread_for(0.5), 4);
    assert_eq!(spread_for(2.0), 4);
    assert_eq!(spread_for(3.0), 8);
    assert_eq!(spread_for(10.0), 12);
    assert_eq!(spread_for(500.0), MOST_SPREAD);
    let fitted = fit(vec![Bands { outline: 10.0, glow: 10.0, ..Bands::default() }], 12);
    assert_eq!((fitted[0].outline, fitted[0].glow), (10.0, 1.0));
}

fn read_band(text: &str) -> Result<TextBand, String> {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    let read = band(&mut parser, Color::WHITE).map_err(|error| format!("{error:?}"))?;
    parser.expect_exhausted().map_err(|error| format!("{error:?}"))?;
    Ok(read)
}

/// An outline or a glow is its width and its color in either order, the color its own where it
/// gives none, and `none` reaches nowhere.
#[test]
fn a_band_reads_its_width_and_color() {
    let dark = Color::srgb_u8(0x10, 0x10, 0x18);
    assert_eq!(read_band("2px #101018"), Ok(TextBand { width: 2.0, color: dark }));
    assert_eq!(read_band("#101018 2px"), Ok(TextBand { width: 2.0, color: dark }));
    assert_eq!(read_band("3px"), Ok(TextBand { width: 3.0, color: Color::WHITE }));
    assert_eq!(read_band("none").map(|band| band.width), Ok(0.0));
    assert_eq!(read_band("0").map(|band| band.width), Ok(0.0));
    for wrong in ["#101018", "-1px", "2px 3px", "2em #101018", "2px #101018 #101018"] {
        assert!(read_band(wrong).is_err(), "{wrong:?} is refused");
    }
}

/// `<outline>` and `<glow>` give what they hold an outline and a glow: their own where they say
/// nothing, a color as their value and a width as `width=`; anything else is no tag.
#[test]
fn tags_give_a_run_its_outline_and_glow() {
    let segments = parse("a <outline=#ff0000 width=3>b <glow>c</glow></outline>").unwrap();
    let red = TextBand { width: 3.0, color: Color::srgb_u8(255, 0, 0) };
    assert_eq!(segments[1].style.outline, Some(red));
    assert_eq!(segments[1].style.glow, None);
    assert_eq!(segments[2].style.outline, Some(red));
    assert_eq!(segments[2].style.glow, Some(TAG_GLOW));
    assert_eq!(parse("<outline>d</outline>").unwrap()[0].style.outline, Some(TAG_OUTLINE));
    for not_one in ["<outline width=wide>e", "<glow speed=2>e", "<outline=nothing>e"] {
        assert!(parse(not_one).is_none(), "{not_one:?} is shown as written");
    }
}

/// A world with a camera 800 by 600, its interface laid out, and a text element with `outline`.
fn stage(text: &str, outline: Option<TextOutline>) -> (AbyssWorld, Entity) {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = world.bevy_world_mut();
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 2.0 });
    bevy.spawn((Camera2d, camera));
    let mut element = bevy.spawn((Node::default(), Text::new(text)));
    if let Some(outline) = outline {
        element.insert(outline);
    }
    let element = element.id();
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }
    (world, element)
}

/// Each letter of an outlined text is given its tile, made once and shared by every letter drawn
/// from the same place, and its outline in the screen's pixels; a space none. A frame in which
/// nothing changed changes nothing, and a text with neither outline nor glow has nothing.
#[test]
fn an_outlined_text_s_letters_are_given_their_tiles() {
    let outline = TextOutline { width: 2.0, glow: 3.0, ..TextOutline::default() };
    let (mut world, element) = stage("oo o", Some(outline));
    let letters = world.bevy_world().get::<OutlinedLetters>(element).unwrap().clone();
    assert_eq!(letters.letters.len(), 4);
    assert!(!letters.pending);
    let tiles: Vec<Option<Tile>> =
        letters.letters.iter().map(|letter| letter.map(|(_, tile)| tile)).collect();
    assert!(tiles[0].is_some() && tiles[0] == tiles[1] && tiles[1] == tiles[3]);
    assert_eq!(tiles[2], None, "a space has no pixels");
    assert_eq!((letters.bands[0].outline, letters.bands[0].glow), (4.0, 6.0), "at twice the scale");
    assert_eq!(letters.spread, spread_for(10.0));
    assert_eq!(world.bevy_world().resource::<DistanceAtlas>().tiles.len(), 1);

    let touched = |world: &AbyssWorld| {
        let found = world.bevy_world().entity(element);
        let node = found.get_ref::<ComputedNode>().unwrap().last_changed();
        let letters = found.get_ref::<OutlinedLetters>().unwrap().last_changed();
        (node, letters)
    };
    let before = touched(&world);
    world.update_bevy().unwrap();
    assert_eq!(touched(&world), before, "nothing changed");

    let (plain_world, plain) = stage("oo", None);
    assert!(plain_world.bevy_world().get::<OutlinedLetters>(plain).is_none());
    assert!(plain_world.bevy_world().resource::<DistanceAtlas>().pages.is_empty());
}

/// A run's tag outlines its letters alone; taken off the element, its outline goes.
#[test]
fn a_run_s_tag_outlines_its_letters_alone() {
    let (mut world, element) = stage("ab <glow=#ffc040>cd</glow>", None);
    let letters = world.bevy_world().get::<OutlinedLetters>(element).unwrap().clone();
    let given: Vec<bool> = letters.letters.iter().map(Option::is_some).collect();
    assert_eq!(given, [false, false, false, true, true]);
    let glowing = letters.letters[3].unwrap().0 as usize;
    assert_eq!(letters.bands[glowing].glow, 16.0, "the tag's own, at twice the scale");

    world.bevy_world_mut().entity_mut(element).insert(Text::new("ab cd"));
    for _ in 0..2 {
        world.update_bevy().unwrap();
    }
    assert!(world.bevy_world().get::<OutlinedLetters>(element).is_none());
}

/// A letter laid out at `x`, drawn from `rect` of the atlas.
fn laid_out(x: f32, section: u32) -> PositionedGlyph {
    PositionedGlyph {
        position: Vec2::new(x, 0.0),
        atlas_info: GlyphAtlasInfo {
            texture: AssetId::default(),
            rect: bevy_math::Rect::new(0.0, 0.0, 8.0, 12.0),
            offset: Vec2::ZERO,
            is_alpha_mask: true,
        },
        section_index: section,
        line_index: 0,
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
                    color: LinearRgba::WHITE,
                    translation: Vec2::new(x, 0.0),
                    rect: bevy_math::Rect::new(0.0, 0.0, 8.0, 12.0),
                })
                .collect(),
        },
    }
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

/// Each outlined letter of a text's own batches is found in the order it was laid out, its
/// shadow's passed over: drawn between the shadow and the letters, from its tile's page, as large
/// as its tile, and faded with its letter's typewriter and its element, not its color, which says
/// only how far it fills the letter's inside. Kept until the element changes; then, with no outline
/// left, gone.
#[test]
fn outlines_are_drawn_between_a_text_s_shadow_and_letters() {
    let mut main = World::new();
    let page = |number| AssetId::<Image>::Uuid { uuid: bevy_asset::uuid::Uuid::from_u128(number) };
    let pages = [page(1), page(2)];
    let tile = |page: usize, x: u32| Tile { page: pages[page], corner: UVec2::new(x, 0) };
    let bands = Bands { outline: 2.0, outline_color: LinearRgba::BLACK, ..Bands::default() };
    let letters = OutlinedLetters {
        bands: vec![bands],
        letters: vec![Some((0, tile(0, 0))), None, Some((0, tile(1, 40)))],
        spread: 4,
        pending: false,
    };
    let layout = TextLayoutInfo {
        glyphs: vec![laid_out(10.0, 0), laid_out(20.0, 0), laid_out(30.0, 0)],
        ..TextLayoutInfo::default()
    };
    let mut typed = laid(Vec2::new(30.0, 0.0));
    typed.alpha = 0.5;
    let looks = GlyphLooks { letters: vec![typed], still: false };
    let element = main.spawn((letters, layout, looks)).id();
    let mut faded = Faded::default();
    faded.0.insert(element, 0.5);
    main.insert_resource(faded);

    let mut render = World::new();
    let mut given = MainWorld::default();
    *given = main;
    render.insert_resource(given);
    render.init_resource::<ExtractedUiNodes>();
    render.init_resource::<ShadowGlyphs>();
    render.init_resource::<OutlineNodes>();
    let mut text_batch = batch(&[10.0, 20.0]);
    if let ExtractedUiItem::Glyphs { glyphs } = &mut text_batch.item {
        // A transparent text still shows its outline.
        glyphs[0].color.set_alpha(0.0);
    }
    let made = extracted(
        &mut render,
        element,
        vec![batch(&[10.0, 20.0, 30.0]), text_batch, batch(&[30.0])],
    );
    let main_entity = MainEntity::from(element);
    render.resource_mut::<ShadowGlyphs>().0.insert(main_entity, vec![made[0]]);
    let system = render.register_system(outlined);
    render.run_system(system).unwrap();

    let depths: Vec<f32> = render.resource::<ExtractedUiNodes>().uinodes[&main_entity]
        .1
        .values()
        .map(|node| node.z_order)
        .collect();
    assert_eq!(depths, [1.06, 1.06 + LETTERS_ABOVE, 1.06 + LETTERS_ABOVE]);
    let kept = &render.resource::<OutlineNodes>().nodes[&main_entity].1;
    assert_eq!(kept.len(), 2, "a run for each batch with outlined letters");
    let (first, second) = (&kept[0].1, &kept[1].1);
    assert_eq!(first.z_order, 1.06 + OUTLINES_ABOVE);
    assert_eq!((first.page, second.page), (pages[0], pages[1]));
    assert_eq!(first.letters.len(), 1);
    assert_eq!(first.letters[0].translation, Vec2::new(10.0, 0.0));
    assert_eq!(first.letters[0].size, Vec2::new(16.0, 20.0), "the letter and its spread");
    assert_eq!(first.letters[0].alpha, 0.5, "its element's fade, not its color's");
    assert_eq!(first.letters[0].fill, 0.0, "a transparent letter is only ringed");
    assert_eq!(second.letters[0].fill, 1.0, "an opaque one is filled under");
    assert_eq!(second.letters[0].corner, Vec2::new(40.0, 0.0));
    assert_eq!(second.letters[0].alpha, 0.25, "its typewriter's and its element's");
    let drawn_as: Vec<Entity> = kept.iter().map(|(render, _)| *render).collect();

    // A frame the element did not change keeps them.
    render.resource_mut::<ExtractedUiNodes>().changed.clear();
    render.run_system(system).unwrap();
    assert!(render.resource::<OutlineNodes>().nodes.contains_key(&main_entity));

    render.resource_mut::<MainWorld>().entity_mut(element).remove::<OutlinedLetters>();
    render.resource_mut::<ExtractedUiNodes>().changed.insert(main_entity);
    render.run_system(system).unwrap();
    assert!(!render.resource::<OutlineNodes>().nodes.contains_key(&main_entity));
    assert!(drawn_as.iter().all(|entity| render.get_entity(*entity).is_err()));
}

/// The outline shader composes and validates for a native GPU, WebGPU and WebGL2.
#[test]
fn the_outline_shader_compiles_for_every_gpu() {
    use crate::shading::variants::{Compiler, Device, Variant};

    let folder = std::env::temp_dir().join("abyss-text-outline-compiles");
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(&folder).unwrap();
    std::fs::write(folder.join("outline.wesl"), include_str!("../shaders/text_outline.wesl"))
        .unwrap();
    let view = || {
        [Shader::from_wesl(
            "struct View { clip_from_world: mat4x4<f32>, }\n",
            "embedded://bevy_render/view.wesl",
        )]
    };
    for device in [Device::native(), Device::webgpu(), Device::webgl2()] {
        let mut compiler =
            Compiler::new(view(), device, &[(String::new(), folder.clone())]).unwrap();
        let compiled = compiler.compile("outline.wesl", &Variant::parse("").unwrap());
        assert!(compiled.is_ok_and(|bytes| !bytes.is_empty()), "{device:?}");
    }
}

/// A sheet gives an element its outline and glow by their shorthands, and a glow given as it is
/// hovered grows from none over its transition.
#[test]
fn a_sheet_s_glow_grows_over_its_transition() {
    use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};

    let folder = std::env::temp_dir().join(format!("abyss-ui-outline-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/title.css"),
        ".title { -abyss-text-outline: 2px #101018; transition: -abyss-text-glow-width 0.2s linear; }\n\
         .title.lit { -abyss-text-glow: 12px #ffc040; }",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/title.css".into()] })).id();
    let title = bevy
        .spawn((Node::default(), Text::new("Title"), UiClasses("title".into()), ChildOf(root)))
        .id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let outline = |world: &AbyssWorld| world.bevy_world().get::<TextOutline>(title).copied();
    let until = |world: &mut AbyssWorld, done: &dyn Fn(&AbyssWorld) -> bool| {
        for _ in 0..800 {
            world.update_bevy().unwrap();
            if done(world) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    };
    let dark = Color::srgb_u8(0x10, 0x10, 0x18);
    until(&mut world, &|world| {
        outline(world).is_some_and(|now| now.width == 2.0 && now.color == dark && now.glow == 0.0)
    });

    world.bevy_world_mut().entity_mut(title).insert(UiClasses("title lit".into()));
    until(&mut world, &|world| outline(world).is_some_and(|now| now.glow > 0.0 && now.glow < 12.0));
    until(&mut world, &|world| {
        outline(world).is_some_and(|now| {
            now.glow == 12.0 && now.glow_color == Color::srgb_u8(0xff, 0xc0, 0x40)
        })
    });
    let _ = std::fs::remove_dir_all(folder);
}
