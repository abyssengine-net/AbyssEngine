use bevy_ui::Node;

use super::*;
use crate::ui::document::{set_text, text_of};
use crate::ui::text_effects::{TextEffectKind, TextMarkup, UiText};
use crate::world::{AbyssWorld, WorldSetup};

fn plain(text: &str) -> Segment {
    Segment { text: text.into(), style: SpanStyle::default(), pause: 0.0 }
}

fn styled(text: &str, style: SpanStyle) -> Segment {
    Segment { text: text.into(), style, pause: 0.0 }
}

#[test]
fn text_with_no_tag_the_engine_reads_is_plain() {
    assert_eq!(parse("Hello"), None);
    assert_eq!(parse("a < b and c > d"), None);
    assert_eq!(parse("I <3 you"), None);
    assert_eq!(parse("<nonsense>words</nonsense>"), None);
    // A closing tag nothing opened is shown as written.
    assert_eq!(parse("left </b> over"), None);
}

#[test]
fn tags_format_the_runs_they_hold() {
    let bold = SpanStyle { bold: true, ..SpanStyle::default() };
    assert_eq!(
        parse("Press <b>Space</b> now").unwrap(),
        [plain("Press "), styled("Space", bold.clone()), plain(" now")]
    );
    // Nested: the inner run is both; a tag left open lasts to the end; names are read in any case.
    let both = SpanStyle { bold: true, italic: true, ..SpanStyle::default() };
    let italic = SpanStyle { italic: true, ..SpanStyle::default() };
    assert_eq!(
        parse("<B>a<i>b</i></B><I>c").unwrap(),
        [styled("a", bold.clone()), styled("b", both), styled("c", italic)]
    );
    // Closing an outer tag closes what it holds too.
    assert_eq!(
        parse("<b><u>a</b>b").unwrap(),
        [
            styled("a", SpanStyle { bold: true, underline: true, ..SpanStyle::default() }),
            plain("b")
        ]
    );
}

#[test]
fn a_tag_s_value_is_read_as_a_sheet_reads_one() {
    let read =
        parse("<size=24>a</size><size=150%>b</size><color=#ff6040>c</color><color=\"red\">d")
            .unwrap();
    assert_eq!(read[0].style.size, Some(SpanSize::Pixels(24.0)));
    assert_eq!(read[1].style.size, Some(SpanSize::Scale(1.5)));
    assert_eq!(read[2].style.color, Some(Color::srgb_u8(0xff, 0x60, 0x40)));
    assert_eq!(read[3].style.color, Some(Color::srgb(1.0, 0.0, 0.0)));
    // A value of the wrong kind is no tag.
    assert_eq!(parse("<size=big>a</size>"), None);
    assert_eq!(parse("<color=#nothex>a</color>"), None);
    assert_eq!(parse("<b=1>a</b>"), None);
}

#[test]
fn an_effect_tag_moves_its_run_at_its_own_speed_and_strength() {
    let read = parse("<wave>a</wave><shake speed=2 strength=3px>b</shake>").unwrap();
    assert_eq!(
        read[0].style.effect,
        Some(SpanEffect { kind: TextEffectKind::Wave, speed: None, strength: None })
    );
    assert_eq!(
        read[1].style.effect,
        Some(SpanEffect { kind: TextEffectKind::Shake, speed: Some(2.0), strength: Some(3.0) })
    );
    assert_eq!(parse("<wave loud=2>a</wave>"), None);
    assert_eq!(parse("<wave speed=-1>a</wave>"), None);
}

#[test]
fn a_pause_holds_the_typewriter_before_the_run_after_it() {
    let read = parse("Wait<pause=0.5>... <pause=200ms><pause=0.3s>now").unwrap();
    assert_eq!(read.iter().map(|segment| segment.pause).collect::<Vec<_>>(), [0.0, 0.5, 0.5]);
    assert_eq!(
        read.iter().map(|segment| segment.text.as_str()).collect::<Vec<_>>(),
        ["Wait", "... ", "now"]
    );
    assert_eq!(parse("<pause>a"), None);
}

/// Bytes changed anywhere in a tagged text read as tags or as words, never a panic.
#[test]
fn any_text_is_read_without_a_panic() {
    let text =
        "<b>Bo<i>ld</i></b> <wave speed=2>wa</wave><color=#ff0>c</color><pause=1><size=50%>s";
    for at in 0..text.len() {
        for cut in [&text[..at], &text[at..]] {
            if cut.is_char_boundary(0) {
                let _ = parse(cut);
            }
        }
    }
    let _ = parse("<<<>>><</><=><b=><size=><color=><pause=>");
}

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn spans_of(world: &AbyssWorld, element: Entity) -> Vec<(String, bool, Option<TextEffectKind>)> {
    let bevy = world.bevy_world();
    let Some(shown) = bevy.get::<MarkupShown>(element) else {
        return Vec::new();
    };
    shown
        .spans
        .iter()
        .map(|span| {
            let words = bevy.get::<TextSpan>(*span).unwrap().0.clone();
            let bold = bevy.get::<TextFont>(*span).unwrap().weight == FontWeight::BOLD;
            let effect = bevy.get::<SpanLook>(*span).unwrap().effect.map(|effect| effect.kind);
            (words, bold, effect)
        })
        .collect()
}

/// What a file keeps of an element's text.
fn kept(world: &mut AbyssWorld, element: Entity) -> String {
    let (id, ..) = world.component_lookup("Text").unwrap();
    let read = world.read_choices(element.to_bits(), id).unwrap();
    let json = read.iter().find(|(path, _)| path == "0").map(|(_, json)| json.clone()).unwrap();
    serde_json::from_str(&json).unwrap()
}

/// A text with tags shows its words before the first in its own text and the rest in spans of the
/// engine's, formatted and moved as its tags say; code and a file read it as written.
#[test]
fn tags_are_shown_as_spans_and_read_back_as_written() {
    let mut world = world();
    let written = "Hello <b>bold</b> <wave>world</wave>";
    let element = world.bevy_world_mut().spawn((Node::default(), Text::new(written))).id();
    world.update_bevy().unwrap();

    let bevy = world.bevy_world();
    assert_eq!(bevy.get::<Text>(element).unwrap().0, "Hello ");
    assert_eq!(
        spans_of(&world, element),
        [
            ("bold".into(), true, None),
            (" ".into(), false, None),
            ("world".into(), false, Some(TextEffectKind::Wave)),
        ]
    );
    assert_eq!(text_of(world.bevy_world(), element).unwrap().as_deref(), Some(written));
    assert_eq!(kept(&mut world, element), written);

    // The same words given again change nothing: the element's text is not written.
    let before = world.bevy_world().entity(element).get_ref::<Text>().unwrap().last_changed();
    set_text(world.bevy_world_mut(), element, written).unwrap();
    world.update_bevy().unwrap();
    let after = world.bevy_world().entity(element).get_ref::<Text>().unwrap().last_changed();
    assert_eq!(before, after);

    // Other words are shown as theirs, though they are the words it showed before its first tag.
    set_text(world.bevy_world_mut(), element, "Hello ").unwrap();
    world.update_bevy().unwrap();
    assert!(world.bevy_world().get::<MarkupShown>(element).is_none());
    assert_eq!(world.bevy_world().get::<Text>(element).unwrap().0, "Hello ");
    assert_eq!(kept(&mut world, element), "Hello ");
}

/// An element whose sheets say its text is plain shows its tags as written, as a text field does;
/// told again to read them, it does.
#[test]
fn a_plain_text_shows_its_tags_as_written() {
    let mut world = world();
    let written = "Name: <size=500>Bob";
    let element = world.bevy_world_mut().spawn((Node::default(), Text::new(written))).id();
    world.update_bevy().unwrap();
    assert_eq!(world.bevy_world().get::<Text>(element).unwrap().0, "Name: ");

    world
        .bevy_world_mut()
        .entity_mut(element)
        .insert(UiText { markup: TextMarkup::Plain, ..UiText::default() });
    world.update_bevy().unwrap();
    assert_eq!(world.bevy_world().get::<Text>(element).unwrap().0, written);
    assert!(spans_of(&world, element).is_empty());
    assert_eq!(kept(&mut world, element), written);

    world.bevy_world_mut().get_mut::<UiText>(element).unwrap().markup = TextMarkup::Tags;
    world.update_bevy().unwrap();
    assert_eq!(world.bevy_world().get::<Text>(element).unwrap().0, "Name: ");
    assert_eq!(spans_of(&world, element).len(), 1);
}

/// A span follows its element's font and color as its sheets change them, keeping what its tags
/// change.
#[test]
fn a_span_follows_its_element_s_font_and_color() {
    let mut world = world();
    let element = world
        .bevy_world_mut()
        .spawn((Node::default(), Text::new("a <b>b</b> <color=#00ff00>c</color>")))
        .id();
    world.update_bevy().unwrap();
    {
        let bevy = world.bevy_world_mut();
        bevy.get_mut::<TextFont>(element).unwrap().font_size = FontSize::Px(40.0);
        bevy.get_mut::<TextColor>(element).unwrap().0 = Color::srgb(0.0, 0.0, 1.0);
    }
    world.update_bevy().unwrap();
    let bevy = world.bevy_world();
    let spans = bevy.get::<MarkupShown>(element).unwrap().spans.clone();
    let font = |span: Entity| bevy.get::<TextFont>(span).unwrap();
    let color = |span: Entity| bevy.get::<TextColor>(span).unwrap().0;
    assert_eq!(font(spans[0]).font_size, FontSize::Px(40.0));
    assert_eq!(font(spans[0]).weight, FontWeight::BOLD);
    assert_eq!(color(spans[0]), Color::srgb(0.0, 0.0, 1.0));
    assert_eq!(color(spans[2]), Color::srgb_u8(0, 0xff, 0));
}
