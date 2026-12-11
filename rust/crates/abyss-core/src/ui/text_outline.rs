//! Outlines and glows around letters: an element's by its sheets, `-abyss-text-outline: 2px
//! #101018` and `-abyss-text-glow: 10px #ffc040` ([`TextOutline`]), and a run's by its tags,
//! `<outline=#101018>` and `<glow=#ffc040>` (`super::rich_text`).
//!
//! # How far each pixel is from a letter
//!
//! Bevy draws each letter from a picture of it at the size it is drawn, in an atlas of its font
//! with 2 pixels between letters (bevy_text 0.20.1, `src/font_atlas.rs:11`, `:213-221`), which it
//! keeps beside the GPU's copy (`:52-53`). An outline or a glow reaches further than that, so the
//! engine works out, once for each letter at each size, how far each pixel around it is from its
//! edge (`distance`), from how much of each pixel Bevy's picture covers, and keeps it in an atlas
//! of its own ([`DistanceAtlas`]), wide enough around each letter for the furthest any text drawn
//! with it reaches ([`spread_for`]). What each laid out letter of an element is drawn with is kept
//! beside it, in the order Bevy laid them out ([`OutlinedLetters`]), worked out again only as its
//! text is laid out again or its outline or glow changes.
//!
//! # Drawn under its letters
//!
//! Bevy extracts a text's letters in batches in the order it laid them out, after its shadow's
//! (bevy_ui_render 0.20.1, `src/lib.rs:1469-1610`); the engine moves them without reordering them
//! (`super::text_effects::apply_looks`), so the n-th letter of a text's own batches is its n-th
//! laid out letter. Each is drawn again, as large as it reaches, by a pipeline of the engine's
//! ([`OutlinePipeline`]), at the place, size, turn and fade its letter is drawn with, between the
//! text's shadow and its letters: Bevy draws both at the same depth (`src/lib.rs:117-130`), so an
//! outlined text's letters are drawn a little above it ([`LETTERS_ABOVE`]), and its outlines
//! between ([`OUTLINES_ABOVE`]), still under its underline and strike-through. Its letters are
//! drawn by Bevy or by a text material, as they would be without.
//!
//! An outline and a glow fade with their letter's typewriter and effect, and with the element's
//! opacity, but not with the text's own color. Under a letter they fill its inside too, so no gap
//! shows at its smoothed edge, but only as far as the letter's own color is opaque: a text whose
//! color is transparent shows only the ring of its outline.

use core::ops::Range;

use bevy_app::App;
use bevy_asset::{AssetEvent, AssetId, Assets, Handle, RenderAssetUsages};
use bevy_color::{Color, ColorToComponents, LinearRgba};
use bevy_ecs::prelude::*;
use bevy_ecs::query::ROQueryItem;
use bevy_ecs::system::SystemParamItem;
use bevy_ecs::system::lifetimeless::{Read, SRes};
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{Parser, Token};
use bevy_flair::parser::{CssError, CssErrorCode, CssRef, ParserExt, ShorthandParseResult};
use bevy_image::{
    DynamicTextureAtlasBuilder, Image, ImageSampler, TextureAtlasLayout, TextureFormatPixelInfo,
};
use bevy_math::{Affine2, FloatOrd, URect, UVec2, Vec2};
use bevy_mesh::VertexBufferLayout;
use bevy_platform::collections::HashMap;
use bevy_reflect::{Reflect, std_traits::ReflectDefault};
use bevy_render::render_asset::RenderAssets;
use bevy_render::render_phase::{
    AddRenderCommand, DrawFunctions, PhaseItem, PhaseItemExtraIndex, RenderCommand,
    RenderCommandResult, SetItemPipeline, TrackedRenderPass, ViewSortedRenderPhases,
};
use bevy_render::render_resource::binding_types::{sampler, texture_2d, uniform_buffer};
use bevy_render::render_resource::{
    BindGroup, BindGroupEntries, BindGroupLayoutDescriptor, BindGroupLayoutEntries, BlendState,
    BufferUsages, ColorTargetState, ColorWrites, Extent3d, FragmentState, PipelineCache,
    RawBufferVec, RenderPipelineDescriptor, SamplerBindingType, ShaderStages,
    SpecializedRenderPipeline, SpecializedRenderPipelines, TextureDimension, TextureFormat,
    TextureSampleType, VertexFormat, VertexState, VertexStepMode,
};
use bevy_render::renderer::{RenderDevice, RenderQueue};
use bevy_render::sync_world::MainEntityHashMap;
use bevy_render::texture::GpuImage;
use bevy_render::view::{ExtractedView, ViewUniformOffset, ViewUniforms};
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderStartup, RenderSystems};
use bevy_shader::Shader;
use bevy_text::{ComputedTextBlock, TextLayoutInfo};
use bevy_ui::widget::Text;
use bevy_ui::{CalculatedClip, ComputedNode};
use bevy_ui_render::{
    ExtractedUiItem, ExtractedUiNodes, RenderUiSystems, TransparentUi, UiCameraView,
};

use super::rich_text::{MarkupShown, SpanLook};
use super::text_effects::GlyphLooks;

mod distance;

/// An outline or a glow around letters: how far past their edge it reaches, in the interface's
/// pixels, and its color.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct TextBand {
    /// How far past the letters' edge it reaches, in the interface's pixels; 0 for none.
    pub width: f32,
    /// Its color.
    pub color: Color,
}

/// The outline of an `<outline>` tag that says no more.
pub const TAG_OUTLINE: TextBand = TextBand { width: 2.0, color: Color::BLACK };

/// The glow of a `<glow>` tag that says no more.
pub const TAG_GLOW: TextBand = TextBand { width: 8.0, color: Color::WHITE };

/// What is drawn around an element's letters, as its sheets say: an outline, and a glow past it.
/// At its default neither is.
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct TextOutline {
    /// How far the outline reaches past the letters' edge, in the interface's pixels; 0 for none,
    /// `-abyss-text-outline-width`.
    pub width: f32,
    /// The outline's color, `-abyss-text-outline-color`.
    pub color: Color,
    /// How far the glow reaches past the outline, in the interface's pixels; 0 for none,
    /// `-abyss-text-glow-width`.
    pub glow: f32,
    /// The glow's color, strongest at the letters, `-abyss-text-glow-color`.
    pub glow_color: Color,
}

impl Default for TextOutline {
    fn default() -> Self {
        Self { width: 0.0, color: Color::BLACK, glow: 0.0, glow_color: Color::WHITE }
    }
}

/// The CSS name of [`TextOutline::width`], which `-abyss-text-outline` sets.
pub const OUTLINE_WIDTH: &str = "-abyss-text-outline-width";
/// The CSS name of [`TextOutline::color`], which `-abyss-text-outline` sets.
pub const OUTLINE_COLOR: &str = "-abyss-text-outline-color";
/// The CSS name of [`TextOutline::glow`], which `-abyss-text-glow` sets.
pub const GLOW_WIDTH: &str = "-abyss-text-glow-width";
/// The CSS name of [`TextOutline::glow_color`], which `-abyss-text-glow` sets.
pub const GLOW_COLOR: &str = "-abyss-text-glow-color";
/// The CSS name of the outline's width and color at once, `2px #101018`.
pub const OUTLINE: &str = "-abyss-text-outline";
/// The CSS name of the glow's width and color at once, `10px #ffc040`.
pub const GLOW: &str = "-abyss-text-glow";

/// What the engine says of an outline or a glow it cannot read.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9111, "text outline");

/// How far above a text's depth an outlined text's letters are drawn, above its outlines: under its
/// underline and strike-through still (bevy_ui_render 0.20.1, `src/lib.rs:126-127`).
pub(crate) const LETTERS_ABOVE: f32 = 0.006;

/// How far above a text's depth its outlines and glows are drawn: over its shadow, which is at the
/// text's depth, and under its letters ([`LETTERS_ABOVE`]).
const OUTLINES_ABOVE: f32 = 0.003;

/// The furthest a tile reaches past its letter, in the atlas's pixels: an outline and a glow that
/// reach further together are drawn as far as this.
const MOST_SPREAD: u32 = 64;

/// The side of a page of the [`DistanceAtlas`], where a tile fits in one: Bevy's font atlases'
/// least (bevy_text 0.20.1, `src/font_atlas.rs:177-183`).
const PAGE: u32 = 512;

/// The pixels between tiles in a page, and between a tile and the page's edge.
const PAGE_PADDING: u32 = 1;

/// Registers [`TextOutline`] with bevy_flair, a property for each of its fields, and the two that
/// set the outline's and the glow's at once; and finds each outlined text's letters once it is laid
/// out.
///
/// An element no rule gives an outline or a glow has neither at its initial values, not none, as an
/// element's opacity is (`super::opacity::install`): so a transition that gives a button a glow as
/// it is hovered starts from none.
pub(crate) fn install(app: &mut App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, PropertyRegistry,
        RegisterComponentPropertiesExt,
    };
    use bevy_flair::parser::ShorthandPropertyRegistry;

    app.register_type::<TextOutline>();
    app.register_component_properties::<TextOutline>();
    let path = <TextOutline as bevy_reflect::TypePath>::type_path();
    for (css, field) in [
        (OUTLINE_WIDTH, ".width"),
        (OUTLINE_COLOR, ".color"),
        (GLOW_WIDTH, ".glow"),
        (GLOW_COLOR, ".glow_color"),
    ] {
        let name = PropertyCanonicalName::new(path, PropertyPath::parse(field));
        app.world_mut()
            .resource_mut::<PropertyRegistry>()
            .set_unset_value(name.clone(), PropertyValue::Initial);
        app.world().resource::<CssPropertyRegistry>().register_property(css, name);
    }
    let mut shorthands = app.world_mut().resource_mut::<ShorthandPropertyRegistry>();
    shorthands.register_new(OUTLINE, [OUTLINE_WIDTH, OUTLINE_COLOR], read_outline);
    shorthands.register_new(GLOW, [GLOW_WIDTH, GLOW_COLOR], read_glow);

    app.init_resource::<DistanceAtlas>();
    app.add_systems(
        bevy_app::PostUpdate,
        (forget, outline_letters)
            .chain()
            // Once Bevy has put each letter in its font's atlas (bevy_ui 0.20.1,
            // `src/lib.rs:261-263`), and before the frame's changes to images are told to the
            // renderer, so a page given a tile is drawn with it this frame. After that system
            // alone, not its whole set: holding all of the set before the frame's image changes
            // moves Bevy's own systems around them, and a new text is laid out a frame late.
            .after(bevy_ui::widget::text_system)
            .before(bevy_asset::AssetEventSystems)
            // Both mark a text changed for Bevy to extract it again; the moved letters after.
            .before(super::text_effects::look),
    );
}

/// Reads `-abyss-text-outline` into the two properties it sets.
fn read_outline(parser: &mut Parser) -> ShorthandParseResult {
    let band = band(parser, TextOutline::default().color)?;
    Ok(vec![
        (CssRef::new(OUTLINE_WIDTH), PropertyValue::Value(ReflectValue::Float(band.width))),
        (CssRef::new(OUTLINE_COLOR), PropertyValue::Value(ReflectValue::Color(band.color))),
    ])
}

/// Reads `-abyss-text-glow` into the two properties it sets.
fn read_glow(parser: &mut Parser) -> ShorthandParseResult {
    let band = band(parser, TextOutline::default().glow_color)?;
    Ok(vec![
        (CssRef::new(GLOW_WIDTH), PropertyValue::Value(ReflectValue::Float(band.width))),
        (CssRef::new(GLOW_COLOR), PropertyValue::Value(ReflectValue::Color(band.color))),
    ])
}

/// What an outline or a glow says: `none`, or its width in pixels and its color, in either order,
/// the color `color` where it gives none.
///
/// # Errors
///
/// No width, a width below 0, or more than a width and a color.
pub(crate) fn band(parser: &mut Parser, color: Color) -> Result<TextBand, CssError> {
    if parser.try_parse(|parser| parser.expect_ident_matching("none")).is_ok() {
        return Ok(TextBand { width: 0.0, color });
    }
    let (mut width, mut read_color) = (None, None);
    loop {
        if width.is_none()
            && let Ok(read) = parser.try_parse_with(length)
        {
            width = Some(read);
            continue;
        }
        if read_color.is_none()
            && let Ok(read) = parser.try_parse_with(bevy_flair::parser::parse_color)
        {
            read_color = Some(read);
            continue;
        }
        break;
    }
    let width = width.ok_or_else(|| CssError::new_unlocated(UNREAD, "No width in pixels"))?;
    Ok(TextBand { width, color: read_color.unwrap_or(color) })
}

/// A length in pixels, `2px`, or `0`; none below 0.
fn length(parser: &mut Parser) -> Result<f32, CssError> {
    let read = match parser.next()? {
        Token::Dimension { value, unit, .. } if unit.eq_ignore_ascii_case("px") => *value,
        Token::Number { value, .. } if *value == 0.0 => 0.0,
        _ => return Err(CssError::new_unlocated(UNREAD, "Not a length in pixels")),
    };
    if read < 0.0 {
        return Err(CssError::new_unlocated(UNREAD, "A length below 0"));
    }
    Ok(read)
}

/// An outline and a glow as drawn: how far each reaches, in the screen's pixels, the glow past the
/// outline, and their colors, linear. A width of 0 draws none.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub(crate) struct Bands {
    pub(crate) outline: f32,
    pub(crate) outline_color: LinearRgba,
    pub(crate) glow: f32,
    pub(crate) glow_color: LinearRgba,
}

/// Where a letter's distances are kept: the page of the [`DistanceAtlas`] and the corner of its tile
/// in it, which reaches the text's spread past the letter on each side.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct Tile {
    pub(crate) page: AssetId<Image>,
    pub(crate) corner: UVec2,
}

/// What each laid out letter of an element with an outline or a glow is drawn with: worked out
/// again as it is laid out again or its outlines change, so a snapshot of the world leaves it alone.
#[derive(Component, Clone, Debug, Default, PartialEq)]
#[component(clone_behavior = Ignore)]
pub(crate) struct OutlinedLetters {
    /// Each section's outline and glow, by its index among the text's sections.
    pub(crate) bands: Vec<Bands>,
    /// Each laid out letter's section and tile, in the order Bevy laid them out; none for one drawn
    /// with neither, or with no pixels.
    pub(crate) letters: Vec<Option<(u32, Tile)>>,
    /// How far each tile reaches past its letter, in the atlas's pixels.
    pub(crate) spread: u32,
    /// Whether a letter's tile could not be made, its font's atlas not there: tried again next
    /// frame.
    pub(crate) pending: bool,
}

/// How far each pixel around each letter outlined or glowing is from its edge, by the atlas and the
/// place in it Bevy draws the letter from and the spread it is made for, in pages of the engine's.
/// A tile is made once and kept as long as its font's atlas is.
#[derive(Resource, Default)]
pub(crate) struct DistanceAtlas {
    tiles: HashMap<(AssetId<Image>, URect, u32), Tile>,
    pages: Vec<Page>,
}

/// A page of the [`DistanceAtlas`]: its picture, one byte a pixel, and where its tiles are.
struct Page {
    image: Handle<Image>,
    builder: DynamicTextureAtlasBuilder,
    layout: TextureAtlasLayout,
}

/// What making a letter's tile came to.
#[derive(Debug, PartialEq)]
enum Made {
    Tile(Tile),
    /// A letter with no pixels, a space's, which needs none.
    Empty,
    /// Its font's atlas is not there yet.
    Later,
}

/// The spread a text whose outline and glow reach `reach` pixels past its letters is drawn with:
/// a pixel more for the edge to be smoothed over, in steps of 4 so texts reaching about as far share
/// their letters' tiles, and at most [`MOST_SPREAD`].
pub(crate) fn spread_for(reach: f32) -> u32 {
    let steps = ((reach.max(0.0) + 2.0) / 4.0).ceil() as u32;
    (steps * 4).clamp(4, MOST_SPREAD)
}

/// The tile of the letter Bevy draws from `rect` of the atlas `source`, made for `spread`: made now
/// where it is not yet, and put in a page with room for it, or a new one.
fn tile_of(
    atlas: &mut DistanceAtlas,
    images: &mut Assets<Image>,
    source: AssetId<Image>,
    rect: URect,
    spread: u32,
) -> Made {
    if rect.width() == 0 || rect.height() == 0 {
        return Made::Empty;
    }
    if let Some(tile) = atlas.tiles.get(&(source, rect, spread)) {
        return Made::Tile(*tile);
    }
    let Some(alpha) = images.get(source).map(|image| coverage(image, rect)) else {
        return Made::Later;
    };
    let Some(alpha) = alpha else {
        return Made::Empty;
    };
    let size = rect.size() + UVec2::splat(2 * spread);
    let piece = Image::new(
        Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        TextureDimension::D2,
        distance::tile(&alpha, rect.width() as usize, rect.height() as usize, spread as usize),
        TextureFormat::R8Unorm,
        RenderAssetUsages::MAIN_WORLD,
    );
    let DistanceAtlas { tiles, pages } = atlas;
    for page in pages.iter_mut() {
        if let Some(corner) = place(page, images, &piece) {
            let tile = Tile { page: page.image.id(), corner };
            tiles.insert((source, rect, spread), tile);
            return Made::Tile(tile);
        }
    }
    let side = (size.max_element() + 2 * PAGE_PADDING).next_power_of_two().max(PAGE);
    let mut image = Image::new_fill(
        Extent3d { width: side, height: side, depth_or_array_layers: 1 },
        TextureDimension::D2,
        &[0],
        TextureFormat::R8Unorm,
        // Kept here too, for later tiles to be added to it, as Bevy's font atlases are.
        RenderAssetUsages::MAIN_WORLD | RenderAssetUsages::RENDER_WORLD,
    );
    // Read between pixels whatever a game's default sampler is: an edge between them is smooth.
    image.sampler = ImageSampler::linear();
    let mut page = Page {
        image: images.add(image),
        builder: DynamicTextureAtlasBuilder::new(UVec2::splat(side), PAGE_PADDING),
        layout: TextureAtlasLayout::new_empty(UVec2::splat(side)),
    };
    let Some(corner) = place(&mut page, images, &piece) else {
        return Made::Empty;
    };
    let tile = Tile { page: page.image.id(), corner };
    pages.push(page);
    tiles.insert((source, rect, spread), tile);
    Made::Tile(tile)
}

/// Puts `piece` in `page` where there is room: the corner it is put at.
fn place(page: &mut Page, images: &mut Assets<Image>, piece: &Image) -> Option<UVec2> {
    let mut target = images.get_mut(&page.image)?;
    let index = page.builder.add_texture(&mut page.layout, piece, &mut target).ok()?;
    page.layout.textures.get(index).map(|placed| placed.min)
}

/// How much of each pixel of `rect` of a font's atlas its letter covers, 0 to 1, row by row: its
/// alpha, which an sRGB atlas keeps linear. None for an atlas not of four bytes a pixel, which
/// Bevy's are not otherwise (bevy_text 0.20.1, `src/font_atlas.rs:52-57`), or kept only on the GPU.
fn coverage(image: &Image, rect: URect) -> Option<Vec<f32>> {
    let data = image.data.as_ref()?;
    if image.texture_descriptor.format.pixel_size().ok()? != 4 {
        return None;
    }
    let stride = image.width() as usize;
    let mut alpha = Vec::with_capacity((rect.width() * rect.height()) as usize);
    for y in rect.min.y..rect.max.y {
        for x in rect.min.x..rect.max.x {
            let at = (y as usize * stride + x as usize) * 4 + 3;
            alpha.push(f32::from(*data.get(at)?) / 255.0);
        }
    }
    Some(alpha)
}

/// Lets go of the tiles of a font's atlas Bevy has dropped.
fn forget(
    mut events: bevy_ecs::message::MessageReader<AssetEvent<Image>>,
    mut atlas: ResMut<DistanceAtlas>,
) {
    for event in events.read() {
        if let AssetEvent::Removed { id } = event
            && !atlas.tiles.is_empty()
        {
            atlas.bypass_change_detection().tiles.retain(|(source, ..), _| source != id);
        }
    }
}

/// Works out what each letter of each element with an outline or a glow is drawn with, as its text
/// is laid out again, its outline or its tags change, or a tile could not be made yet; and drops it
/// from an element that no longer has either. An element whose letters are drawn otherwise than
/// before is marked changed, for Bevy to extract it again. Most texts, laid out as they were, are
/// passed over with nothing worked out.
#[allow(clippy::type_complexity, reason = "one query, of what a text's outlines are made from")]
pub(crate) fn outline_letters(
    mut commands: Commands,
    mut atlas: ResMut<DistanceAtlas>,
    mut images: ResMut<Assets<Image>>,
    mut texts: Query<
        (
            Entity,
            Ref<TextLayoutInfo>,
            &ComputedTextBlock,
            &mut ComputedNode,
            Option<Ref<TextOutline>>,
            Option<Ref<MarkupShown>>,
            Option<&mut OutlinedLetters>,
        ),
        With<Text>,
    >,
    spans: Query<&SpanLook>,
) {
    for (entity, layout, block, mut node, style, shown, letters) in &mut texts {
        let restyled = style.as_ref().is_some_and(Ref::is_changed)
            || shown.as_ref().is_some_and(Ref::is_changed);
        let pending = letters.as_ref().is_some_and(|letters| letters.pending);
        if !layout.is_changed() && !restyled && !pending {
            continue;
        }

        let scale = 1.0 / node.inverse_scale_factor().max(f32::EPSILON);
        let own = style.as_deref().copied().unwrap_or_default();
        let own_outline = TextBand { width: own.width, color: own.color };
        let own_glow = TextBand { width: own.glow, color: own.glow_color };
        let bands: Vec<Bands> = block
            .entities()
            .iter()
            .map(|section| {
                let look = spans.get(section.entity).ok();
                let outline = look.and_then(|look| look.outline).unwrap_or(own_outline);
                let glow = look.and_then(|look| look.glow).unwrap_or(own_glow);
                drawn(outline, glow, scale)
            })
            .collect();
        let reach = bands.iter().map(|bands| bands.outline + bands.glow).fold(0.0, f32::max);
        if reach <= 0.0 {
            if letters.is_some() {
                commands.entity(entity).remove::<OutlinedLetters>();
                node.set_changed();
            }
            continue;
        }

        let spread = spread_for(reach);
        let mut waiting = false;
        let mut made = Vec::with_capacity(layout.glyphs.len());
        for glyph in &layout.glyphs {
            let section = glyph.section_index;
            let around = bands.get(section as usize).copied().unwrap_or_default();
            if around.outline <= 0.0 && around.glow <= 0.0 {
                made.push(None);
                continue;
            }
            let rect = glyph.atlas_info.rect.as_urect();
            match tile_of(&mut atlas, &mut images, glyph.atlas_info.texture, rect, spread) {
                Made::Tile(tile) => made.push(Some((section, tile))),
                Made::Empty => made.push(None),
                Made::Later => {
                    waiting = true;
                    made.push(None);
                }
            }
        }
        let now =
            OutlinedLetters { bands: fit(bands, spread), letters: made, spread, pending: waiting };
        match letters {
            Some(mut kept) => {
                if *kept != now {
                    *kept = now;
                    node.set_changed();
                }
            }
            None => {
                commands.entity(entity).insert(now);
                node.set_changed();
            }
        }
    }
}

/// An outline and a glow as drawn on a screen of `scale` pixels to the interface's.
fn drawn(outline: TextBand, glow: TextBand, scale: f32) -> Bands {
    let width = |band: TextBand| (band.width * scale).max(0.0);
    Bands {
        outline: width(outline),
        outline_color: outline.color.to_linear(),
        glow: width(glow),
        glow_color: glow.color.to_linear(),
    }
}

/// `bands` cut to reach no further than a tile of `spread` does, a pixel short of its edge, so what
/// is drawn never ends at a tile's edge: the outline first, then the glow past it.
fn fit(mut bands: Vec<Bands>, spread: u32) -> Vec<Bands> {
    let most = spread as f32 - 1.0;
    for band in &mut bands {
        band.outline = band.outline.min(most);
        band.glow = band.glow.min(most - band.outline);
    }
    bands
}

/// The outline shader: the vertex stage that places each letter's tile and the fragment stage that
/// draws its outline and glow from it.
pub const SHADER: Handle<Shader> = bevy_asset::uuid_handle!("6e1b3f92-4c7a-4d0e-8a35-91f2c0d7b4e8");

/// The outline shader's path among the embedded shaders.
const SHADER_PATH: &str = "embedded://abyss/text_outline.wesl";

/// The outline shader, put among a world's shaders as it is made.
pub(crate) fn install_shaders(app: &mut App) {
    app.world_mut()
        .resource_mut::<Assets<Shader>>()
        .insert(
            SHADER.id(),
            Shader::from_wesl(include_str!("shaders/text_outline.wesl"), SHADER_PATH),
        )
        .ok();
}

/// Adds the drawing of outlines and glows to the render world.
pub(crate) fn install_rendering(app: &mut App) {
    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render
        .init_resource::<OutlineNodes>()
        .init_resource::<OutlineMeta>()
        .init_resource::<SpecializedRenderPipelines<OutlinePipeline>>()
        .add_render_command::<TransparentUi, DrawOutlines>()
        .add_systems(RenderStartup, init_pipeline)
        .add_systems(
            ExtractSchedule,
            outlined
                .after(RenderUiSystems::ExtractText)
                .after(super::text_effects::apply_looks)
                .after(super::opacity::fade_extracted)
                // The depth its letters are raised to is the one a text material draws them at.
                .before(super::text_material::taken),
        )
        .add_systems(
            Render,
            (queue.in_set(RenderSystems::Queue), prepare.in_set(RenderSystems::PrepareBindGroups)),
        );
}

/// A letter's outline and glow, as drawn: where its tile's middle is, before its batch's transform,
/// the tile's size and corner in its page, in the atlas's pixels, what it is drawn with, how far its
/// tile reaches, how faded it is, and how opaque its own color is, 0 to 1, as far as its outline
/// fills its inside.
#[derive(Clone, Copy, Debug)]
pub(crate) struct OutlinedLetter {
    translation: Vec2,
    size: Vec2,
    corner: Vec2,
    bands: Bands,
    spread: f32,
    alpha: f32,
    fill: f32,
}

/// A run of letters' outlines and glows drawn from one page: what Bevy extracted as one of its
/// batches, or part of one.
pub(crate) struct OutlineRun {
    z_order: f32,
    page: AssetId<Image>,
    clip: Option<CalculatedClip>,
    transform: Affine2,
    letters: Vec<OutlinedLetter>,
}

/// Each outlined element's runs, by its main entity: the camera it is drawn by, and its runs by the
/// render entity each is drawn as. Kept, as Bevy keeps its own, until the element changes.
#[derive(Resource, Default)]
pub(crate) struct OutlineNodes {
    nodes: MainEntityHashMap<(Entity, Vec<(Entity, OutlineRun)>)>,
}

/// Finds the outline and glow of each letter of each outlined element, as Bevy extracts it again,
/// moved, sized and faded as its letter; raises its letters above them; and drops what was kept of
/// an element that changed.
pub(crate) fn outlined(
    mut commands: Commands,
    texts: Extract<Query<(&OutlinedLetters, &TextLayoutInfo, Option<&GlyphLooks>)>>,
    faded: Extract<Res<super::opacity::Faded>>,
    shadows: Res<super::text_effects::ShadowGlyphs>,
    mut nodes: ResMut<ExtractedUiNodes>,
    mut kept: ResMut<OutlineNodes>,
) {
    // No text is outlined, nor was: nothing to find or drop.
    if texts.is_empty() && kept.nodes.is_empty() {
        return;
    }
    let nodes = nodes.as_mut();
    for main in &nodes.changed {
        let main = *main;
        if let Some((_, old)) = kept.nodes.remove(&main) {
            for (render, _) in old {
                commands.entity(render).despawn();
            }
        }
        let Ok((outlined, layout, looks)) = texts.get(main.id()) else {
            continue;
        };
        let Some((camera, extracted)) = nodes.uinodes.get_mut(&main) else {
            continue;
        };
        let shadow = super::text_effects::shadows_of(&shadows, main);
        let element = faded.0.get(&main.id()).copied().unwrap_or(1.0);
        // What the typewriter and the effects fade each letter by, by where it was laid out.
        let fading: HashMap<(u32, u32), f32> = looks
            .map(|looks| {
                looks
                    .letters
                    .iter()
                    .filter(|look| look.alpha != 1.0)
                    .map(|look| {
                        ((look.position.x.to_bits(), look.position.y.to_bits()), look.alpha)
                    })
                    .collect()
            })
            .unwrap_or_default();
        let spread = outlined.spread as f32;
        let mut index = 0usize;
        let mut runs: Vec<OutlineRun> = Vec::new();
        for (render, node) in extracted.iter_mut() {
            let ExtractedUiItem::Glyphs { glyphs } = &node.item else {
                continue;
            };
            if shadow.contains(render) {
                continue;
            }
            let mut open: Option<OutlineRun> = None;
            for glyph in glyphs {
                let at = index;
                index += 1;
                let Some(Some((section, tile))) = outlined.letters.get(at) else {
                    continue;
                };
                let Some(bands) = outlined.bands.get(*section as usize) else {
                    continue;
                };
                let laid = layout.glyphs.get(at).map(|laid| laid.position);
                let fade = laid
                    .and_then(|laid| fading.get(&(laid.x.to_bits(), laid.y.to_bits())))
                    .copied()
                    .unwrap_or(1.0);
                if open.as_ref().is_some_and(|run| run.page != tile.page) {
                    runs.extend(open.take());
                }
                let run = open.get_or_insert_with(|| OutlineRun {
                    z_order: node.z_order + OUTLINES_ABOVE,
                    page: tile.page,
                    clip: node.clip.clone(),
                    transform: node.transform,
                    letters: Vec::new(),
                });
                // Its own color's alpha, before the typewriter, its effects and its element faded it.
                let faded_by = fade * element;
                let fill = if faded_by > 0.0 { glyph.color.alpha / faded_by } else { 1.0 };
                run.letters.push(OutlinedLetter {
                    translation: glyph.translation,
                    size: glyph.rect.size() + Vec2::splat(2.0 * spread),
                    corner: tile.corner.as_vec2(),
                    bands: *bands,
                    spread,
                    alpha: faded_by,
                    fill: fill.clamp(0.0, 1.0),
                });
            }
            runs.extend(open);
            node.z_order += LETTERS_ABOVE;
        }
        if !runs.is_empty() {
            let runs = runs.into_iter().map(|run| (commands.spawn_empty().id(), run)).collect();
            kept.nodes.insert(main, (*camera, runs));
        }
    }
}

/// A corner of a letter's outline and glow, as the vertex stage takes it: `reach` is how far the
/// outline and the glow reach past it, how far its tile does, and how faded it is; `fill` how far
/// they fill its inside.
#[repr(C)]
#[derive(Copy, Clone, bytemuck::Pod, bytemuck::Zeroable)]
struct OutlineVertex {
    position: [f32; 3],
    uv: [f32; 2],
    outline_color: [f32; 4],
    glow_color: [f32; 4],
    reach: [f32; 4],
    fill: f32,
}

/// The pipeline outlines and glows are drawn by: the view, and a page of tiles.
#[derive(Resource)]
pub(crate) struct OutlinePipeline {
    view_layout: BindGroupLayoutDescriptor,
    page_layout: BindGroupLayoutDescriptor,
}

/// What a pipeline drawing outlines is told apart by: what it draws into.
#[derive(Clone, PartialEq, Eq, Hash)]
pub(crate) struct OutlineKey {
    target_format: TextureFormat,
}

fn init_pipeline(mut commands: Commands) {
    let view_layout = BindGroupLayoutDescriptor::new(
        "abyss_text_outline_view_layout",
        &BindGroupLayoutEntries::single(
            ShaderStages::VERTEX_FRAGMENT,
            uniform_buffer::<bevy_render::view::ViewUniform>(true),
        ),
    );
    let page_layout = BindGroupLayoutDescriptor::new(
        "abyss_text_outline_page_layout",
        &BindGroupLayoutEntries::sequential(
            ShaderStages::FRAGMENT,
            (
                texture_2d(TextureSampleType::Float { filterable: true }),
                sampler(SamplerBindingType::Filtering),
            ),
        ),
    );
    commands.insert_resource(OutlinePipeline { view_layout, page_layout });
}

impl SpecializedRenderPipeline for OutlinePipeline {
    type Key = OutlineKey;

    fn specialize(&self, key: Self::Key) -> RenderPipelineDescriptor {
        let vertex_layout = VertexBufferLayout::from_vertex_formats(
            VertexStepMode::Vertex,
            vec![
                VertexFormat::Float32x3,
                VertexFormat::Float32x2,
                VertexFormat::Float32x4,
                VertexFormat::Float32x4,
                VertexFormat::Float32x4,
                VertexFormat::Float32,
            ],
        );
        RenderPipelineDescriptor {
            label: Some("abyss_text_outline_pipeline".into()),
            layout: vec![self.view_layout.clone(), self.page_layout.clone()],
            vertex: VertexState {
                shader: SHADER,
                entry_point: Some("vertex".into()),
                buffers: vec![vertex_layout],
                ..Default::default()
            },
            fragment: Some(FragmentState {
                shader: SHADER,
                entry_point: Some("fragment".into()),
                targets: vec![Some(ColorTargetState {
                    format: key.target_format,
                    blend: Some(BlendState::ALPHA_BLENDING),
                    write_mask: ColorWrites::ALL,
                })],
                ..Default::default()
            }),
            ..Default::default()
        }
    }
}

/// Puts each run of outlines in its camera's UI phase, between its text's shadow and its letters.
#[allow(clippy::too_many_arguments, reason = "a system, given what it reads")]
fn queue(
    kept: Res<OutlineNodes>,
    draw_functions: Res<DrawFunctions<TransparentUi>>,
    pipeline: Res<OutlinePipeline>,
    mut pipelines: ResMut<SpecializedRenderPipelines<OutlinePipeline>>,
    pipeline_cache: Res<PipelineCache>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
    render_views: Query<&UiCameraView, With<ExtractedView>>,
    camera_views: Query<&ExtractedView>,
) {
    if kept.nodes.is_empty() {
        return;
    }
    let draw_function = draw_functions.read().id::<DrawOutlines>();
    for (main, (camera, runs)) in &kept.nodes {
        let Some(view) = render_views.get(*camera).ok().and_then(|ui| camera_views.get(ui.0).ok())
        else {
            continue;
        };
        let Some(phase) = phases.get_mut(&view.retained_view_entity) else {
            continue;
        };
        let id = pipelines.specialize(
            &pipeline_cache,
            &pipeline,
            OutlineKey { target_format: view.target_format },
        );
        for (render, run) in runs {
            phase.add_transient(TransparentUi {
                draw_function,
                pipeline: id,
                entity: (*render, *main),
                sort_key: FloatOrd(run.z_order),
                batch_range: 0..0,
                extra_index: PhaseItemExtraIndex::None,
                indexed: false,
            });
        }
    }
}

/// What outlines are drawn from this frame: their corners, and the bind groups of the view and of
/// each page they read.
#[derive(Resource)]
pub(crate) struct OutlineMeta {
    vertices: RawBufferVec<OutlineVertex>,
    view: Option<BindGroup>,
    pages: HashMap<AssetId<Image>, BindGroup>,
}

impl Default for OutlineMeta {
    fn default() -> Self {
        Self {
            vertices: RawBufferVec::new(BufferUsages::VERTEX),
            view: None,
            pages: HashMap::default(),
        }
    }
}

/// A draw of outlines from one page: its corners in [`OutlineMeta`].
#[derive(Component)]
pub(crate) struct OutlineBatch {
    range: Range<u32>,
    page: AssetId<Image>,
}

/// The corners of a tile, about its middle, as Bevy's of a letter (bevy_ui_render 0.20.1,
/// `src/lib.rs:2013-2018`).
const CORNERS: [Vec2; 4] =
    [Vec2::new(-0.5, -0.5), Vec2::new(0.5, -0.5), Vec2::new(0.5, 0.5), Vec2::new(-0.5, 0.5)];

/// Writes the corners of every run of outlines in the order the phases draw them, a draw for each
/// run of runs from one page, and the bind groups they need.
#[allow(clippy::too_many_arguments, reason = "a system, given what it reads")]
fn prepare(
    mut commands: Commands,
    render_device: Res<RenderDevice>,
    render_queue: Res<RenderQueue>,
    pipeline_cache: Res<PipelineCache>,
    pipeline: Res<OutlinePipeline>,
    kept: Res<OutlineNodes>,
    view_uniforms: Res<ViewUniforms>,
    gpu_images: Res<RenderAssets<GpuImage>>,
    mut meta: ResMut<OutlineMeta>,
    mut phases: ResMut<ViewSortedRenderPhases<TransparentUi>>,
) {
    // No text is outlined, the usual case: nothing made.
    if kept.nodes.is_empty() {
        return;
    }
    let Some(view_binding) = view_uniforms.uniforms.binding() else {
        return;
    };
    let meta = meta.as_mut();
    meta.vertices.clear();
    meta.pages.clear();
    meta.view = Some(render_device.create_bind_group(
        "abyss_text_outline_view_bind_group",
        &pipeline_cache.get_bind_group_layout(&pipeline.view_layout),
        &BindGroupEntries::single(view_binding),
    ));
    let runs: HashMap<Entity, &OutlineRun> = kept
        .nodes
        .values()
        .flat_map(|(_, runs)| runs.iter().map(|(render, run)| (*render, run)))
        .collect();

    let mut batches: Vec<(Entity, OutlineBatch)> = Vec::new();
    let mut at = 0u32;
    for phase in phases.values_mut() {
        let mut open: Option<(usize, AssetId<Image>)> = None;
        for item_index in 0..phase.items.len() {
            let item = &mut phase.items[item_index];
            let Some(run) = runs.get(&item.entity()) else {
                open = None;
                continue;
            };
            let Some(page) = gpu_images.get(run.page) else {
                open = None;
                continue;
            };
            item.batch_range = (item_index as u32)..(item_index as u32);
            if open.is_none_or(|(_, image)| image != run.page) {
                open = Some((item_index, run.page));
                batches.push((item.entity(), OutlineBatch { range: at..at, page: run.page }));
                meta.pages.entry(run.page).or_insert_with(|| {
                    render_device.create_bind_group(
                        "abyss_text_outline_page_bind_group",
                        &pipeline_cache.get_bind_group_layout(&pipeline.page_layout),
                        &BindGroupEntries::sequential((&page.texture_view, &page.sampler)),
                    )
                });
            }
            let extent = page.size_2d().as_vec2();
            for letter in &run.letters {
                at += corners(&mut meta.vertices, run, letter, extent);
            }
            if let Some((_, batch)) = batches.last_mut() {
                batch.range.end = at;
            }
            let first = open.map_or(item_index, |(first, _)| first);
            phase.items[first].batch_range_mut().end += 1;
        }
    }
    meta.vertices.write_buffer(&render_device, &render_queue);
    commands.try_insert_batch(batches);
}

/// Writes the corners of `letter`'s tile, of `run`, as triangles cut to the run's clip; the
/// vertices written.
fn corners(
    vertices: &mut RawBufferVec<OutlineVertex>,
    run: &OutlineRun,
    letter: &OutlinedLetter,
    extent: Vec2,
) -> u32 {
    let square: [(Vec2, Vec2); 4] = core::array::from_fn(|corner| {
        let along = CORNERS[corner] + 0.5;
        let position =
            run.transform.transform_point2(letter.translation + CORNERS[corner] * letter.size);
        (position, (letter.corner + along * letter.size) / extent)
    });
    let cut =
        bevy_ui_render::clipping::clip_polygon(run.clip.as_ref(), &square, |a, b, t| a.lerp(b, t));
    if cut.len() < 3 {
        return 0;
    }
    let bands = letter.bands;
    let reach = [bands.outline, bands.glow, letter.spread, letter.alpha];
    for i in 1..cut.len() - 1 {
        for (position, uv) in [cut[0], cut[i], cut[i + 1]] {
            vertices.push(OutlineVertex {
                position: position.extend(0.0).into(),
                uv: uv.into(),
                outline_color: bands.outline_color.to_f32_array(),
                glow_color: bands.glow_color.to_f32_array(),
                reach,
                fill: letter.fill,
            });
        }
    }
    3 * (cut.len() as u32 - 2)
}

/// How a run of outlines is drawn.
type DrawOutlines = (SetItemPipeline, SetOutlineView<0>, SetOutlinePage<1>, DrawOutlineTiles);

/// Binds the view.
struct SetOutlineView<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetOutlineView<I> {
    type Param = SRes<OutlineMeta>;
    type ViewQuery = Read<ViewUniformOffset>;
    type ItemQuery = ();

    fn render<'w>(
        _: &P,
        offset: &'w ViewUniformOffset,
        _: Option<()>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(view) = meta.into_inner().view.as_ref() else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, view, &[offset.offset]);
        RenderCommandResult::Success
    }
}

/// Binds the page the tiles are read from.
struct SetOutlinePage<const I: usize>;

impl<P: PhaseItem, const I: usize> RenderCommand<P> for SetOutlinePage<I> {
    type Param = SRes<OutlineMeta>;
    type ViewQuery = ();
    type ItemQuery = Read<OutlineBatch>;

    fn render<'w>(
        _: &P,
        _: (),
        batch: Option<ROQueryItem<'_, '_, Self::ItemQuery>>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(page) = batch.and_then(|batch| meta.into_inner().pages.get(&batch.page)) else {
            return RenderCommandResult::Skip;
        };
        pass.set_bind_group(I, page, &[]);
        RenderCommandResult::Success
    }
}

/// Draws a batch's tiles.
struct DrawOutlineTiles;

impl<P: PhaseItem> RenderCommand<P> for DrawOutlineTiles {
    type Param = SRes<OutlineMeta>;
    type ViewQuery = ();
    type ItemQuery = Read<OutlineBatch>;

    fn render<'w>(
        _: &P,
        _: (),
        batch: Option<&'w OutlineBatch>,
        meta: SystemParamItem<'w, '_, Self::Param>,
        pass: &mut TrackedRenderPass<'w>,
    ) -> RenderCommandResult {
        let Some(batch) = batch else {
            return RenderCommandResult::Skip;
        };
        let Some(buffer) = meta.into_inner().vertices.buffer() else {
            return RenderCommandResult::Skip;
        };
        pass.set_vertex_buffer(0, buffer.slice(..));
        pass.draw(batch.range.clone(), 0..1);
        RenderCommandResult::Success
    }
}

#[cfg(test)]
mod tests;
