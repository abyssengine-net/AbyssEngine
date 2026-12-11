//! Letters drawn in color that the text's color tints: those of a font made from pictures whose
//! shape is in their alpha (`crate::asset::image_font`).
//!
//! Bevy draws a letter swash renders in color as it is, white where the text is any color
//! (bevy_ui_render 0.20.1, `src/lib.rs:1549-1551`). A font made from pictures lists which of its
//! letters the text's color tints, in a table of the engine's ([`TINTED_TABLE`]). The engine reads
//! it from each font as it is loaded ([`TintedFonts`]); finds where Bevy put each such letter in its
//! atlases, which Bevy keeps by the font's data (bevy_text 0.20.1, `src/font_atlas_set.rs:8-29`,
//! `src/pipeline.rs:372-379`) ([`TintedAtlases`]); and gives each such letter its run's color as Bevy
//! extracts it, before its effects color and fade it ([`tint`]): the n-th letter of a text's own
//! batches is its n-th laid out letter, whose run says its color (`super::text_outline`).

use bevy_app::App;
use bevy_asset::{AssetId, Assets};
use bevy_color::LinearRgba;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::URect;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_render::{Extract, ExtractSchedule, RenderApp};
use bevy_text::{ComputedTextBlock, Font, FontAtlasSet, TextColor, TextLayoutInfo};
use bevy_ui_render::{ExtractedUiItem, ExtractedUiNodes, RenderUiSystems};

/// The table a font made from pictures lists its tinted glyphs in: a version, 1, a count and the
/// glyphs, each two bytes, big-endian, in order.
pub const TINTED_TABLE: [u8; 4] = *b"ABTL";

/// The glyphs a font's `bytes` say the text's color tints, in order; none for a font without the
/// table, as every font not made from pictures is.
pub fn tinted_glyphs(bytes: &[u8]) -> Option<Vec<u16>> {
    let word = |at: usize| bytes.get(at..at + 2).map(|two| u16::from_be_bytes([two[0], two[1]]));
    let long = |at: usize| {
        bytes.get(at..at + 4).map(|four| u32::from_be_bytes([four[0], four[1], four[2], four[3]]))
    };
    let count = word(4)? as usize;
    let table = (0..count).find_map(|index| {
        let record = 12 + 16 * index;
        (bytes.get(record..record + 4)? == TINTED_TABLE)
            .then(|| Some((long(record + 8)? as usize, long(record + 12)? as usize)))?
    })?;
    let (at, length) = table;
    if length < 4 || word(at)? != 1 {
        return None;
    }
    let listed = word(at + 2)? as usize;
    (0..listed).map(|index| word(at + 4 + 2 * index)).collect()
}

/// The tinted glyphs of each loaded font made from pictures, by its data's id as Bevy's atlases
/// key it: the id's low 32 bits (bevy_text 0.20.1, `src/pipeline.rs:373`).
#[derive(Resource, Default)]
pub(crate) struct TintedFonts {
    fonts: HashMap<u32, HashSet<u16>>,
    /// The data each font was read with: a font reloaded, an import made again, has new data.
    read: HashMap<AssetId<Font>, u64>,
}

/// Where Bevy put each tinted letter: its atlas and its place there. Found again as Bevy puts more
/// letters in its atlases.
#[derive(Resource, Default)]
pub(crate) struct TintedAtlases {
    pub(crate) images: HashSet<AssetId<Image>>,
    pub(crate) places: HashSet<(AssetId<Image>, URect)>,
}

/// Reads the tinted glyphs of each font as it is loaded, and finds where Bevy put them.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<TintedFonts>().init_resource::<TintedAtlases>().add_systems(
        bevy_app::PostUpdate,
        (read_fonts, find_letters)
            .chain()
            // Once Bevy has put the frame's letters in its atlases (bevy_ui 0.20.1,
            // `src/lib.rs:261-263`).
            .after(bevy_ui::widget::text_system),
    );
}

/// Reads the table of each font not read yet, or read with other data; forgets the fonts gone.
fn read_fonts(fonts: Res<Assets<Font>>, mut tinted: ResMut<TintedFonts>) {
    if !fonts.is_changed() {
        return;
    }
    let TintedFonts { fonts: by_data, read } = tinted.as_mut();
    let stale =
        read.iter().any(|(id, data)| fonts.get(*id).is_none_or(|font| font.data.id() != *data));
    if stale {
        by_data.clear();
        read.clear();
    }
    for (id, font) in fonts.iter() {
        let data = font.data.id();
        if read.insert(id, data) == Some(data) {
            continue;
        }
        if let Some(glyphs) = tinted_glyphs(font.data.as_ref()) {
            by_data.insert(data as u32, glyphs.into_iter().collect());
        }
    }
}

/// Finds where Bevy put each tinted letter, as its atlases change.
fn find_letters(
    atlases: Res<FontAtlasSet>,
    fonts: Res<TintedFonts>,
    mut found: ResMut<TintedAtlases>,
) {
    if fonts.fonts.is_empty() {
        if !found.images.is_empty() {
            *found = TintedAtlases::default();
        }
        return;
    }
    if !atlases.is_changed() && !fonts.is_changed() {
        return;
    }
    let mut now = TintedAtlases::default();
    for (key, font_atlases) in atlases.iter() {
        let Some(glyphs) = fonts.fonts.get(&key.id) else {
            continue;
        };
        for atlas in font_atlases {
            let image = atlas.texture.id();
            for (glyph, location) in &atlas.glyph_to_atlas_index {
                if !glyphs.contains(&glyph.glyph_id) {
                    continue;
                }
                if let Some(place) = atlas.texture_atlas.textures.get(location.glyph_index) {
                    now.images.insert(image);
                    now.places.insert((image, *place));
                }
            }
        }
    }
    if now.places != found.places {
        *found = now;
    }
}

/// Adds the tinting of letters to the render world: before their effects color and fade them.
pub(crate) fn install_rendering(app: &mut App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.add_systems(
        ExtractSchedule,
        tint.after(RenderUiSystems::ExtractText)
            .after(super::text_effects::mark_shadows)
            .before(super::text_effects::apply_looks),
    );
}

/// Gives each tinted letter of each text extracted again its run's color, in place of the white
/// Bevy gave it. Nothing while no font tints any.
pub(crate) fn tint(
    found: Extract<Res<TintedAtlases>>,
    texts: Extract<Query<(&TextLayoutInfo, &ComputedTextBlock)>>,
    colors: Extract<Query<&TextColor>>,
    shadows: Res<super::text_effects::ShadowGlyphs>,
    mut nodes: ResMut<ExtractedUiNodes>,
) {
    if found.images.is_empty() {
        return;
    }
    let nodes = nodes.as_mut();
    for main in &nodes.changed {
        let Ok((layout, block)) = texts.get(main.id()) else {
            continue;
        };
        let Some((_, extracted)) = nodes.uinodes.get_mut(main) else {
            continue;
        };
        let shadow = super::text_effects::shadows_of(&shadows, *main);
        tint_text(&found, extracted, shadow, |at| {
            let section = layout.glyphs.get(at)?.section_index as usize;
            let entity = block.entities().get(section)?.entity;
            colors.get(entity).ok().map(|color| color.0.to_linear())
        });
    }
}

/// Gives each tinted letter of a text's batches `extracted`, but its shadow's, the color
/// `color_of` says of the laid out letter it is, by its place among them.
pub(crate) fn tint_text(
    found: &TintedAtlases,
    extracted: &mut bevy_ecs::entity::EntityIndexMap<bevy_ui_render::ExtractedUiNode>,
    shadow: &[Entity],
    color_of: impl Fn(usize) -> Option<LinearRgba>,
) {
    let mut index = 0usize;
    for (render, node) in extracted.iter_mut() {
        let ExtractedUiItem::Glyphs { glyphs } = &mut node.item else {
            continue;
        };
        if shadow.contains(render) {
            continue;
        }
        let atlas_tints = found.images.contains(&node.image);
        for glyph in glyphs.iter_mut() {
            let at = index;
            index += 1;
            if atlas_tints
                && found.places.contains(&(node.image, glyph.rect.as_urect()))
                && let Some(color) = color_of(at)
            {
                glyph.color = color;
            }
        }
    }
}

#[cfg(test)]
mod tests;
