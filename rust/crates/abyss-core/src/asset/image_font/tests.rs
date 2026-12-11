//! A font made from pictures: its letters found by their characters, drawn by swash as Bevy draws
//! them, at its size and others, the tinted ones listed, and what cannot be made refused.

use image::{Rgba, RgbaImage};
use swash::scale::{Render, ScaleContext, Source, StrikeWith, image::Content};
use swash::{FontRef, GlyphId};

use super::*;
use crate::ui::tinted_letters::tinted_glyphs;

/// A page with a white letter of two levels, an outline's and a fill's, at 0, 0, 10 x 12; and a
/// red icon at 20, 0, 8 x 8.
fn page() -> RgbaImage {
    let mut page = RgbaImage::new(32, 16);
    for y in 0..12 {
        for x in 0..10 {
            let inner = (2..8).contains(&x) && (2..10).contains(&y);
            page.put_pixel(x, y, Rgba([255, 255, 255, if inner { 254 } else { 105 }]));
        }
    }
    for y in 0..8 {
        for x in 20..28 {
            page.put_pixel(x, y, Rgba([220, 20, 20, 255]));
        }
    }
    page
}

fn letter(character: char, x: u32, width: u32, height: u32, advance: i32) -> ImageLetterSpec {
    ImageLetterSpec {
        character: character as u32,
        page: 0,
        x,
        y: 0,
        width,
        height,
        left: 1,
        top: 10,
        advance,
        tint: None,
    }
}

fn spec() -> ImageFontSpec {
    ImageFontSpec {
        family: "Test Pictures".into(),
        size: 24,
        ascent: 18,
        descent: 6,
        line_gap: 0,
        pages: vec![],
        letters: vec![
            letter('A', 0, 10, 12, 12),
            letter('B', 20, 8, 8, 10),
            letter(' ', 0, 0, 0, 7),
            letter('\n', 0, 10, 12, 30),
        ],
        kerning: vec![['A' as i32, 'B' as i32, -2]],
    }
}

/// Renders `glyph` of `font` at `size` as Bevy does: an outline in color, a picture, an outline.
fn rendered(font: &FontRef, size: f32, glyph: GlyphId) -> Option<swash::scale::image::Image> {
    let mut context = ScaleContext::new();
    let mut scaler = context.builder(*font).size(size).build();
    Render::new(&[
        Source::ColorOutline(0),
        Source::ColorBitmap(StrikeWith::BestFit),
        Source::Outline,
    ])
    .format(swash::zeno::Format::Alpha)
    .render(&mut scaler, glyph)
}

/// Each letter is found by its character, a control is not; drawn at the font's size its picture
/// is its own, its levels kept, and at half its size half as large; a space is drawn as nothing;
/// and the letter whose pixels are all white is the one the text's color tints.
#[test]
fn a_font_made_from_pictures_draws_its_letters() {
    let bytes = build_from(&spec(), &[page()]).unwrap();
    let font = FontRef::from_index(&bytes, 0).expect("a font swash reads");
    let charmap = font.charmap();
    let (a, b, space) = (charmap.map('A'), charmap.map('B'), charmap.map(' '));
    assert!(a != 0 && b != 0 && space != 0 && a != b);
    assert_eq!(charmap.map('\n'), 0, "a control is no letter of it");
    assert_eq!(charmap.map('Z'), 0);

    let drawn = rendered(&font, 24.0, a).expect("its picture");
    assert_eq!(drawn.content, Content::Color);
    assert_eq!((drawn.placement.width, drawn.placement.height), (10, 12));
    assert_eq!((drawn.placement.left, drawn.placement.top), (1, 10));
    let alpha = |x: usize, y: usize| drawn.data[(y * 10 + x) * 4 + 3];
    assert_eq!((alpha(0, 0), alpha(4, 5)), (105, 254), "both levels as drawn");

    let half = rendered(&font, 12.0, a).expect("its picture, smaller");
    assert_eq!((half.placement.width, half.placement.height), (5, 6));

    let gap = rendered(&font, 24.0, space).expect("a space renders, as nothing");
    assert_eq!(gap.placement.width * gap.placement.height, 0);

    let advances = font.glyph_metrics(&[]).scale(24.0);
    assert_eq!((advances.advance_width(a), advances.advance_width(space)), (12.0, 7.0));
    assert_eq!(tinted_glyphs(&bytes), Some(vec![a]), "the red icon keeps its colors");
}

/// An importer's word on tinting wins over the pixels.
#[test]
fn an_importer_says_which_letters_are_tinted() {
    let mut said = spec();
    said.letters[0].tint = Some(false);
    said.letters[1].tint = Some(true);
    let bytes = build_from(&said, &[page()]).unwrap();
    let font = FontRef::from_index(&bytes, 0).unwrap();
    assert_eq!(tinted_glyphs(&bytes), Some(vec![font.charmap().map('B')]));
}

/// The font's tables are where its directory says, and the whole sums to the format's number; its
/// kerning pairs are kept by their glyphs; a font of no table of the engine's has no tinted glyphs.
#[test]
fn the_font_is_whole() {
    let bytes = build_from(&spec(), &[page()]).unwrap();
    assert_eq!(checksum(&bytes), 0xB1B0_AFBA);
    let font = FontRef::from_index(&bytes, 0).unwrap();
    let (a, b) = (font.charmap().map('A'), font.charmap().map('B'));
    let kern = font.table(swash::tag_from_bytes(b"kern")).expect("a kern table");
    // One subtable of one pair, after the table's header and the subtable's.
    let pair = &kern[4 + 14..4 + 20];
    assert_eq!(pair, [0, a as u8, 0, b as u8, 0xFF, 0xFE]);
    assert_eq!(tinted_glyphs(&bytes[..12]), None);
}

/// What cannot be made is refused, saying why: a size of none or more than a byte, a letter past
/// its page or on a page it has not, a picture too large.
#[test]
fn what_cannot_be_made_is_refused() {
    let refused = |change: &dyn Fn(&mut ImageFontSpec)| {
        let mut wrong = spec();
        change(&mut wrong);
        build_from(&wrong, &[page()]).unwrap_err().to_string()
    };
    assert!(refused(&|spec| spec.size = 0).contains("size"));
    assert!(refused(&|spec| spec.size = 256).contains("size"));
    assert!(refused(&|spec| spec.letters[0].x = 30).contains("reaches past"));
    assert!(refused(&|spec| spec.letters[0].page = 3).contains("page 3"));
    let mut big = spec();
    big.letters[0].width = 300;
    let wide = RgbaImage::new(400, 16);
    assert!(build_from(&big, &[wide]).unwrap_err().to_string().contains("more than 255"));
}
