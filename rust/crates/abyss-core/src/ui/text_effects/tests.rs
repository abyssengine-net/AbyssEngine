use bevy_camera::{Camera, Camera2d, RenderTargetInfo};
use bevy_math::UVec2;
use bevy_ui::Node;

use super::*;
use crate::world::{AbyssWorld, WorldSetup};

#[test]
fn right_to_left_scripts_are_told_by_their_first_letter_with_a_direction() {
    assert!(reads_backwards("שלום"));
    assert!(reads_backwards("مرحبا بالعالم"));
    assert!(reads_backwards("12 — مرحبا"));
    assert!(!reads_backwards("Hello"));
    assert!(!reads_backwards("Привет"));
    assert!(!reads_backwards("42"));
    assert!(!reads_backwards(""));
}

fn moved(kind: TextEffectKind, strength: f32, at: usize, time: f32, scale: f32) -> GlyphLook {
    let mut look = laid(Vec2::ZERO);
    effect_on(&mut look, Moving { kind, speed: 1.0, strength }, at, time, scale);
    look
}

/// Each effect keeps to its strength, in the interface's pixels times the screen's scale, and
/// leaves alone what it does not change.
#[test]
fn each_effect_keeps_to_its_strength() {
    for step in 0..200 {
        let time = step as f32 * 0.037;
        for at in 0..6 {
            let wave = moved(TextEffectKind::Wave, 0.0, at, time, 2.0);
            assert!(wave.offset.y.abs() <= 4.0 * 2.0 + 1e-4 && wave.offset.x == 0.0);
            assert_eq!((wave.color, wave.alpha, wave.scale, wave.turn), (None, 1.0, 1.0, 0.0));

            let shake = moved(TextEffectKind::Shake, 3.0, at, time, 1.0);
            assert!(shake.offset.x.abs() <= 3.0 + 1e-4 && shake.offset.y.abs() <= 3.0 + 1e-4);

            let bounce = moved(TextEffectKind::Bounce, 0.0, at, time, 1.0);
            assert!(bounce.offset.y <= 0.0 && bounce.offset.y >= -8.0 - 1e-4);

            let fade = moved(TextEffectKind::Fade, 0.0, at, time, 1.0);
            assert!(fade.alpha >= 0.35 - 1e-4 && fade.alpha <= 1.0 && fade.offset == Vec2::ZERO);

            let rainbow = moved(TextEffectKind::Rainbow, 0.0, at, time, 1.0);
            assert!(rainbow.color.is_some() && rainbow.offset == Vec2::ZERO);

            let pop = moved(TextEffectKind::Pop, 0.0, at, time, 2.0);
            assert!(pop.scale >= 1.0 && pop.scale <= 1.35 + 1e-4 && pop.offset == Vec2::ZERO);

            let spin = moved(TextEffectKind::Spin, 2.0, at, time, 1.0);
            assert!(spin.turn >= 0.0 && spin.turn <= 2.0 * std::f32::consts::TAU + 1e-4);
            assert_eq!((spin.scale, spin.slant, spin.offset), (1.0, 0.0, Vec2::ZERO));
        }
    }
    // Letters along a run are not all in the same place at once, nor all of a size.
    let popped: Vec<f32> =
        (0..6).map(|at| moved(TextEffectKind::Pop, 0.0, at, 0.1, 1.0).scale).collect();
    assert!(popped.windows(2).any(|pair| (pair[0] - pair[1]).abs() > 0.01));
    let wave: Vec<f32> =
        (0..4).map(|at| moved(TextEffectKind::Wave, 0.0, at, 1.0, 1.0).offset.y).collect();
    assert!(wave.windows(2).any(|pair| (pair[0] - pair[1]).abs() > 0.1));
}

/// A world with a camera 800 by 600, its interface laid out, and a text element in it.
fn stage(text: &str, ui: Option<UiText>) -> (AbyssWorld, Entity) {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = world.bevy_world_mut();
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));
    let mut element = bevy.spawn((Node::default(), Text::new(text)));
    if let Some(ui) = ui {
        element.insert(ui);
    }
    let element = element.id();
    for _ in 0..3 {
        world.update_bevy().unwrap();
    }
    (world, element)
}

fn looks(world: &AbyssWorld, element: Entity) -> Option<Vec<GlyphLook>> {
    world.bevy_world().get::<GlyphLooks>(element).map(|looks| looks.letters.clone())
}

/// A text with no effect and no typewriter is drawn as laid out, with nothing worked out for it.
#[test]
fn a_still_text_is_drawn_as_laid_out() {
    let (world, element) = stage("Still", None);
    assert!(!world.bevy_world().get::<TextLayoutInfo>(element).unwrap().glyphs.is_empty());
    assert!(looks(&world, element).is_none());
}

/// A run's effect moves its letters and no others, frame after frame.
#[test]
fn a_run_s_effect_moves_its_letters_alone() {
    let (mut world, element) = stage("ab <shake strength=4>cd</shake>", None);
    let laid = world.bevy_world().get::<TextLayoutInfo>(element).unwrap().glyphs.clone();
    let mut shaken = false;
    for _ in 0..10 {
        world.update_bevy().unwrap();
        let looks = looks(&world, element).expect("its letters worked out");
        assert_eq!(looks.len(), laid.len());
        for (look, glyph) in looks.iter().zip(&laid) {
            if glyph.section_index == 0 {
                assert_eq!(look.offset, Vec2::ZERO, "a letter before the run moved");
            } else {
                shaken |= look.offset != Vec2::ZERO;
                assert!(look.offset.x.abs() <= 4.0 + 1e-3);
            }
        }
    }
    assert!(shaken, "the run never moved");
}

/// The typewriter starts with its text hidden, reveals it, and says so once, as soon as it is told
/// to show it all.
#[test]
fn the_typewriter_reveals_its_text_and_says_so_once() {
    let ui = UiText { reveal: 2.0, ..UiText::default() };
    let (mut world, element) = stage("Hello there", Some(ui));
    let hidden = looks(&world, element).expect("its letters worked out");
    assert!(hidden.iter().skip(1).all(|look| look.alpha == 0.0), "letters shown at once");
    assert!(!revealed(world.bevy_world(), element));

    reveal_all(world.bevy_world_mut(), element);
    world.update_bevy().unwrap();
    assert!(revealed(world.bevy_world(), element));
    let said = |world: &mut AbyssWorld| {
        let mut events = world.bevy_world_mut().resource_mut::<crate::ui::UiEvents>();
        events
            .take()
            .iter()
            .filter(|event| {
                event.entity == element.to_bits()
                    && event.kind == crate::ui::ui_event_kind::REVEALED
            })
            .count()
    };
    assert_eq!(said(&mut world), 1);
    world.update_bevy().unwrap();
    assert_eq!(said(&mut world), 0);
    // Revealed and still, it is drawn as laid out again.
    assert!(looks(&world, element).is_none());

    // New words start it again.
    crate::ui::document::set_text(world.bevy_world_mut(), element, "Again").unwrap();
    world.update_bevy().unwrap();
    assert!(!revealed(world.bevy_world(), element));
}

/// A run asked to slant in a font with no slanted face, as the engine's own font, leans: its
/// letters' tops right of their feet by a fourteen degree lean, as parley says, and the letters
/// before it stay upright. Still, it is worked out once, not every frame.
#[test]
fn a_slanted_run_in_an_upright_font_leans() {
    let (mut world, element) = stage("ab <i>cd</i>", None);
    let laid = world.bevy_world().get::<TextLayoutInfo>(element).unwrap().glyphs.clone();
    let looks_now = looks(&world, element).expect("its letters worked out");
    let lean = 14f32.to_radians().tan();
    for (look, glyph) in looks_now.iter().zip(&laid) {
        if glyph.section_index == 0 {
            assert_eq!((look.slant, look.offset), (0.0, Vec2::ZERO), "an upright letter leaned");
        } else {
            assert!((look.slant - lean).abs() < 1e-4, "a slanted letter leaned {}", look.slant);
            // Its middle is above its line, so it moves right to keep its feet there.
            assert!(look.offset.x > 0.0 && look.offset.y == 0.0);
        }
    }
    assert!(world.bevy_world().get::<GlyphLooks>(element).unwrap().still);

    let drawn = |world: &AbyssWorld| {
        world.bevy_world().entity(element).get_ref::<ComputedNode>().unwrap().last_changed()
    };
    let before = drawn(&world);
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();
    assert_eq!(drawn(&world), before, "a still leaning text was drawn again");

    // Upright again, it is drawn as laid out.
    crate::ui::document::set_text(world.bevy_world_mut(), element, "ab cd").unwrap();
    world.update_bevy().unwrap();
    assert!(looks(&world, element).is_none());
}
