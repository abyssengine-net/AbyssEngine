//! A font made from pictures of its letters, as a bitmap font's importer describes one
//! ([`ImageFontSpec`]): an OpenType font the text is laid out and drawn with as with any other.
//!
//! # Its letters as pictures in the font
//!
//! Bevy draws a letter from what swash renders of its font: an outline in color, a picture in
//! color, or an outline, in that order (bevy_text 0.20.1, `src/font_atlas.rs:204-208`). So each
//! letter's picture is kept in the font's color bitmaps, a `CBLC` and `CBDT` of one size, each a PNG
//! (format 17), which swash scales to the size the text is drawn at (swash 0.2.10,
//! `src/scale/mod.rs:664-760`), as an emoji font keeps its pictures. A letter with no picture, a
//! space, has an empty outline in a `glyf` beside it: swash renders that where a letter has no
//! picture, as it renders any font's space, and Bevy would refuse a letter swash renders nothing
//! of.
//!
//! The font is laid out in its own size's pixels: its units per em are the pixels it was drawn at,
//! times as many as make at least 16 (the least the format allows), so its advances and kerning
//! keep the importer's whole pixels at that size.
//!
//! # Letters the text's color tints
//!
//! Bevy draws a letter in color as it is, white where the text is any color (bevy_ui_render 0.20.1,
//! `src/lib.rs:1549-1551`). A bitmap font's letters are mostly white with their shape in their
//! alpha, drawn in the text's color, and its icons are pictures drawn as they are. Which letters
//! the text's color tints is kept in a table of the engine's ([`TINTED_TABLE`]), which the engine
//! reads as it draws (`crate::ui::tinted_letters`). Unless the importer says, a letter is tinted
//! when every pixel it shows is pure white.

use std::collections::BTreeMap;
use std::path::Path;

use serde::Deserialize;

use crate::{AbyssError, AbyssResult};

pub use crate::ui::tinted_letters::TINTED_TABLE;

/// The most pixels a letter's picture or the font's size can be: the bitmaps' metrics are bytes.
const MOST_PIXELS: u32 = 255;

/// A font made from pictures of its letters, as an importer describes it.
#[derive(Clone, Debug, Default, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ImageFontSpec {
    /// The family the font is named by, as a sheet's `font-family` can name it.
    pub family: String,
    /// The size its letters were drawn at, in pixels a line of text of that size is tall.
    pub size: u32,
    /// How far its letters reach above the line they stand on, in its pixels.
    pub ascent: i32,
    /// How far below, in its pixels.
    pub descent: i32,
    /// The pixels left between one line's descent and the next line's ascent.
    #[serde(default)]
    pub line_gap: i32,
    /// The pictures its letters are on, by their paths.
    pub pages: Vec<String>,
    /// Its letters.
    pub letters: Vec<ImageLetterSpec>,
    /// How much nearer, or further when above 0, a letter stands after another, in pixels: the
    /// first's character, the second's, and the pixels.
    #[serde(default)]
    pub kerning: Vec<[i32; 3]>,
}

/// A letter of an [`ImageFontSpec`]: its character and where its picture is.
#[derive(Clone, Debug, Default, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ImageLetterSpec {
    /// The character it is, its Unicode number.
    pub character: u32,
    /// The page its picture is on, by its index among the font's pages.
    #[serde(default)]
    pub page: usize,
    /// Where its picture starts on the page, in the page's pixels from its left.
    pub x: u32,
    /// Where its picture starts on the page, in the page's pixels from its top.
    pub y: u32,
    /// How wide its picture is, in pixels; 0 for a letter with none, a space.
    pub width: u32,
    /// How tall its picture is, in pixels; 0 for a letter with none.
    pub height: u32,
    /// How far right of where the letter starts its picture starts, in pixels.
    pub left: i32,
    /// How far above the line its picture's top is, in pixels.
    pub top: i32,
    /// How far the next letter starts after it, in pixels.
    pub advance: i32,
    /// Whether the text's color tints it; none for the engine to say, by its pixels.
    #[serde(default)]
    pub tint: Option<bool>,
}

/// A letter's picture, cut from its page, and what it is drawn with.
struct Letter {
    character: u32,
    picture: Option<image::RgbaImage>,
    left: i32,
    top: i32,
    advance: i32,
    tinted: bool,
}

/// The font `spec` describes, as the bytes of an OpenType font, its pages read from where it says.
///
/// # Errors
///
/// [`AbyssError::InvalidFont`] for a size of 0 or above 255, a page that cannot be read, a letter
/// whose picture is not on its page, or a picture wider or taller than 255 pixels.
pub fn build(spec: &ImageFontSpec) -> AbyssResult<Vec<u8>> {
    let pages: Vec<image::RgbaImage> = spec
        .pages
        .iter()
        .map(|path| {
            image::open(Path::new(path)).map(|page| page.to_rgba8()).map_err(|error| {
                AbyssError::InvalidFont(format!("the font's page {path} cannot be read: {error}"))
            })
        })
        .collect::<AbyssResult<_>>()?;
    build_from(spec, &pages)
}

/// The font `spec` describes, as JSON, as the bytes of an OpenType font; see [`build`].
///
/// # Errors
///
/// As [`build`], and [`AbyssError::InvalidFont`] for JSON that describes no font.
pub fn build_json(spec: &str) -> AbyssResult<Vec<u8>> {
    let spec: ImageFontSpec = serde_json::from_str(spec)
        .map_err(|error| AbyssError::InvalidFont(format!("the font's description: {error}")))?;
    build(&spec)
}

/// The font `spec` describes with its pages as `pages`, as the bytes of an OpenType font.
///
/// # Errors
///
/// As [`build`], but for reading the pages.
pub fn build_from(spec: &ImageFontSpec, pages: &[image::RgbaImage]) -> AbyssResult<Vec<u8>> {
    let invalid = |why: String| AbyssError::InvalidFont(format!("the font {}: {why}", spec.family));
    if spec.size == 0 || spec.size > MOST_PIXELS {
        return Err(invalid(format!("a size of {} pixels, not 1 to 255", spec.size)));
    }
    let mut letters: BTreeMap<u32, Letter> = BTreeMap::new();
    for written in &spec.letters {
        if !drawable(written.character) || letters.contains_key(&written.character) {
            continue;
        }
        let picture = if written.width == 0 || written.height == 0 {
            None
        } else {
            let page = pages.get(written.page).ok_or_else(|| {
                invalid(format!(
                    "U+{:04X} is on page {}, which it has not",
                    written.character, written.page
                ))
            })?;
            let fits =
                written.x.checked_add(written.width).is_some_and(|right| right <= page.width())
                    && written
                        .y
                        .checked_add(written.height)
                        .is_some_and(|bottom| bottom <= page.height());
            if !fits {
                return Err(invalid(format!(
                    "U+{:04X} reaches past its page's {} x {} pixels",
                    written.character,
                    page.width(),
                    page.height()
                )));
            }
            if written.width > MOST_PIXELS || written.height > MOST_PIXELS {
                return Err(invalid(format!(
                    "U+{:04X} is {} x {} pixels, more than 255",
                    written.character, written.width, written.height
                )));
            }
            Some(
                image::imageops::crop_imm(
                    page,
                    written.x,
                    written.y,
                    written.width,
                    written.height,
                )
                .to_image(),
            )
        };
        let tinted = written.tint.unwrap_or_else(|| picture.as_ref().is_some_and(all_white));
        letters.insert(
            written.character,
            Letter {
                character: written.character,
                picture,
                left: written.left,
                top: written.top,
                advance: written.advance,
                tinted,
            },
        );
    }
    write(spec, letters.into_values().collect())
}

/// Whether a font can map `character`: none of the controls, surrogates or non-characters, which
/// a text lays out itself or never holds.
fn drawable(character: u32) -> bool {
    char::from_u32(character).is_some_and(|read| !read.is_control())
        && !(0xFDD0..=0xFDEF).contains(&character)
        && character & 0xFFFE != 0xFFFE
}

/// Whether every pixel `picture` shows is pure white: a letter whose shape is all in its alpha.
fn all_white(picture: &image::RgbaImage) -> bool {
    let mut shows = false;
    for pixel in picture.pixels() {
        if pixel[3] == 0 {
            continue;
        }
        if pixel[0] != 255 || pixel[1] != 255 || pixel[2] != 255 {
            return false;
        }
        shows = true;
    }
    shows
}

/// Big-endian bytes, as every table is written.
#[derive(Default)]
struct Bytes(Vec<u8>);

impl Bytes {
    fn u8(&mut self, value: u8) -> &mut Self {
        self.0.push(value);
        self
    }
    fn i8(&mut self, value: i32) -> &mut Self {
        self.u8(value.clamp(-128, 127) as i8 as u8)
    }
    fn u16(&mut self, value: u32) -> &mut Self {
        self.0.extend_from_slice(&(value.min(0xFFFF) as u16).to_be_bytes());
        self
    }
    fn i16(&mut self, value: i32) -> &mut Self {
        self.0.extend_from_slice(&(value.clamp(-32768, 32767) as i16).to_be_bytes());
        self
    }
    fn u32(&mut self, value: u32) -> &mut Self {
        self.0.extend_from_slice(&value.to_be_bytes());
        self
    }
    fn i64(&mut self, value: i64) -> &mut Self {
        self.0.extend_from_slice(&value.to_be_bytes());
        self
    }
    fn tag(&mut self, tag: &[u8; 4]) -> &mut Self {
        self.0.extend_from_slice(tag);
        self
    }
    fn bytes(&mut self, bytes: &[u8]) -> &mut Self {
        self.0.extend_from_slice(bytes);
        self
    }
}

/// The font's tables, from its letters sorted by character.
fn write(spec: &ImageFontSpec, letters: Vec<Letter>) -> AbyssResult<Vec<u8>> {
    // Glyph 0 is the font's missing letter, then those with a picture, then those without: the
    // pictured ones one run of glyphs, as the bitmaps index them.
    let (pictured, plain): (Vec<Letter>, Vec<Letter>) =
        letters.into_iter().partition(|letter| letter.picture.is_some());
    let glyphs: Vec<Letter> = pictured.into_iter().chain(plain).collect();
    let pictures = glyphs.iter().filter(|letter| letter.picture.is_some()).count() as u32;
    let count = glyphs.len() as u32 + 1;
    if count > 0xFFFF {
        return Err(AbyssError::InvalidFont(format!(
            "the font {} has too many letters",
            spec.family
        )));
    }
    let id_of: BTreeMap<u32, u32> =
        glyphs.iter().enumerate().map(|(at, letter)| (letter.character, at as u32 + 1)).collect();

    let scale = 16u32.div_ceil(spec.size).max(1) as i32;
    let units = |pixels: i32| pixels.saturating_mul(scale);
    let size = spec.size as i32;
    let missing_advance = size / 2;
    let widest =
        glyphs.iter().map(|letter| letter.advance).chain([missing_advance]).max().unwrap_or(0);

    let mut tables: Vec<([u8; 4], Vec<u8>)> = Vec::new();

    // OS/2, version 4.
    let first = glyphs.first().map_or(0x20, |letter| letter.character);
    let last = glyphs.last().map_or(0x20, |letter| letter.character);
    let mut os2 = Bytes::default();
    os2.u16(4).i16(units(widest / 2)).u16(400).u16(5).u16(0);
    for value in
        [size * 2 / 3, size * 2 / 3, 0, size / 7, size * 2 / 3, size * 2 / 3, 0, size * 7 / 20]
    {
        os2.i16(units(value));
    }
    os2.i16(units((size / 20).max(1))).i16(units(spec.ascent / 3)).i16(0).bytes(&[0; 10]);
    os2.u32(1).u32(0).u32(0).u32(0).tag(b"NONE");
    // Regular, and its typographic metrics are its lines'.
    os2.u16(0x40 | 0x80).u16(first.min(0xFFFF)).u16(last.min(0xFFFF));
    os2.i16(units(spec.ascent)).i16(-units(spec.descent)).i16(units(spec.line_gap));
    os2.u16(units(spec.ascent).max(0) as u32).u16(units(spec.descent).max(0) as u32);
    os2.u32(1).u32(0).i16(units(size / 2)).i16(units(spec.ascent * 9 / 10)).u16(0).u16(0x20);
    os2.u16(if spec.kerning.is_empty() { 1 } else { 2 });
    tables.push((*b"OS/2", os2.0));

    // The bitmaps: one size, each pictured glyph a PNG with its small metrics.
    let mut data = Bytes::default();
    data.u16(3).u16(0);
    let mut offsets = Vec::with_capacity(pictures as usize + 1);
    for letter in glyphs.iter().filter(|letter| letter.picture.is_some()) {
        let picture = letter.picture.as_ref().expect("pictured");
        offsets.push(data.0.len() as u32 - 4);
        data.u8(picture.height() as u8)
            .u8(picture.width() as u8)
            .i8(letter.left)
            .i8(letter.top)
            .u8(letter.advance.clamp(0, 255) as u8);
        let png = png_of(picture)?;
        data.u32(png.len() as u32).bytes(&png);
    }
    offsets.push(data.0.len() as u32 - 4);
    let mut location = Bytes::default();
    location.u16(3).u16(0).u32(1);
    // The size: its index subtables after it, from the start of the table.
    let array_at = 8 + 48;
    let subtables = u32::from(pictures > 0);
    let index_size = if pictures > 0 { 8 + 8 + 4 * (pictures + 1) } else { 0 };
    location.u32(array_at).u32(index_size).u32(subtables).u32(0);
    let lines = |bytes: &mut Bytes| {
        bytes.i8(spec.ascent).i8(-spec.descent).u8(widest.clamp(0, 255) as u8);
        bytes.i8(1).i8(0).i8(0).i8(0).i8(0).i8(spec.ascent).i8(-spec.descent).i8(0).i8(0);
    };
    lines(&mut location);
    lines(&mut location);
    location.u16(if pictures > 0 { 1 } else { 0 }).u16(pictures.max(1));
    location.u8(spec.size as u8).u8(spec.size as u8).u8(32).u8(0x01);
    if pictures > 0 {
        location.u16(1).u16(pictures).u32(8);
        // Index format 1, every offset a whole number of bytes; image format 17, a PNG.
        location.u16(1).u16(17).u32(4);
        for offset in &offsets {
            location.u32(*offset);
        }
    }
    tables.push((*b"CBDT", data.0));
    tables.push((*b"CBLC", location.0));

    // The engine's: which glyphs the text's color tints.
    let mut tinted = Bytes::default();
    let tinting: Vec<u32> = glyphs
        .iter()
        .enumerate()
        .filter(|(_, letter)| letter.tinted)
        .map(|(at, _)| at as u32 + 1)
        .collect();
    tinted.u16(1).u16(tinting.len() as u32);
    for glyph in tinting {
        tinted.u16(glyph);
    }
    tables.push((TINTED_TABLE, tinted.0));

    tables.push((*b"cmap", cmap(&id_of)));

    // Empty outlines: a glyph with no picture renders as nothing, as a space does.
    tables.push((*b"glyf", vec![0; 4]));

    let mut head = Bytes::default();
    head.u16(1).u16(0).u32(0x0001_0000).u32(0).u32(0x5F0F_3CF5);
    // Its baseline at 0, its left side bearings at 0, whole pixels per em.
    head.u16(0x0001 | 0x0002 | 0x0008).u16((spec.size as i32 * scale) as u32);
    head.i64(0).i64(0);
    let (lowest, highest) = glyphs
        .iter()
        .filter_map(|letter| letter.picture.as_ref().map(|picture| (letter, picture)))
        .fold((0, 0), |(low, high), (letter, picture)| {
            (low.min(letter.top - picture.height() as i32), high.max(letter.top))
        });
    head.i16(0).i16(units(lowest)).i16(units(widest)).i16(units(highest));
    head.u16(0).u16(spec.size.min(8)).i16(2).i16(0).i16(0);
    tables.push((*b"head", head.0));

    let mut hhea = Bytes::default();
    hhea.u32(0x0001_0000)
        .i16(units(spec.ascent))
        .i16(-units(spec.descent))
        .i16(units(spec.line_gap));
    hhea.u16(units(widest).max(0) as u32).i16(0).i16(0).i16(units(widest)).i16(1).i16(0).i16(0);
    hhea.i16(0).i16(0).i16(0).i16(0).i16(0).u16(count);
    tables.push((*b"hhea", hhea.0));

    let mut hmtx = Bytes::default();
    hmtx.u16(units(missing_advance).max(0) as u32).i16(0);
    for letter in &glyphs {
        hmtx.u16(units(letter.advance).max(0) as u32).i16(units(letter.left));
    }
    tables.push((*b"hmtx", hmtx.0));

    if !spec.kerning.is_empty() {
        tables.push((*b"kern", kern(&spec.kerning, &id_of, scale)));
    }

    let mut loca = Bytes::default();
    for _ in 0..=count {
        loca.u16(0);
    }
    tables.push((*b"loca", loca.0));

    let mut maxp = Bytes::default();
    maxp.u32(0x0001_0000).u16(count).u16(0).u16(0).u16(0).u16(0).u16(2);
    for _ in 0..8 {
        maxp.u16(0);
    }
    tables.push((*b"maxp", maxp.0));

    tables.push((*b"name", name(&spec.family)));

    let mut post = Bytes::default();
    post.u32(0x0003_0000).u32(0).i16(-units((size / 10).max(1))).i16(units((size / 20).max(1)));
    post.u32(0).u32(0).u32(0).u32(0).u32(0);
    tables.push((*b"post", post.0));

    Ok(sfnt(tables))
}

/// A picture as a PNG.
fn png_of(picture: &image::RgbaImage) -> AbyssResult<Vec<u8>> {
    let mut png = std::io::Cursor::new(Vec::new());
    picture.write_to(&mut png, image::ImageFormat::Png).map_err(|error| {
        AbyssError::InvalidFont(format!("a letter could not be written: {error}"))
    })?;
    Ok(png.into_inner())
}

/// The character map: Unicode's whole range in format 12, and its first plane in format 4 too,
/// which some readers look for first.
fn cmap(id_of: &BTreeMap<u32, u32>) -> Vec<u8> {
    // Runs of characters whose glyphs follow one another: a character continues a run where its
    // glyph is the run's next too.
    let mut runs: Vec<(u32, u32, u32)> = Vec::new();
    for (&character, &glyph) in id_of {
        match runs.last_mut() {
            Some((start, end, start_glyph))
                if *end + 1 == character && *start_glyph + (character - *start) == glyph =>
            {
                *end = character;
            }
            _ => runs.push((character, character, glyph)),
        }
    }

    let mut twelve = Bytes::default();
    twelve.u16(12).u16(0).u32(16 + 12 * runs.len() as u32).u32(0).u32(runs.len() as u32);
    for (start, end, glyph) in &runs {
        twelve.u32(*start).u32(*end).u32(*glyph);
    }

    let mut segments: Vec<(u32, u32, u32)> = runs
        .iter()
        .filter(|(start, ..)| *start <= 0xFFFE)
        .map(|&(start, end, glyph)| (start, end.min(0xFFFE), glyph))
        .collect();
    segments.push((0xFFFF, 0xFFFF, 0));
    let doubled = 2 * segments.len() as u32;
    let power = 1u32 << (31 - (segments.len() as u32).leading_zeros());
    let mut four = Bytes::default();
    four.u16(4).u16(16 + 8 * segments.len() as u32).u16(0).u16(doubled);
    four.u16(2 * power).u16(power.trailing_zeros()).u16(doubled - 2 * power);
    for (_, end, _) in &segments {
        four.u16(*end);
    }
    four.u16(0);
    for (start, ..) in &segments {
        four.u16(*start);
    }
    for (start, _, glyph) in &segments {
        // The glyph is the character plus this, modulo 65536; the last segment maps to glyph 0.
        let delta = if *start == 0xFFFF { 1 } else { (glyph + 0x1_0000 - start) & 0xFFFF };
        four.u16(delta);
    }
    for _ in &segments {
        four.u16(0);
    }

    let mut table = Bytes::default();
    table.u16(0).u16(2);
    table.u16(3).u16(1).u32(4 + 16);
    table.u16(3).u16(10).u32(4 + 16 + four.0.len() as u32);
    table.bytes(&four.0).bytes(&twelve.0);
    table.0
}

/// The kerning pairs, as a `kern` table of format 0 subtables, a glyph's pairs never split between
/// two: a subtable holds at most as many pairs as its length can count.
fn kern(pairs: &[[i32; 3]], id_of: &BTreeMap<u32, u32>, scale: i32) -> Vec<u8> {
    let mut by_glyphs: BTreeMap<(u32, u32), i32> = BTreeMap::new();
    for [first, second, amount] in pairs {
        let (Some(first), Some(second)) = (
            u32::try_from(*first).ok().and_then(|first| id_of.get(&first)),
            u32::try_from(*second).ok().and_then(|second| id_of.get(&second)),
        ) else {
            continue;
        };
        if *amount != 0 {
            by_glyphs.insert((*first, *second), amount.saturating_mul(scale));
        }
    }
    let sorted: Vec<((u32, u32), i32)> = by_glyphs.into_iter().collect();
    let most = (0xFFFF - 14) / 6;
    let chunks: Vec<&[((u32, u32), i32)]> = sorted.chunks(most).collect();
    let mut table = Bytes::default();
    table.u16(0).u16(chunks.len() as u32);
    for chunk in chunks {
        let count = chunk.len() as u32;
        let power = 1u32 << (31 - count.leading_zeros());
        table.u16(0).u16(14 + 6 * count).u16(0x0001).u16(count);
        table.u16(6 * power).u16(power.trailing_zeros()).u16(6 * count - 6 * power);
        for ((first, second), amount) in chunk {
            table.u16(*first).u16(*second).i16(*amount);
        }
    }
    table.0
}

/// The names a font is found by: its family, Regular, and the names made from them, for Windows'
/// platform in UTF-16.
fn name(family: &str) -> Vec<u8> {
    let family = if family.trim().is_empty() { "Image Font" } else { family.trim() };
    let postscript: String = family
        .chars()
        .filter(|c| c.is_ascii_graphic() && !"[](){}<>/%".contains(*c))
        .take(56)
        .collect();
    let postscript = if postscript.is_empty() { "ImageFont".to_owned() } else { postscript };
    let names: [(u32, String); 6] = [
        (1, family.to_owned()),
        (2, "Regular".to_owned()),
        (3, format!("{postscript}-Regular")),
        (4, format!("{family} Regular")),
        (5, "Version 1.000".to_owned()),
        (6, format!("{postscript}-Regular")),
    ];
    let mut strings = Bytes::default();
    let mut records = Bytes::default();
    for (id, text) in &names {
        let encoded: Vec<u8> = text.encode_utf16().flat_map(u16::to_be_bytes).collect();
        records.u16(3).u16(1).u16(0x0409).u16(*id).u16(encoded.len() as u32);
        records.u16(strings.0.len() as u32);
        strings.bytes(&encoded);
    }
    let mut table = Bytes::default();
    table.u16(0).u16(names.len() as u32).u16(6 + 12 * names.len() as u32);
    table.bytes(&records.0).bytes(&strings.0);
    table.0
}

/// A font of `tables`: its directory, its tables in the order of their tags, each on four bytes,
/// and its checksum adjusted so the whole font sums to the format's number.
fn sfnt(mut tables: Vec<([u8; 4], Vec<u8>)>) -> Vec<u8> {
    tables.sort_by_key(|table| table.0);
    let count = tables.len() as u32;
    let power = 1u32 << (31 - count.leading_zeros());
    let mut font = Bytes::default();
    font.u32(0x0001_0000)
        .u16(count)
        .u16(16 * power)
        .u16(power.trailing_zeros())
        .u16(16 * count - 16 * power);
    let mut at = 12 + 16 * count;
    let mut head_at = None;
    for (tag, table) in &tables {
        if tag == b"head" {
            head_at = Some(at as usize);
        }
        font.tag(tag).u32(checksum(table)).u32(at).u32(table.len() as u32);
        at += (table.len() as u32).div_ceil(4) * 4;
    }
    for (_, table) in &tables {
        font.bytes(table);
        while font.0.len() % 4 != 0 {
            font.u8(0);
        }
    }
    if let Some(head) = head_at {
        let adjustment = 0xB1B0_AFBAu32.wrapping_sub(checksum(&font.0));
        font.0[head + 8..head + 12].copy_from_slice(&adjustment.to_be_bytes());
    }
    font.0
}

/// The sum of `bytes` as big-endian words, the last padded with zeros.
fn checksum(bytes: &[u8]) -> u32 {
    bytes.chunks(4).fold(0u32, |sum, word| {
        let mut padded = [0u8; 4];
        padded[..word.len()].copy_from_slice(word);
        sum.wrapping_add(u32::from_be_bytes(padded))
    })
}

#[cfg(test)]
mod tests;
