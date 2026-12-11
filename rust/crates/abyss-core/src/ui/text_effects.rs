//! Text that moves: each letter of an element's text moved, sized, turned, colored and faded a frame
//! at a time by an effect - a wave, a shake, a rainbow, a fade, a bounce, a pop, a spin - and
//! revealed a letter at a time by the typewriter. A whole element's effect and its typewriter are
//! set by its sheets ([`UiText`]); a run of its text has its own by its tags (`super::rich_text`).
//!
//! # How a letter is moved
//!
//! What each letter does this frame is worked out after the text is laid out ([`look`]), and kept
//! beside the element by where Bevy put each letter ([`GlyphLooks`]). Bevy gives its renderer each
//! letter as a color, a position and its place in the font's atlas (bevy_ui_render 0.20.1,
//! `src/lib.rs:397-401`), and keeps what it gave until the element changes (`src/lib.rs:403-417`):
//! so an element that moves is marked changed each frame, as a faded one is (`super::opacity`),
//! extracted again, and each letter moved and colored as Bevy extracted it ([`apply_looks`]),
//! found by its position, which is its layout's. A text shadow's letters are extracted first, in
//! as many batches as the text's (`src/lib.rs:255-279`): they move and fade with the letters, but
//! keep their own color. A letter sized, turned or leaned is drawn on its own, through a transform
//! of its own; see [`apply_looks`].
//!
//! # Slanted text in an upright font
//!
//! `<i>` and a sheet's `font-style: italic` ask for a font's italic face. Where the font has none,
//! nor an axis that slants it, parley says to lean its letters, and Bevy draws them upright: so the
//! engine leans them itself by the angle parley says, 14 degrees, about the line they stand on
//! ([`Leans`]). Such letters only lean, and are worked out again only as the text is laid out
//! again.
//!
//! # Clock
//!
//! Effects run on the real clock, not the game's: a paused game's menu still waves, as its
//! transitions still play.
//!
//! # The typewriter
//!
//! `-abyss-text-reveal` says how many letters a second are revealed, from the start of each text the
//! element is given, each fading in over the time of one letter at most a tenth of a second. Letters
//! are revealed line by line, along each line as it reads: from the right where a run of it reads
//! right to left. A `<pause=0.4>` holds it before the run it starts. When the last letter is shown,
//! the element says so once ([`super::shared::ui_event_kind::REVEALED`]); [`reveal_all`] shows it
//! all at once.

use bevy_color::{Alpha, Color, Hsla, LinearRgba};
use bevy_ecs::prelude::*;
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{Parser, match_ignore_ascii_case};
use bevy_flair::parser::{CssError, CssErrorCode};
use bevy_math::Vec2;
use bevy_platform::collections::HashMap;
use bevy_reflect::{Reflect, std_traits::ReflectDefault};
use bevy_text::{
    ComputedTextBlock, Font, FontSource, FontStyle, TextFont, TextLayoutInfo, TextSpan,
};
use bevy_ui::ComputedNode;
use bevy_ui::widget::Text;

use super::rich_text::{MarkupShown, SpanEffect, SpanLook};

/// Whether an element reads the tags in its text, as `-abyss-text-markup` says.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone, PartialEq)]
pub enum TextMarkup {
    /// Its tags format and move its text, and are not shown.
    #[default]
    Tags,
    /// Its text is shown as written, tags and all: for what players type.
    Plain,
}

/// What moves an element's letters, or a run of them.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone, PartialEq)]
pub enum TextEffectKind {
    /// Nothing: the letters stay as laid out.
    #[default]
    None,
    /// Each letter rises and falls a little after the one before; its strength is how far, 4
    /// pixels.
    Wave,
    /// Small random jumps; its strength is how far, 1.5 pixels.
    Shake,
    /// Colors run through the letters; its strength is how colorful, 0.9.
    Rainbow,
    /// Letters breathe in and out of view; its strength is how far out, 0.65 of the way.
    Fade,
    /// Letters hop one after another; its strength is how high, 8 pixels.
    Bounce,
    /// Letters swell and settle one after another; its strength is how much bigger at the most,
    /// 0.35 of their size.
    Pop,
    /// Letters turn around one after another; its strength is how many turns each time, 1.
    Spin,
}

impl TextEffectKind {
    /// The effect a tag or a sheet names, `wave`; none for a name it is not.
    pub fn named(name: &str) -> Option<Self> {
        Some(match name.to_ascii_lowercase().as_str() {
            "none" => Self::None,
            "wave" => Self::Wave,
            "shake" => Self::Shake,
            "rainbow" => Self::Rainbow,
            "fade" => Self::Fade,
            "bounce" => Self::Bounce,
            "pop" => Self::Pop,
            "spin" => Self::Spin,
            _ => return None,
        })
    }
}

/// How an element's text is read and moved, as its sheets say: whether its tags are read, the
/// effect on all of it, and its typewriter. At its default its tags are read and nothing moves.
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct UiText {
    /// Whether the tags in its text are read, `-abyss-text-markup`.
    pub markup: TextMarkup,
    /// What moves all its letters, `-abyss-text-effect`; a run's own tag wins over it.
    pub effect: TextEffectKind,
    /// How fast it moves, 1 as the effect is, `-abyss-text-effect-speed`.
    pub effect_speed: f32,
    /// How far, as the effect measures it; 0 for the effect's own, `-abyss-text-effect-strength`.
    pub effect_strength: f32,
    /// How many letters a second the typewriter reveals; 0 shows them all at once,
    /// `-abyss-text-reveal`.
    pub reveal: f32,
}

impl Default for UiText {
    fn default() -> Self {
        Self {
            markup: TextMarkup::Tags,
            effect: TextEffectKind::None,
            effect_speed: 1.0,
            effect_strength: 0.0,
            reveal: 0.0,
        }
    }
}

/// The CSS name of [`UiText::markup`].
pub const MARKUP: &str = "-abyss-text-markup";
/// The CSS name of [`UiText::effect`].
pub const EFFECT: &str = "-abyss-text-effect";
/// The CSS name of [`UiText::effect_speed`].
pub const EFFECT_SPEED: &str = "-abyss-text-effect-speed";
/// The CSS name of [`UiText::effect_strength`].
pub const EFFECT_STRENGTH: &str = "-abyss-text-effect-strength";
/// The CSS name of [`UiText::reveal`].
pub const REVEAL: &str = "-abyss-text-reveal";

/// What the engine says of a text property it cannot read.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9110, "text effect");

/// What a letter does this frame: where it moves from where it was laid out, the color it takes
/// where an effect gives one, how see-through it is drawn, 1 as it is, and how it is sized, turned
/// and leaned about its middle: `scale` times its size, `turn` radians clockwise, and `slant` as
/// far right as it is above its middle, times that. Positions and moves are in the screen's pixels,
/// as Bevy lays text out.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct GlyphLook {
    pub(crate) position: Vec2,
    pub(crate) offset: Vec2,
    pub(crate) color: Option<LinearRgba>,
    pub(crate) alpha: f32,
    pub(crate) scale: f32,
    pub(crate) turn: f32,
    pub(crate) slant: f32,
}

/// The look of a letter laid out at `position` that nothing moves.
pub(crate) fn laid(position: Vec2) -> GlyphLook {
    GlyphLook {
        position,
        offset: Vec2::ZERO,
        color: None,
        alpha: 1.0,
        scale: 1.0,
        turn: 0.0,
        slant: 0.0,
    }
}

/// Whether a letter that looks so is drawn other than upright at its own size: by a draw of its
/// own, which Bevy turns and sizes as the whole of its batch.
fn reshaped(look: &GlyphLook) -> bool {
    look.scale != 1.0 || look.turn != 0.0 || look.slant != 0.0
}

/// What each letter of an element does this frame, by where it was laid out: worked out again as
/// they move or the text is laid out again, so a snapshot of the world leaves it alone.
#[derive(Component, Clone, Debug, Default, PartialEq)]
#[component(clone_behavior = Ignore)]
pub(crate) struct GlyphLooks {
    /// Each letter's look, in the order the typewriter reveals them.
    pub(crate) letters: Vec<GlyphLook>,
    /// Whether its letters only lean, worked out again only as the text is laid out again.
    pub(crate) still: bool,
}

/// Where an element's typewriter is: when it started on its text, in seconds of the real clock,
/// and whether its last letter has been shown. Started again with each text, so a snapshot of the
/// world leaves it alone.
#[derive(Component, Clone, Copy, Debug, PartialEq)]
#[component(clone_behavior = Ignore)]
pub(crate) struct Revealing {
    pub(crate) started: f64,
    pub(crate) done: bool,
}

/// Registers [`UiText`] with bevy_flair, a property for each of its fields.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, RegisterComponentPropertiesExt,
    };

    app.register_type::<UiText>();
    app.register_type::<TextMarkup>();
    app.register_type::<TextEffectKind>();
    {
        let registry = app.world().resource::<bevy_ecs::reflect::AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<TextMarkup>()) {
            registration.insert(bevy_flair::parser::ReflectParseCss(markup));
        }
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<TextEffectKind>()) {
            registration.insert(bevy_flair::parser::ReflectParseCss(effect));
        }
    }
    app.register_component_properties::<UiText>();
    let path = <UiText as bevy_reflect::TypePath>::type_path();
    for (css, field) in [
        (MARKUP, ".markup"),
        (EFFECT, ".effect"),
        (EFFECT_SPEED, ".effect_speed"),
        (EFFECT_STRENGTH, ".effect_strength"),
        (REVEAL, ".reveal"),
    ] {
        let name = PropertyCanonicalName::new(path, PropertyPath::parse(field));
        app.world().resource::<CssPropertyRegistry>().register_property(css, name);
    }
}

/// Reads `-abyss-text-markup`: `tags` or `plain`.
fn markup(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    bevy_flair::parser::parse_property_value_with(parser, |parser| {
        let word = parser.expect_ident()?.clone();
        let read = match_ignore_ascii_case! { &word,
            "tags" => TextMarkup::Tags,
            "plain" => TextMarkup::Plain,
            _ => return Err(CssError::new_unlocated(UNREAD, "Neither tags nor plain")),
        };
        Ok(ReflectValue::new(read))
    })
}

/// Reads `-abyss-text-effect`: `none`, `wave`, `shake`, `rainbow`, `fade`, `bounce`, `pop` or
/// `spin`.
fn effect(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    bevy_flair::parser::parse_property_value_with(parser, |parser| {
        let word = parser.expect_ident()?.clone();
        let read = TextEffectKind::named(&word).ok_or_else(|| {
            CssError::new_unlocated(
                UNREAD,
                "Not none, wave, shake, rainbow, fade, bounce, pop or spin",
            )
        })?;
        Ok(ReflectValue::new(read))
    })
}

/// How long one letter of a typewriter fades in at most, in seconds.
const MOST_FADE: f64 = 0.1;

/// Starts each element's typewriter again as its text changes, or as it starts revealing: at once
/// where it was revealing, so the new text is never drawn whole for a frame.
#[allow(clippy::type_complexity, reason = "one query, of what a typewriter starts on")]
pub(crate) fn restart(
    mut commands: Commands,
    clock: Res<bevy_time::Time<bevy_time::Real>>,
    mut texts: Query<
        (Entity, Ref<Text>, Option<Ref<UiText>>, Option<&mut Revealing>),
        Or<(Changed<Text>, Changed<UiText>, With<Revealing>)>,
    >,
) {
    let now = clock.elapsed_secs_f64();
    for (entity, text, ui, revealing) in &mut texts {
        let reveals = ui.as_ref().is_some_and(|ui| ui.reveal > 0.0);
        match revealing {
            Some(_) if !reveals => {
                commands.entity(entity).remove::<Revealing>();
            }
            Some(mut revealing) if text.is_changed() => {
                *revealing = Revealing { started: now, done: false };
            }
            None if reveals => {
                commands.entity(entity).insert(Revealing { started: now, done: false });
            }
            _ => {}
        }
    }
}

/// What a run of letters does: its effect, how fast, how far, and where its letters stand in it.
#[derive(Clone, Copy)]
struct Moving {
    kind: TextEffectKind,
    speed: f32,
    strength: f32,
}

/// What a run's sections lean by, by its font: the tangent of the angle parley says to lean a run
/// whose font is asked to slant and has no slanted face (fontique 0.11.1, `src/font.rs:105-131`),
/// which Bevy draws upright (bevy_text 0.20.1 reads no synthesis); 0 for an upright run, or one
/// whose font slants itself, by a face or an axis. Kept by family and face asked for, but not for a
/// family the fonts do not hold yet, which may be loading.
#[derive(Default)]
pub(crate) struct Leans(HashMap<(String, u16, u32, u32), f32>);

/// How far the letters of a run in `font` lean; see [`Leans`].
fn lean_of(
    font: &TextFont,
    fonts: &bevy_asset::Assets<Font>,
    context: &mut parley::FontContext,
    known: &mut Leans,
) -> f32 {
    let asked = match font.style {
        FontStyle::Normal => return 0.0,
        FontStyle::Italic => u32::MAX,
        FontStyle::Oblique(angle) => angle.unwrap_or(14.0).to_bits(),
    };
    let family = match &font.font {
        FontSource::Handle(handle) => match fonts.get(handle.id()) {
            Some(loaded) => loaded.alias.clone(),
            None => return 0.0,
        },
        FontSource::Family(name) => name.to_string(),
        _ => return 0.0,
    };
    let key = (family, font.weight.0, font.width.0.to_bits(), asked);
    if let Some(lean) = known.0.get(&key) {
        return *lean;
    }
    let mut query = context.collection.query(&mut context.source_cache);
    query.set_families([parley::fontique::QueryFamily::Named(&key.0)]);
    query.set_attributes(parley::fontique::Attributes::new(
        font.width.into(),
        font.style.into(),
        font.weight.into(),
    ));
    let mut skew = None;
    query.matches_with(|matched| {
        skew = Some(matched.synthesis.skew());
        parley::fontique::QueryStatus::Stop
    });
    let Some(skew) = skew else {
        return 0.0;
    };
    let lean = skew.map_or(0.0, |degrees| degrees.to_radians().tan());
    known.0.insert(key, lean);
    lean
}

/// Works out what each letter of each element with an effect, a typewriter or a leaning run does
/// this frame. An element whose letters move is marked changed each frame for them to be drawn so;
/// one whose letters only lean is worked out again as it is laid out again, and marked changed
/// only where that changed how they look; one that no longer moves or leans is marked once more,
/// to be drawn as laid out.
#[allow(clippy::type_complexity, reason = "one query, of what a text's letters are moved by")]
#[allow(clippy::too_many_arguments, reason = "a system, given what it reads")]
pub(crate) fn look(
    mut commands: Commands,
    clock: Res<bevy_time::Time<bevy_time::Real>>,
    mut events: ResMut<super::document::UiEvents>,
    mut texts: Query<(
        Entity,
        &Text,
        Ref<TextLayoutInfo>,
        &ComputedTextBlock,
        &mut ComputedNode,
        Option<Ref<UiText>>,
        Option<&MarkupShown>,
        Option<&mut Revealing>,
        Option<&mut GlyphLooks>,
    )>,
    spans: Query<(&TextSpan, Option<&SpanLook>)>,
    faces: Query<&TextFont>,
    fonts: Res<bevy_asset::Assets<Font>>,
    mut context: ResMut<bevy_text::FontCx>,
    mut known: Local<Leans>,
) {
    let now = clock.elapsed_secs_f64();
    for (entity, text, layout, block, mut node, ui, shown, mut revealing, looks) in &mut texts {
        let own = ui.as_ref().map(|ui| Moving {
            kind: ui.effect,
            speed: ui.effect_speed,
            strength: ui.effect_strength,
        });
        let spans_move = shown.is_some_and(|shown| {
            shown.segments.iter().any(|segment| segment.style.effect.is_some())
        });
        let moves = own.is_some_and(|own| own.kind != TextEffectKind::None) || spans_move;
        let reveal = ui.as_ref().map_or(0.0, |ui| ui.reveal);
        // A typewriter just given its text starts this frame, before its start is kept.
        let started = revealing.as_ref().map_or(now, |revealing| revealing.started);
        let revealing_now =
            reveal > 0.0 && revealing.as_ref().is_none_or(|revealing| !revealing.done);
        let animated = moves || revealing_now;
        // Still letters looked at already, laid out as they were and told nothing new: those that
        // only lean, and those that nothing moves, which lean only once laid out again, as their font
        // asks for a slant. Most of an interface's texts, passed over with nothing worked out.
        let unchanged = !layout.is_changed() && ui.as_ref().is_none_or(|ui| !ui.is_changed());
        if !animated && unchanged && looks.as_ref().is_none_or(|looks| looks.still) {
            continue;
        }

        let sections: Vec<Section> = block
            .entities()
            .iter()
            .map(|section| {
                let lean = faces
                    .get(section.entity)
                    .map_or(0.0, |font| lean_of(font, &fonts, &mut context.context, &mut known));
                if section.entity == entity {
                    return Section { words: text.0.as_str(), effect: None, pause: 0.0, lean };
                }
                let (words, look) = spans.get(section.entity).unwrap_or((&EMPTY_SPAN, None));
                Section {
                    words: words.0.as_str(),
                    effect: look.and_then(|look| look.effect),
                    pause: look.map_or(0.0, |look| look.pause),
                    lean,
                }
            })
            .collect();
        let leans = sections.iter().any(|section| section.lean != 0.0);
        if !animated && !leans {
            if looks.is_some() {
                commands.entity(entity).remove::<GlyphLooks>();
                node.set_changed();
            }
            continue;
        }

        let order = reading_order(&layout, &sections);
        let scale = 1.0 / node.inverse_scale_factor().max(f32::EPSILON);
        let mut made = Vec::with_capacity(layout.glyphs.len());
        let mut counted: HashMap<u32, usize> = HashMap::default();
        let mut waited = 0.0f64;
        let mut entered = vec![false; sections.len()];
        let mut last_due = 0.0f64;
        for (place, &glyph) in order.iter().enumerate() {
            let laid_out = &layout.glyphs[glyph];
            let section_index = laid_out.section_index as usize;
            let section = sections.get(section_index).copied().unwrap_or_default();
            if !entered.get(section_index).copied().unwrap_or(true) {
                entered[section_index] = true;
                waited += f64::from(section.pause);
            }
            let index = counted.entry(laid_out.section_index).or_default();
            let moving = match section.effect {
                Some(effect) => Some((
                    Moving {
                        kind: effect.kind,
                        speed: effect.speed.unwrap_or(own.map_or(1.0, |own| own.speed)),
                        strength: effect.strength.unwrap_or(0.0),
                    },
                    *index,
                )),
                None => own.filter(|own| own.kind != TextEffectKind::None).map(|own| (own, place)),
            };
            *index += 1;
            let mut glyph_look = laid(laid_out.position);
            if section.lean != 0.0 {
                lean_on(&mut glyph_look, section.lean, baseline(&layout, laid_out));
            }
            if let Some((moving, at)) = moving {
                effect_on(&mut glyph_look, moving, at, now as f32, scale);
            }
            if revealing_now {
                let due = place as f64 / f64::from(reveal) + waited;
                last_due = due;
                let fade = (1.0 / f64::from(reveal)).min(MOST_FADE);
                let shown_for = now - started - due;
                glyph_look.alpha *= (shown_for / fade).clamp(0.0, 1.0) as f32;
            }
            made.push(glyph_look);
        }

        if let Some(revealing) = revealing.as_deref_mut().filter(|_| revealing_now) {
            let fade = (1.0 / f64::from(reveal)).min(MOST_FADE);
            if now - revealing.started >= last_due + fade {
                revealing.done = true;
                events.push(super::shared::UiEvent {
                    entity: entity.to_bits(),
                    kind: super::shared::ui_event_kind::REVEALED,
                    value: 0.0,
                });
            }
        }

        let looks_now = GlyphLooks { letters: made, still: !animated };
        match looks {
            Some(mut kept) => {
                if *kept != looks_now {
                    *kept = looks_now;
                    node.set_changed();
                } else if animated {
                    node.set_changed();
                }
            }
            None => {
                commands.entity(entity).insert(looks_now);
                node.set_changed();
            }
        }
    }
}

/// What the letters of one section of a text are moved by: its words, its run's effect, the
/// typewriter's pause before it, and how far it leans.
#[derive(Clone, Copy, Default)]
struct Section<'a> {
    words: &'a str,
    effect: Option<SpanEffect>,
    pause: f32,
    lean: f32,
}

/// What a section whose span is gone reads as.
static EMPTY_SPAN: TextSpan = TextSpan(String::new());

/// The line a laid out letter stands on, its run's, as far down as its run's underline: a little
/// below its baseline, which Bevy does not give, so a leaning run moves as one.
fn baseline(layout: &TextLayoutInfo, glyph: &bevy_text::PositionedGlyph) -> f32 {
    layout
        .run_geometry
        .iter()
        .find(|run| {
            run.section_index == glyph.section_index
                && run.bounds.min.y <= glyph.position.y
                && glyph.position.y <= run.bounds.max.y
        })
        .map_or(glyph.position.y, |run| run.underline_y)
}

/// Leans `glyph` by `lean` about the line at `baseline`: its shape about its middle, and its middle
/// right as far as it stands above the line, so the run's letters keep their feet.
fn lean_on(glyph: &mut GlyphLook, lean: f32, baseline: f32) {
    glyph.slant += lean;
    glyph.offset.x += lean * (baseline - glyph.position.y);
}

/// The order the typewriter reveals an element's letters in, as indices of its laid out letters:
/// line by line, each line left to right, but a run whose words read right to left from the right.
fn reading_order(layout: &TextLayoutInfo, sections: &[Section]) -> Vec<usize> {
    let backwards: Vec<bool> =
        sections.iter().map(|section| reads_backwards(section.words)).collect();
    let mut order: Vec<usize> = (0..layout.glyphs.len()).collect();
    order.sort_by(|&a, &b| {
        let (first, second) = (&layout.glyphs[a], &layout.glyphs[b]);
        first.line_index.cmp(&second.line_index).then_with(|| {
            let back = |glyph: &bevy_text::PositionedGlyph| {
                backwards.get(glyph.section_index as usize).copied().unwrap_or(false)
            };
            if back(first) && back(second) {
                second.position.x.total_cmp(&first.position.x)
            } else {
                first.position.x.total_cmp(&second.position.x)
            }
        })
    });
    order
}

/// Whether `words` read right to left: whether their first letter that has a direction is of a
/// script written so - Hebrew, Arabic, Syriac, Thaana, N'Ko and their kin.
pub(crate) fn reads_backwards(words: &str) -> bool {
    for letter in words.chars() {
        let code = u32::from(letter);
        if matches!(code, 0x0590..=0x08FF | 0xFB1D..=0xFDFF | 0xFE70..=0xFEFF | 0x10800..=0x10FFF | 0x1E800..=0x1EFFF)
        {
            return true;
        }
        if letter.is_alphabetic() {
            return false;
        }
    }
    false
}

/// Moves, colors or fades `glyph` as `moving` does to the letter at `at` in its run, `time` seconds
/// in, its moves `scale` screen pixels to the interface's one.
fn effect_on(glyph: &mut GlyphLook, moving: Moving, at: usize, time: f32, scale: f32) {
    let at = at as f32;
    let t = time * moving.speed.max(0.0);
    let strength = |own: f32| if moving.strength > 0.0 { moving.strength } else { own };
    match moving.kind {
        TextEffectKind::None => {}
        TextEffectKind::Wave => {
            glyph.offset.y = (t * 5.0 + at * 0.55).sin() * strength(4.0) * scale;
        }
        TextEffectKind::Shake => {
            let step = (t * 24.0).floor();
            let noise = |seed: f32| ((seed * 12.9898).sin() * 43758.547).rem_euclid(1.0);
            let far = strength(1.5) * scale;
            glyph.offset =
                Vec2::new(noise(step + at * 31.0), noise(step + at * 31.0 + 7.0)) * 2.0 * far - far;
        }
        TextEffectKind::Rainbow => {
            let hue = (at * 28.0 + t * 140.0).rem_euclid(360.0);
            let color = Color::from(Hsla::new(hue, strength(0.9).min(1.0), 0.65, 1.0));
            glyph.color = Some(color.to_linear());
        }
        TextEffectKind::Fade => {
            let depth = strength(0.65).min(1.0);
            glyph.alpha *= 1.0 - depth * (0.5 + 0.5 * (t * 3.0 - at * 0.4).sin());
        }
        TextEffectKind::Bounce => {
            let phase = (t * 1.4 - at * 0.07).rem_euclid(1.6);
            if phase < 0.5 {
                glyph.offset.y =
                    -(phase / 0.5 * std::f32::consts::PI).sin() * strength(8.0) * scale;
            }
        }
        TextEffectKind::Pop => {
            let phase = (t * 1.2 - at * 0.08).rem_euclid(1.8);
            if phase < 0.35 {
                glyph.scale *= 1.0 + (phase / 0.35 * std::f32::consts::PI).sin() * strength(0.35);
            }
        }
        TextEffectKind::Spin => {
            let phase = (t * 0.9 - at * 0.1).rem_euclid(2.2);
            if phase < 0.6 {
                let along = phase / 0.6;
                let eased = along * along * (3.0 - 2.0 * along);
                glyph.turn += eased * strength(1.0) * std::f32::consts::TAU;
            }
        }
    }
}

/// The batches of each element's text shadow, by the render entity each is extracted as, by the
/// element's main entity. Bevy extracts a shadow's letters just before its text's, in batches of
/// the same kind and depth (bevy_ui_render 0.20.1, `src/lib.rs:1612-1788`), so what letters an
/// element has between the two is its shadow's ([`mark_shadows`]); a letter of the shadow drawn on
/// its own is one too ([`apply_looks`]).
#[derive(Resource, Default)]
pub(crate) struct ShadowGlyphs(pub(crate) bevy_render::sync_world::MainEntityHashMap<Vec<Entity>>);

/// The shadow batches of the element `main`.
pub(crate) fn shadows_of(
    shadows: &ShadowGlyphs,
    main: bevy_render::sync_world::MainEntity,
) -> &[Entity] {
    shadows.0.get(&main).map_or(&[], Vec::as_slice)
}

/// Notes the shadow batches of each element extracted again, as its shadow is extracted and its
/// text is not yet.
pub(crate) fn mark_shadows(
    shadowed: bevy_render::Extract<Query<(), With<bevy_ui::widget::TextShadow>>>,
    nodes: Res<bevy_ui_render::ExtractedUiNodes>,
    mut shadows: ResMut<ShadowGlyphs>,
) {
    if shadowed.is_empty() && shadows.0.is_empty() {
        return;
    }
    for main in &nodes.changed {
        if !shadowed.contains(main.id()) {
            shadows.0.remove(main);
            continue;
        }
        let found: Vec<Entity> = nodes
            .uinodes
            .get(main)
            .map(|(_, extracted)| {
                extracted
                    .iter()
                    .filter(|(_, node)| {
                        matches!(node.item, bevy_ui_render::ExtractedUiItem::Glyphs { .. })
                    })
                    .map(|(render, _)| *render)
                    .collect()
            })
            .unwrap_or_default();
        if found.is_empty() {
            shadows.0.remove(main);
        } else {
            shadows.0.insert(*main, found);
        }
    }
}

/// Moves, colors and fades each letter of each element whose letters move or lean, as the render
/// world is given it again: its shadow's letters too, but in their own color.
///
/// Bevy draws a batch of letters through one transform, the element's (bevy_ui_render 0.20.1,
/// `src/lib.rs:2353-2358`), so a letter sized, turned or leaned is drawn by a node of its own,
/// whose transform is the batch's followed by the letter's, and the batch is cut around it into
/// nodes in the order its letters were: nodes of one depth are drawn in the order given (the phase
/// sorts them with `IndexMap::sort_by_key`, which keeps that order, `src/render_pass.rs:133-135`),
/// so the letters keep their order, and a shadow's are still drawn under the text's. Its own nodes
/// are the element's, dropped with the rest as it changes again (`src/lib.rs:690-694`).
pub(crate) fn apply_looks(
    mut commands: Commands,
    looks: bevy_render::Extract<Query<&GlyphLooks>>,
    mut nodes: ResMut<bevy_ui_render::ExtractedUiNodes>,
    mut shadows: ResMut<ShadowGlyphs>,
) {
    use bevy_ui_render::ExtractedUiItem;

    // No letter anywhere moves or leans, as in most frames of most games.
    if looks.is_empty() {
        return;
    }
    let nodes = nodes.as_mut();
    for main in &nodes.changed {
        let main = *main;
        let Ok(looks) = looks.get(main.id()) else {
            continue;
        };
        let Some((_, extracted)) = nodes.uinodes.get_mut(&main) else {
            continue;
        };
        let found: HashMap<(u32, u32), &GlyphLook> = looks
            .letters
            .iter()
            .map(|look| ((look.position.x.to_bits(), look.position.y.to_bits()), look))
            .collect();
        let shadow = shadows_of(&shadows, main).to_vec();
        let mut kept = bevy_ecs::entity::EntityIndexMap::default();
        let mut new_shadows = Vec::new();
        for (render, mut node) in extracted.drain(..) {
            let ExtractedUiItem::Glyphs { glyphs } = &mut node.item else {
                kept.insert(render, node);
                continue;
            };
            let in_shadow = shadow.contains(&render);
            let mut shapes = Vec::with_capacity(glyphs.len());
            for glyph in glyphs.iter_mut() {
                let key = (glyph.translation.x.to_bits(), glyph.translation.y.to_bits());
                let Some(look) = found.get(&key) else {
                    shapes.push(None);
                    continue;
                };
                glyph.translation += look.offset;
                if !in_shadow && let Some(color) = look.color {
                    glyph.color = color.with_alpha(glyph.color.alpha());
                }
                glyph.color.set_alpha(glyph.color.alpha() * look.alpha);
                shapes.push(reshaped(look).then(|| glyph_shape(look)));
            }
            if shapes.iter().all(Option::is_none) {
                kept.insert(render, node);
                continue;
            }
            let glyphs = std::mem::take(glyphs);
            let mut cut = Cut { node: &node, first: Some(render), made: Vec::new() };
            let mut run = Vec::new();
            for (glyph, shape) in glyphs.into_iter().zip(shapes) {
                match shape {
                    None => run.push(glyph),
                    Some(shape) => {
                        if !run.is_empty() {
                            cut.place(&mut kept, &mut commands, std::mem::take(&mut run), None);
                        }
                        let at = glyph.translation;
                        let alone = bevy_ui_render::ExtractedGlyph {
                            color: glyph.color,
                            translation: Vec2::ZERO,
                            rect: glyph.rect,
                        };
                        cut.place(&mut kept, &mut commands, vec![alone], Some((at, shape)));
                    }
                }
            }
            if !run.is_empty() {
                cut.place(&mut kept, &mut commands, run, None);
            }
            if in_shadow {
                new_shadows.extend(cut.made);
            }
        }
        *extracted = kept;
        if !new_shadows.is_empty() {
            shadows.0.entry(main).or_default().extend(new_shadows);
        }
    }
}

/// A batch of letters being cut into nodes, in order: the batch's own render entity goes to the
/// first, and each other is made.
struct Cut<'a> {
    node: &'a bevy_ui_render::ExtractedUiNode,
    first: Option<Entity>,
    made: Vec<Entity>,
}

impl Cut<'_> {
    /// Adds a node of `glyphs` to `kept`, drawn through the batch's transform, followed, for a
    /// letter on its own, by its place and its shape.
    fn place(
        &mut self,
        kept: &mut bevy_ecs::entity::EntityIndexMap<bevy_ui_render::ExtractedUiNode>,
        commands: &mut Commands,
        glyphs: Vec<bevy_ui_render::ExtractedGlyph>,
        shape: Option<(Vec2, bevy_math::Affine2)>,
    ) {
        let render = self.first.take().unwrap_or_else(|| {
            let made = commands.spawn_empty().id();
            self.made.push(made);
            made
        });
        let transform = match shape {
            Some((at, shape)) => {
                self.node.transform * bevy_math::Affine2::from_translation(at) * shape
            }
            None => self.node.transform,
        };
        kept.insert(
            render,
            bevy_ui_render::ExtractedUiNode {
                z_order: self.node.z_order,
                image: self.node.image,
                clip: self.node.clip.clone(),
                transform,
                item: bevy_ui_render::ExtractedUiItem::Glyphs { glyphs },
            },
        );
    }
}

/// How a letter that looks so is shaped about its middle: leaned, then sized, then turned.
fn glyph_shape(look: &GlyphLook) -> bevy_math::Affine2 {
    // y grows down the screen, so a letter's top, above its middle, is where y is less: leaning
    // right takes x the other way to y.
    let lean = bevy_math::Mat2::from_cols(Vec2::X, Vec2::new(-look.slant, 1.0));
    bevy_math::Affine2::from_mat2(
        bevy_math::Mat2::from_angle(look.turn)
            * bevy_math::Mat2::from_diagonal(Vec2::splat(look.scale))
            * lean,
    )
}

/// Whether an element's typewriter has shown its last letter: so, too, where it has none.
pub fn revealed(world: &World, entity: Entity) -> bool {
    match world.get::<Revealing>(entity) {
        Some(revealing) => revealing.done,
        // Given a typewriter this frame, it starts at the next look.
        None => world.get::<UiText>(entity).is_none_or(|ui| ui.reveal <= 0.0),
    }
}

/// Shows all of an element's text at once, where its typewriter is revealing it: it says it is
/// revealed as it is next drawn.
pub fn reveal_all(world: &mut World, entity: Entity) {
    let all = Revealing { started: f64::NEG_INFINITY, done: false };
    if revealed(world, entity) {
        return;
    }
    match world.get_mut::<Revealing>(entity) {
        Some(mut revealing) => *revealing = all,
        None => {
            world.entity_mut(entity).insert(all);
        }
    }
}

#[cfg(test)]
mod tests;
