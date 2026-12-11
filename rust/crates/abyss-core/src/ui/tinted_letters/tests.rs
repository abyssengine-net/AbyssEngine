//! Letters of a font made from pictures that the text's color tints: found where Bevy put them,
//! and given their run's color as they are extracted.

use bevy_asset::Assets;
use bevy_camera::{Camera, Camera2d, RenderTargetInfo};
use bevy_color::Color;
use bevy_math::{Affine2, Rect, UVec2, Vec2};
use bevy_text::{FontSize, FontSource, TextFont};
use bevy_ui::Node;
use bevy_ui::widget::Text;
use bevy_ui_render::{ExtractedGlyph, ExtractedUiNode};
use image::{Rgba, RgbaImage};

use super::*;
use crate::asset::image_font::{ImageFontSpec, ImageLetterSpec, build_from};
use crate::world::{AbyssWorld, WorldSetup};

/// A font of a white letter, A, and a red icon, B, each 8 x 8, drawn at 16 pixels.
fn pictures() -> Vec<u8> {
    let mut page = RgbaImage::new(16, 8);
    for y in 0..8 {
        for x in 0..8 {
            page.put_pixel(x, y, Rgba([255, 255, 255, 200]));
            page.put_pixel(x + 8, y, Rgba([220, 20, 20, 255]));
        }
    }
    let letter = |character: char, x: u32| ImageLetterSpec {
        character: character as u32,
        x,
        width: 8,
        height: 8,
        top: 10,
        advance: 9,
        ..ImageLetterSpec::default()
    };
    let spec = ImageFontSpec {
        family: "Tinted Test".into(),
        size: 16,
        ascent: 12,
        descent: 4,
        letters: vec![letter('A', 0), letter('B', 8)],
        ..ImageFontSpec::default()
    };
    build_from(&spec, &[page]).unwrap()
}

/// Bevy puts a font's letters in its atlases as a text in it is laid out; the engine finds where
/// the tinted one is, and not the icon.
#[test]
fn a_tinted_letter_is_found_where_bevy_put_it() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = world.bevy_world_mut();
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));
    let font = bevy.resource_mut::<Assets<Font>>().add(Font::from_bytes(pictures()));
    let element = bevy
        .spawn((
            Node::default(),
            Text::new("AB"),
            TextFont {
                font: FontSource::Handle(font),
                font_size: FontSize::Px(16.0),
                ..TextFont::default()
            },
            TextColor(Color::srgb(0.0, 1.0, 0.0)),
        ))
        .id();
    for _ in 0..4 {
        world.update_bevy().unwrap();
    }
    let layout = world.bevy_world().get::<TextLayoutInfo>(element).unwrap().clone();
    assert_eq!(layout.glyphs.len(), 2);
    let place = |at: usize| {
        let glyph = &layout.glyphs[at].atlas_info;
        (glyph.texture, glyph.rect.as_urect())
    };
    let found = world.bevy_world().resource::<TintedAtlases>();
    assert!(found.places.contains(&place(0)), "the white letter");
    assert!(!found.places.contains(&place(1)), "the red icon keeps its colors");
    assert!(found.images.contains(&place(0).0));
}

/// A batch of letters at `xs`, white as Bevy extracts a letter drawn in color.
fn batch(image: AssetId<Image>, rects: &[Rect]) -> ExtractedUiNode {
    ExtractedUiNode {
        z_order: 1.06,
        image,
        clip: None,
        transform: Affine2::IDENTITY,
        item: ExtractedUiItem::Glyphs {
            glyphs: rects
                .iter()
                .enumerate()
                .map(|(at, rect)| ExtractedGlyph {
                    color: LinearRgba::WHITE,
                    translation: Vec2::new(at as f32 * 10.0, 0.0),
                    rect: *rect,
                })
                .collect(),
        },
    }
}

fn colors(node: &ExtractedUiNode) -> Vec<LinearRgba> {
    match &node.item {
        ExtractedUiItem::Glyphs { glyphs } => glyphs.iter().map(|glyph| glyph.color).collect(),
        ExtractedUiItem::Node { .. } => Vec::new(),
    }
}

/// A tinted letter takes the color of its run, found by its place among the text's own letters,
/// across its batches; an icon stays white, and the shadow keeps its own color.
#[test]
fn a_tinted_letter_takes_its_run_s_color() {
    let atlas = AssetId::<Image>::Uuid { uuid: bevy_asset::uuid::Uuid::from_u128(5) };
    let letter = Rect::new(0.0, 0.0, 8.0, 8.0);
    let icon = Rect::new(8.0, 0.0, 16.0, 8.0);
    let mut found = TintedAtlases::default();
    found.images.insert(atlas);
    found.places.insert((atlas, letter.as_urect()));

    let mut world = World::new();
    let (shadow, first, second) =
        (world.spawn_empty().id(), world.spawn_empty().id(), world.spawn_empty().id());
    let mut extracted = bevy_ecs::entity::EntityIndexMap::default();
    extracted.insert(shadow, batch(atlas, &[letter, icon, letter]));
    extracted.insert(first, batch(atlas, &[letter, icon]));
    extracted.insert(second, batch(atlas, &[letter]));
    let red = LinearRgba::RED;
    let blue = LinearRgba::BLUE;
    tint_text(&found, &mut extracted, &[shadow], |at| Some(if at < 2 { red } else { blue }));

    let white = LinearRgba::WHITE;
    assert_eq!(colors(&extracted[&shadow]), [white, white, white], "the shadow's are its own");
    assert_eq!(colors(&extracted[&first]), [red, white]);
    assert_eq!(colors(&extracted[&second]), [blue], "the third letter, of the second run");
}
