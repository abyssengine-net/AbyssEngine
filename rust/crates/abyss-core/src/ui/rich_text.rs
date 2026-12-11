//! Rich text: tags written in an element's text that format it and move it, `The <shake>whole
//! pier</shake> is <color=#ff6040>red</color>`.
//!
//! # What is written, and what is shown
//!
//! An element's `Text` keeps what was written, tags and all: what code, a document, a localized
//! string or the Inspector gave it, and what a file keeps. What is shown is made from it each time
//! it changes ([`show`]): the words before the first tag in the element's own `Text`, which Bevy
//! lays out as its first section, and the rest in `TextSpan`s of the engine's under it, each in its
//! own font, color and lines, carrying the effect and the typewriter's pause its tags gave it
//! ([`SpanLook`]). Bevy keeps the layout it makes of a text to itself (bevy_text 0.20.1,
//! `src/text.rs:40-47`), so a span is the only thing a glyph says it belongs to (its
//! `section_index`), and what is moved, colored or revealed is found by it (`super::text_effects`).
//! So the element's `Text` says the shown words while what was written is kept beside it
//! ([`MarkupShown`]), as a localized text keeps what it was written as (`super::localized`), and
//! what reads an element's words reads them through [`written`].
//!
//! # Tags
//!
//! `<b>`, `<i>`, `<u>` and `<s>` bold, slant, underline and strike through; `<size=24>` sets the
//! size in pixels and `<size=150%>` against the element's; `<color=#ff6040>` takes any CSS color.
//! `<wave>`, `<shake>`, `<rainbow>`, `<fade>`, `<bounce>`, `<pop>` and `<spin>` move, size, turn or
//! color what they hold, each with `speed=` and `strength=` where it is not as the element's effect
//! says. `<outline=#101018>` draws an outline around what it holds and `<glow=#ffc040>` a glow, each
//! with `width=` in pixels where it is not its own (`super::text_outline`). `<pause=0.4>` holds the
//! typewriter that long before what follows. Each is closed by its
//! name, `</wave>`, but `<pause>`, and nests; one left open lasts to the end. What is no tag the
//! engine reads, `a < b`, `<3`, or a closing tag nothing opened, is shown as written.
//!
//! A text field never reads tags, and neither does an element whose sheets say
//! `-abyss-text-markup: plain`, as for what players type: a name written `<size=500>` stays a name.

use bevy_color::Color;
use bevy_ecs::change_detection::Tick;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemChangeTick;
use bevy_text::{
    FontSize, FontStyle, FontWeight, Strikethrough, TextColor, TextFont, TextSpan, Underline,
};
use bevy_ui::widget::Text;

use super::text_effects::{TextEffectKind, TextMarkup, UiText};
use super::text_outline::{TAG_GLOW, TAG_OUTLINE, TextBand};
use crate::engine::EngineOwned;

/// How a span moves: its effect, and its speed and strength where a tag gave them.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct SpanEffect {
    /// What moves the span.
    pub kind: TextEffectKind,
    /// How fast, 1 as the effect is; none for the element's.
    pub speed: Option<f32>,
    /// How far, in the interface's pixels or as the effect measures it; none for the effect's own.
    pub strength: Option<f32>,
}

/// A span's size: in pixels, or a multiple of the element's.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum SpanSize {
    /// So many of the interface's pixels, `<size=24>`.
    Pixels(f32),
    /// So many times the element's, `<size=150%>`.
    Scale(f32),
}

/// How a run of the text is formatted and moved, as its tags say.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct SpanStyle {
    /// Bold, `<b>`.
    pub bold: bool,
    /// Slanted, `<i>`.
    pub italic: bool,
    /// Underlined, `<u>`.
    pub underline: bool,
    /// Struck through, `<s>`.
    pub strikethrough: bool,
    /// Its size where a tag gives one, `<size=24>`.
    pub size: Option<SpanSize>,
    /// Its color where a tag gives one, `<color=#ff6040>`.
    pub color: Option<Color>,
    /// What moves it where a tag says, `<wave>`.
    pub effect: Option<SpanEffect>,
    /// Its outline where a tag gives one, `<outline=#101018>`.
    pub outline: Option<TextBand>,
    /// Its glow where a tag gives one, `<glow=#ffc040>`.
    pub glow: Option<TextBand>,
}

/// A run of the text between tags: its words, how they look, and how long the typewriter waits
/// before them, in seconds.
#[derive(Clone, Debug, PartialEq)]
pub struct Segment {
    /// Its words, as shown.
    pub text: String,
    /// How they look.
    pub style: SpanStyle,
    /// How long the typewriter waits before them, in seconds.
    pub pause: f32,
}

/// A tag the engine reads.
#[derive(Clone, Debug, PartialEq)]
enum Tag {
    /// Opens a run formatted as `change` says, closed by `name`.
    Open(&'static str, Change),
    /// Closes the last run `name` opened.
    Close(&'static str),
    /// Holds the typewriter.
    Pause(f32),
}

/// What an opening tag changes.
#[derive(Clone, Debug, PartialEq)]
enum Change {
    Bold,
    Italic,
    Underline,
    Strikethrough,
    Size(SpanSize),
    Color(Color),
    Effect(SpanEffect),
    Outline(TextBand),
    Glow(TextBand),
}

/// The names of the tags that open a run, as written; `pause` stands alone.
const NAMES: [&str; 15] = [
    "b", "i", "u", "s", "size", "color", "outline", "glow", "wave", "shake", "rainbow", "fade",
    "bounce", "pop", "spin",
];

/// The runs `source` is made of, where it holds a tag the engine reads; none for plain text, shown
/// as it is.
pub fn parse(source: &str) -> Option<Vec<Segment>> {
    if !source.contains('<') {
        return None;
    }
    let mut segments = Vec::new();
    let mut open: Vec<(&'static str, SpanStyle)> = Vec::new();
    let mut style = SpanStyle::default();
    let mut text = String::new();
    let mut pause = 0.0f32;
    let mut read_any = false;
    let mut rest = source;
    while let Some(at) = rest.find('<') {
        text.push_str(&rest[..at]);
        let from = &rest[at..];
        let read = from.find('>').and_then(|end| tag(&from[1..end]).map(|tag| (tag, end)));
        let Some((tag, end)) = read else {
            text.push('<');
            rest = &from[1..];
            continue;
        };
        match tag {
            Tag::Close(name) if !open.iter().any(|(opened, _)| *opened == name) => {
                // Closes nothing: shown as written.
                text.push_str(&from[..=end]);
            }
            tag => {
                read_any = true;
                flush(&mut segments, &mut text, &style, &mut pause);
                match tag {
                    Tag::Open(name, change) => {
                        open.push((name, style.clone()));
                        apply(&mut style, change);
                    }
                    Tag::Close(name) => {
                        while let Some((opened, before)) = open.pop() {
                            style = before;
                            if opened == name {
                                break;
                            }
                        }
                    }
                    Tag::Pause(seconds) => pause += seconds,
                }
            }
        }
        rest = &from[end + 1..];
    }
    text.push_str(rest);
    flush(&mut segments, &mut text, &style, &mut pause);
    read_any.then_some(segments)
}

/// Ends the run so far, where it has words: a pause before none is kept for the next.
fn flush(segments: &mut Vec<Segment>, text: &mut String, style: &SpanStyle, pause: &mut f32) {
    if text.is_empty() {
        return;
    }
    segments.push(Segment { text: std::mem::take(text), style: style.clone(), pause: *pause });
    *pause = 0.0;
}

fn apply(style: &mut SpanStyle, change: Change) {
    match change {
        Change::Bold => style.bold = true,
        Change::Italic => style.italic = true,
        Change::Underline => style.underline = true,
        Change::Strikethrough => style.strikethrough = true,
        Change::Size(size) => style.size = Some(size),
        Change::Color(color) => style.color = Some(color),
        Change::Effect(effect) => style.effect = Some(effect),
        Change::Outline(band) => style.outline = Some(band),
        Change::Glow(band) => style.glow = Some(band),
    }
}

/// The tag `inside` the angle brackets says, where it is one the engine reads: a name, `=` and a
/// value, and `key=value` pairs, separated by spaces; a value may be quoted.
fn tag(inside: &str) -> Option<Tag> {
    let inside = inside.trim();
    if let Some(name) = inside.strip_prefix('/') {
        let name = name.trim();
        return NAMES.iter().find(|known| known.eq_ignore_ascii_case(name)).map(|n| Tag::Close(n));
    }
    let mut words = inside.split_whitespace();
    let first = words.next()?;
    let (name, value) = match first.split_once('=') {
        Some((name, value)) => (name, Some(unquoted(value))),
        None => (first, None),
    };
    let pairs: Vec<(&str, &str)> = words
        .map(|word| word.split_once('=').map(|(key, value)| (key, unquoted(value))))
        .collect::<Option<_>>()?;
    let lower = name.to_ascii_lowercase();
    if lower == "pause" {
        let seconds = seconds(value?)?;
        return pairs.is_empty().then_some(Tag::Pause(seconds));
    }
    let known: &'static str = NAMES.iter().find(|known| **known == lower)?;
    let change = match known {
        "b" | "i" | "u" | "s" if value.is_some() || !pairs.is_empty() => return None,
        "b" => Change::Bold,
        "i" => Change::Italic,
        "u" => Change::Underline,
        "s" => Change::Strikethrough,
        "size" if !pairs.is_empty() => return None,
        "size" => Change::Size(size(value?)?),
        "color" if !pairs.is_empty() => return None,
        "color" => Change::Color(color(value?)?),
        "outline" => Change::Outline(band(TAG_OUTLINE, value, &pairs)?),
        "glow" => Change::Glow(band(TAG_GLOW, value, &pairs)?),
        effect => {
            if value.is_some() {
                return None;
            }
            let kind = TextEffectKind::named(effect)?;
            let mut read = SpanEffect { kind, speed: None, strength: None };
            for (key, value) in pairs {
                let number = number(value)?;
                match key.to_ascii_lowercase().as_str() {
                    "speed" => read.speed = Some(number),
                    "strength" => read.strength = Some(number),
                    _ => return None,
                }
            }
            Change::Effect(read)
        }
    };
    Some(Tag::Open(known, change))
}

/// An outline's or a glow's tag read over `default`: its color as its value, `<outline=#101018>`,
/// and its width in pixels as `width=`.
fn band(default: TextBand, value: Option<&str>, pairs: &[(&str, &str)]) -> Option<TextBand> {
    let mut read = default;
    if let Some(value) = value {
        read.color = color(value)?;
    }
    for (key, value) in pairs {
        if !key.eq_ignore_ascii_case("width") {
            return None;
        }
        read.width = number(value)?;
    }
    Some(read)
}

/// A value without the quotes it may be written in.
fn unquoted(value: &str) -> &str {
    value.trim_matches(|c| c == '"' || c == '\'')
}

/// A number, not below 0, with `px` after it or none.
fn number(value: &str) -> Option<f32> {
    let digits = value.strip_suffix("px").unwrap_or(value);
    digits.parse::<f32>().ok().filter(|number| number.is_finite() && *number >= 0.0)
}

/// Seconds, `0.4` or `0.4s` or `400ms`.
fn seconds(value: &str) -> Option<f32> {
    let read = if let Some(milli) = value.strip_suffix("ms") {
        milli.parse::<f32>().ok()? / 1000.0
    } else {
        value.strip_suffix('s').unwrap_or(value).parse::<f32>().ok()?
    };
    (read.is_finite() && read >= 0.0).then_some(read)
}

/// A size: `24` or `24px` in pixels, `150%` of the element's.
fn size(value: &str) -> Option<SpanSize> {
    match value.strip_suffix('%') {
        Some(percent) => {
            let scale = percent.parse::<f32>().ok()? / 100.0;
            (scale.is_finite() && scale > 0.0).then_some(SpanSize::Scale(scale))
        }
        None => number(value).filter(|pixels| *pixels > 0.0).map(SpanSize::Pixels),
    }
}

/// A CSS color: `#ff6040`, `red`, `rgb(255 96 64)`, as a sheet writes one.
fn color(value: &str) -> Option<Color> {
    let mut input = bevy_flair::parser::cssparser::ParserInput::new(value);
    let mut parser = bevy_flair::parser::cssparser::Parser::new(&mut input);
    let read = bevy_flair::parser::parse_color(&mut parser).ok()?;
    parser.expect_exhausted().ok()?;
    Some(read)
}

/// How a span the engine made for a run looks beyond its font and color: its effect, its outline
/// and glow, and the pause before it.
#[derive(Component, Clone, Copy, Debug, Default, PartialEq)]
pub struct SpanLook {
    /// What moves the span where its tags say.
    pub effect: Option<SpanEffect>,
    /// Its outline where its tags give one.
    pub outline: Option<TextBand>,
    /// Its glow where its tags give one.
    pub glow: Option<TextBand>,
    /// How long the typewriter waits before it, in seconds.
    pub pause: f32,
}

/// What an element whose text holds tags shows: what was written, its spans and the runs they show,
/// and when the engine last wrote its `Text`, so a text written over it since is told from the
/// engine's own. Made again from what was written, so a snapshot of the world leaves it alone.
#[derive(Component, Clone, Debug)]
#[component(clone_behavior = Ignore)]
pub(crate) struct MarkupShown {
    pub(crate) source: String,
    pub(crate) spans: Vec<Entity>,
    pub(crate) segments: Vec<Segment>,
    pub(crate) written_at: Tick,
}

/// What an element's `text`, last changed at `changed`, was written as: what `shown` keeps where the
/// engine wrote it last, and the text itself where something has written over it since.
pub(crate) fn written_as<'a>(
    shown: Option<&'a MarkupShown>,
    text: &'a str,
    changed: Tick,
) -> &'a str {
    match shown {
        Some(shown) if changed == shown.written_at => &shown.source,
        _ => text,
    }
}

/// What an element's text was written as: tags and all where it holds some, as a file keeps it and
/// code reads it.
pub(crate) fn written(world: &World, entity: Entity) -> Option<String> {
    let found = world.get_entity(entity).ok()?;
    let text = found.get_ref::<Text>()?;
    Some(written_as(found.get::<MarkupShown>(), &text.0, text.last_changed()).to_owned())
}

/// Shows each element's text with its tags read: as it is written, as its sheets turn tags on or
/// off, and as its font or color changes, which its spans follow.
#[allow(clippy::type_complexity, reason = "one query, of what a text is shown from")]
pub(crate) fn show(
    mut commands: Commands,
    ticks: SystemChangeTick,
    mut texts: Query<
        (
            Entity,
            &mut Text,
            Ref<TextFont>,
            Ref<TextColor>,
            Option<Ref<UiText>>,
            Option<&mut MarkupShown>,
            Has<bevy_text::EditableText>,
        ),
        With<bevy_ui::Node>,
    >,
    mut spans: Query<(&mut TextSpan, &mut TextFont, &mut TextColor, &mut SpanLook), Without<Text>>,
) {
    for (entity, mut text, font, color, ui, shown, editable) in &mut texts {
        // Whether the element's text is still what the engine showed of what was written.
        let ours = shown.as_ref().is_some_and(|shown| text.last_changed() == shown.written_at);
        let markup_on = !editable && ui.as_ref().is_none_or(|ui| reads_tags(ui.markup));
        let markup_changed = ui.as_ref().is_some_and(Ref::is_changed);
        let restyled = font.is_changed() || color.is_changed();
        if !(text.is_changed() && !ours) && !markup_changed && !restyled {
            continue;
        }
        let source = match &shown {
            Some(shown) if ours => shown.source.clone(),
            _ => text.0.clone(),
        };
        let segments = if markup_on { parse(&source) } else { None };
        let Some(segments) = segments else {
            if let Some(shown) = shown {
                for span in &shown.spans {
                    commands.entity(*span).despawn();
                }
                // Tags turned off: the text shows what was written, as written.
                if ours && text.0 != shown.source {
                    text.0.clone_from(&shown.source);
                }
                commands.entity(entity).remove::<MarkupShown>();
            }
            continue;
        };

        // The words before the first run with a tag of its own are the element's; then a span for
        // each run after.
        let (first, rest) = match segments.first() {
            Some(lead) if lead.style == SpanStyle::default() && lead.pause == 0.0 => {
                (lead.text.clone(), &segments[1..])
            }
            _ => (String::new(), &segments[..]),
        };
        if text.0 != first {
            text.0.clone_from(&first);
        }
        let written_at = if text.is_changed() { ticks.this_run() } else { text.last_changed() };

        let mut kept = shown.as_ref().map(|shown| shown.spans.clone()).unwrap_or_default();
        if kept.len() != rest.len() {
            for span in kept.drain(..) {
                commands.entity(span).despawn();
            }
        }
        let mut made = Vec::with_capacity(rest.len());
        for (index, segment) in rest.iter().enumerate() {
            let span_font = font_of(&font, &segment.style);
            let span_color = TextColor(segment.style.color.unwrap_or(color.0));
            let look = SpanLook {
                effect: segment.style.effect,
                outline: segment.style.outline,
                glow: segment.style.glow,
                pause: segment.pause,
            };
            match kept.get(index).and_then(|span| spans.get_mut(*span).ok().map(|got| (*span, got)))
            {
                Some((
                    span,
                    (mut words, mut written_font, mut written_color, mut written_look),
                )) => {
                    if words.0 != segment.text {
                        words.0.clone_from(&segment.text);
                    }
                    if *written_font != span_font {
                        *written_font = span_font;
                    }
                    if *written_color != span_color {
                        *written_color = span_color;
                    }
                    if *written_look != look {
                        *written_look = look;
                    }
                    let mut lines = commands.entity(span);
                    decorate(&mut lines, &segment.style);
                    made.push(span);
                }
                None => {
                    let mut spawned = commands.spawn((
                        TextSpan::new(segment.text.clone()),
                        span_font,
                        span_color,
                        look,
                        EngineOwned,
                        ChildOf(entity),
                    ));
                    decorate(&mut spawned, &segment.style);
                    made.push(spawned.id());
                }
            }
        }
        let record = MarkupShown { source, spans: made, segments: segments.clone(), written_at };
        match shown {
            Some(mut shown) => *shown = record,
            None => {
                commands.entity(entity).insert(record);
            }
        }
    }
}

/// Whether an element whose sheets say `markup` reads the tags in its text.
fn reads_tags(markup: TextMarkup) -> bool {
    markup == TextMarkup::Tags
}

/// A span's font: the element's, bolder, slanted or sized as its tags say.
fn font_of(element: &TextFont, style: &SpanStyle) -> TextFont {
    let mut font = element.clone();
    if style.bold {
        font.weight = FontWeight::BOLD;
    }
    if style.italic {
        font.style = FontStyle::Italic;
    }
    match style.size {
        Some(SpanSize::Pixels(pixels)) => font.font_size = FontSize::Px(pixels),
        Some(SpanSize::Scale(scale)) => {
            font.font_size = match font.font_size {
                FontSize::Px(size) => FontSize::Px(size * scale),
                FontSize::Vw(size) => FontSize::Vw(size * scale),
                FontSize::Vh(size) => FontSize::Vh(size * scale),
                FontSize::VMin(size) => FontSize::VMin(size * scale),
                FontSize::VMax(size) => FontSize::VMax(size * scale),
                FontSize::Rem(size) => FontSize::Rem(size * scale),
            }
        }
        None => {}
    }
    font
}

/// Gives a span the lines its tags ask for, and takes away those they no longer do.
fn decorate(span: &mut EntityCommands, style: &SpanStyle) {
    if style.underline {
        span.insert(Underline);
    } else {
        span.remove::<Underline>();
    }
    if style.strikethrough {
        span.insert(Strikethrough);
    } else {
        span.remove::<Strikethrough>();
    }
}

#[cfg(test)]
mod tests;
