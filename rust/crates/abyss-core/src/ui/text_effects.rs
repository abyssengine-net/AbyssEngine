//! Text that moves: each letter of an element's text moved, colored and faded a frame at a time by
//! an effect - a wave, a shake, a rainbow, a fade, a bounce - and revealed a letter at a time by the
//! typewriter. A whole element's effect and its typewriter are set by its sheets ([`UiText`]); a
//! run of its text has its own by its tags (`super::rich_text`).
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
//! keep their own color. What changes a letter's size or turns it is not given to the renderer, so
//! no effect does.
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
use bevy_text::{ComputedTextBlock, TextLayoutInfo, TextSpan};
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
/// where an effect gives one, and how see-through it is drawn, 1 as it is. Positions and moves are
/// in the screen's pixels, as Bevy lays text out.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct GlyphLook {
    pub(crate) position: Vec2,
    pub(crate) offset: Vec2,
    pub(crate) color: Option<LinearRgba>,
    pub(crate) alpha: f32,
}

/// What each letter of an element does this frame, by where it was laid out: worked out again each
/// frame, so a snapshot of the world leaves it alone.
#[derive(Component, Clone, Debug, Default, PartialEq)]
#[component(clone_behavior = Ignore)]
pub(crate) struct GlyphLooks(pub(crate) Vec<GlyphLook>);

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

/// Reads `-abyss-text-effect`: `none`, `wave`, `shake`, `rainbow`, `fade` or `bounce`.
fn effect(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    bevy_flair::parser::parse_property_value_with(parser, |parser| {
        let word = parser.expect_ident()?.clone();
        let read = TextEffectKind::named(&word).ok_or_else(|| {
            CssError::new_unlocated(UNREAD, "Not none, wave, shake, rainbow, fade or bounce")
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

/// Works out what each letter of each element with an effect or a typewriter does this frame, and
/// marks the element changed for its letters to be drawn so; an element that no longer moves is
/// marked once more, to be drawn as laid out.
#[allow(clippy::type_complexity, reason = "one query, of what a text's letters are moved by")]
pub(crate) fn look(
    mut commands: Commands,
    clock: Res<bevy_time::Time<bevy_time::Real>>,
    mut events: ResMut<super::document::UiEvents>,
    mut texts: Query<(
        Entity,
        &Text,
        &TextLayoutInfo,
        &ComputedTextBlock,
        &mut ComputedNode,
        Option<&UiText>,
        Option<&MarkupShown>,
        Option<&mut Revealing>,
        Option<&mut GlyphLooks>,
    )>,
    spans: Query<(&TextSpan, Option<&SpanLook>)>,
) {
    let now = clock.elapsed_secs_f64();
    for (entity, text, layout, block, mut node, ui, shown, mut revealing, looks) in &mut texts {
        let own = ui.map(|ui| Moving {
            kind: ui.effect,
            speed: ui.effect_speed,
            strength: ui.effect_strength,
        });
        let spans_move = shown.is_some_and(|shown| {
            shown.segments.iter().any(|segment| segment.style.effect.is_some())
        });
        let moves = own.is_some_and(|own| own.kind != TextEffectKind::None) || spans_move;
        let reveal = ui.map_or(0.0, |ui| ui.reveal);
        // A typewriter just given its text starts this frame, before its start is kept.
        let started = revealing.as_ref().map_or(now, |revealing| revealing.started);
        let revealing_now =
            reveal > 0.0 && revealing.as_ref().is_none_or(|revealing| !revealing.done);
        if !moves && !revealing_now {
            if looks.is_some() {
                commands.entity(entity).remove::<GlyphLooks>();
                node.set_changed();
            }
            continue;
        }

        // Each section's words, effect and pause, the element's own first.
        let sections: Vec<(&str, Option<SpanEffect>, f32)> = block
            .entities()
            .iter()
            .map(|section| {
                if section.entity == entity {
                    (text.0.as_str(), None, 0.0)
                } else {
                    spans.get(section.entity).map_or(("", None, 0.0), |(words, look)| {
                        (
                            words.0.as_str(),
                            look.and_then(|look| look.effect),
                            look.map_or(0.0, |l| l.pause),
                        )
                    })
                }
            })
            .collect();

        let order = reading_order(layout, &sections);
        let scale = 1.0 / node.inverse_scale_factor().max(f32::EPSILON);
        let mut made = Vec::with_capacity(layout.glyphs.len());
        let mut counted: HashMap<u32, usize> = HashMap::default();
        let mut waited = 0.0f64;
        let mut entered = vec![false; sections.len()];
        let mut last_due = 0.0f64;
        for (place, &glyph) in order.iter().enumerate() {
            let laid = &layout.glyphs[glyph];
            let section = laid.section_index as usize;
            let (_, span_effect, pause) = sections.get(section).copied().unwrap_or(("", None, 0.0));
            if !entered.get(section).copied().unwrap_or(true) {
                entered[section] = true;
                waited += f64::from(pause);
            }
            let index = counted.entry(laid.section_index).or_default();
            let moving = match span_effect {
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
            let mut glyph_look =
                GlyphLook { position: laid.position, offset: Vec2::ZERO, color: None, alpha: 1.0 };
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

        let looks_now = GlyphLooks(made);
        match looks {
            Some(mut kept) => {
                if *kept != looks_now {
                    *kept = looks_now;
                }
            }
            None => {
                commands.entity(entity).insert(looks_now);
            }
        }
        node.set_changed();
    }
}

/// The order the typewriter reveals an element's letters in, as indices of its laid out letters:
/// line by line, each line left to right, but a run whose words read right to left from the right.
fn reading_order(
    layout: &TextLayoutInfo,
    sections: &[(&str, Option<SpanEffect>, f32)],
) -> Vec<usize> {
    let backwards: Vec<bool> =
        sections.iter().map(|(words, _, _)| reads_backwards(words)).collect();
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
    }
}

/// Moves, colors and fades each letter of each element whose letters move, as the render world is
/// given it again: its shadow's letters too, but in their own color.
pub(crate) fn apply_looks(
    looks: bevy_render::Extract<Query<(&GlyphLooks, Has<bevy_ui::widget::TextShadow>)>>,
    mut nodes: ResMut<bevy_ui_render::ExtractedUiNodes>,
) {
    let changed: Vec<bevy_render::sync_world::MainEntity> = nodes.changed.iter().copied().collect();
    let nodes = nodes.as_mut();
    for main in changed {
        let Ok((looks, shadowed)) = looks.get(main.id()) else {
            continue;
        };
        let Some((_, extracted)) = nodes.uinodes.get_mut(&main) else {
            continue;
        };
        let found: HashMap<(u32, u32), &GlyphLook> = looks
            .0
            .iter()
            .map(|look| ((look.position.x.to_bits(), look.position.y.to_bits()), look))
            .collect();
        let batches = extracted
            .values()
            .filter(|node| matches!(node.item, bevy_ui_render::ExtractedUiItem::Glyphs { .. }))
            .count();
        let shadow_batches = if shadowed { batches / 2 } else { 0 };
        let mut batch = 0;
        for node in extracted.values_mut() {
            let bevy_ui_render::ExtractedUiItem::Glyphs { glyphs } = &mut node.item else {
                continue;
            };
            let shadow = batch < shadow_batches;
            batch += 1;
            for glyph in glyphs {
                let key = (glyph.translation.x.to_bits(), glyph.translation.y.to_bits());
                let Some(look) = found.get(&key) else {
                    continue;
                };
                glyph.translation += look.offset;
                if !shadow && let Some(color) = look.color {
                    glyph.color = color.with_alpha(glyph.color.alpha());
                }
                glyph.color.set_alpha(glyph.color.alpha() * look.alpha);
            }
        }
    }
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
