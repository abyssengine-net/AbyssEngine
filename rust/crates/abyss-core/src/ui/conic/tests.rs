//! A conic gradient's angles as a sheet writes them.

use bevy_color::Color;
use bevy_ecs::prelude::*;
use bevy_flair::parser::cssparser::ParserInput;
use bevy_reflect::FromReflect;
use bevy_ui::{AngularColorStop, InterpolationColorSpace, Node, UiPosition};

use super::*;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

/// What `read` reads of `text`, as a `T`.
fn read<T: FromReflect>(text: &str, read: fn(&mut Parser) -> Result<PropertyValue, CssError>) -> T {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    match read(&mut parser) {
        Ok(PropertyValue::Value(value)) => {
            value.downcast_value::<T>().unwrap_or_else(|_| panic!("{text} read as another type"))
        }
        other => panic!("{text} read as {other:?}"),
    }
}

/// The gradients a `-bevy-background-gradient` of `text` is.
fn background_gradients(text: &str) -> Vec<Gradient> {
    read::<BackgroundGradient>(text, background_gradient).0
}

/// The one conic gradient of `gradients`.
fn conic(gradients: &[Gradient]) -> &ConicGradient {
    match gradients {
        [Gradient::Conic(conic)] => conic,
        _ => panic!("not one conic gradient: {gradients:?}"),
    }
}

/// Each stop's angle in degrees, to a hundredth.
fn degrees(stops: &[AngularColorStop]) -> Vec<Option<f32>> {
    stops
        .iter()
        .map(|stop| stop.angle.map(|angle| (angle.to_degrees() * 100.0).round() / 100.0))
        .collect()
}

/// An angle in degrees, to a hundredth.
fn rounded(radians: f32) -> f32 {
    (radians.to_degrees() * 100.0).round() / 100.0
}

/// flair alone reads a stop past half a turn, and a whole turn, as written, since bevy_flair 0.9:
/// the engine's reading of them again, made for 0.8, which read them as less, can go.
#[test]
fn flair_alone_reads_past_half_a_turn_as_written() {
    let flair =
        <ReflectParseCss as bevy_reflect::CreateTypeData<BackgroundGradient>>::create_type_data(())
            .0;
    let gradients =
        read::<BackgroundGradient>("conic-gradient(red 0deg 270deg, blue 270deg 360deg)", flair).0;
    assert_eq!(
        degrees(&conic(&gradients).stops),
        [Some(0.0), Some(270.0), Some(270.0), Some(360.0)]
    );
}

/// Each angle a conic gradient writes is as big as it is written: past half a turn, a whole one,
/// in each unit and in `calc()`, its `from` too; where it is drawn and what it mixes in are as flair
/// reads them, and its stop at 0 is there where its first is elsewhere.
#[test]
fn a_conic_gradients_angles_are_as_written() {
    let gradients = background_gradients("conic-gradient(red 0deg 270deg, blue 270deg 360deg)");
    let ring = conic(&gradients);
    assert_eq!(degrees(&ring.stops), [Some(0.0), Some(270.0), Some(270.0), Some(360.0)]);
    assert_eq!(rounded(ring.start), 0.0);

    let gradients = background_gradients(
        "conic-gradient(from 270deg at left bottom in hsv longer hue, red 90deg, blue 0.75turn, \
         green 300grad, white calc(180deg + 120deg), black 6rad)",
    );
    let turned = conic(&gradients);
    assert_eq!(rounded(turned.start), 270.0);
    assert_eq!(turned.position, UiPosition::BOTTOM_LEFT);
    assert_eq!(turned.color_space, InterpolationColorSpace::HsvaLong);
    assert_eq!(
        degrees(&turned.stops),
        [Some(0.0), Some(90.0), Some(270.0), Some(270.0), Some(300.0), Some(343.77)],
        "a stop at 0 before the first, at 90°"
    );
    assert_eq!(turned.stops[0].color, Color::srgb(1.0, 0.0, 0.0), "the first's color");

    let gradients = background_gradients("conic-gradient(red, 40%, blue 200deg, green)");
    let hinted = conic(&gradients);
    assert_eq!(degrees(&hinted.stops), [None, Some(200.0), None], "no angle where none is written");
    assert!((hinted.stops[0].hint - 0.4).abs() < 1e-6, "its hint");

    let gradients = background_gradients("conic-gradient(from 200deg, red 360deg, blue)");
    assert_eq!(
        degrees(&conic(&gradients).stops),
        [Some(0.0), Some(360.0), None],
        "a first stop at a whole turn is not at 0"
    );
}

/// A conic gradient's stops placed at percentages of the turn, which flair refuses, are read as the
/// same stops placed at the angles they are: `25%` as `90deg`, a stop's two places each. Where it is
/// centered, a color's own percentages and a hint between stops are read as written, and so is a
/// gradient after it in a list. One written wrong is still refused.
#[test]
fn a_conic_gradients_stops_at_percentages_of_the_turn_are_read() {
    let quarters = background_gradients("conic-gradient(red 25%, blue 75%)");
    assert_eq!(quarters, background_gradients("conic-gradient(red 90deg, blue 270deg)"));
    assert_eq!(degrees(&conic(&quarters).stops), [Some(0.0), Some(90.0), Some(270.0)]);

    let written = "conic-gradient(from 90deg at 25% 75% in oklab, rgb(100% 0% 0%) 0% 50%, 60%, \
                   blue 100%)";
    let as_angles = "conic-gradient(from 90deg at 25% 75% in oklab, rgb(100% 0% 0%) 0deg 180deg, \
                     60%, blue 360deg)";
    let read = background_gradients(written);
    assert_eq!(read, background_gradients(as_angles));
    let ring = conic(&read);
    assert_eq!(ring.color_space, InterpolationColorSpace::Oklaba);
    assert_eq!(degrees(&ring.stops), [Some(0.0), Some(180.0), Some(360.0)]);
    assert!((ring.stops[1].hint - 0.6).abs() < 1e-6, "its hint");

    let list = background_gradients("conic-gradient(red 50%, blue), linear-gradient(red, blue)");
    assert_eq!(list.len(), 2);
    assert_eq!(degrees(&conic(&list[..1]).stops), [Some(0.0), Some(180.0), None]);
    assert!(matches!(list[1], Gradient::Linear(_)), "the next as flair reads it");

    let mut input = ParserInput::new("conic-gradient(red 25% blue)");
    assert!(background_gradient(&mut Parser::new(&mut input)).is_err(), "written wrong");
}

/// A list of gradients is read as flair reads it, each conic one as written, the rest as flair
/// has them; a border's as a background's.
#[test]
fn a_list_of_gradients_is_as_flair_reads_it_but_its_conic_angles() {
    let flair =
        <ReflectParseCss as bevy_reflect::CreateTypeData<BackgroundGradient>>::create_type_data(())
            .0;
    let list = "linear-gradient(to right, red, blue), radial-gradient(closest-side at top, red 10px, blue), \
                conic-gradient(red 300deg, blue 360deg)";
    let mine = background_gradients(list);
    let theirs = read::<BackgroundGradient>(list, flair).0;
    assert_eq!(mine.len(), 3);
    assert_eq!(mine[..2], theirs[..2], "linear and radial as flair reads them");
    assert_eq!(degrees(&conic(&mine[2..]).stops), [Some(0.0), Some(300.0), Some(360.0)]);

    let border =
        read::<BorderGradient>("conic-gradient(from 300deg, red 200deg, blue)", border_gradient).0;
    let border = conic(&border);
    assert_eq!(rounded(border.start), 300.0);
    assert_eq!(degrees(&border.stops), [Some(0.0), Some(200.0), None]);

    let mut input = ParserInput::new("inherit");
    assert_eq!(background_gradient(&mut Parser::new(&mut input)).unwrap(), PropertyValue::Inherit);
}

/// The engine's `background` and `background-image` set what flair's do: a color, the last image
/// and every gradient, a conic one's angles as written.
#[test]
fn a_background_sets_its_color_image_and_gradients() {
    let mut input =
        ParserInput::new("red url('ui/rim.png'), conic-gradient(red 0deg 270deg, blue 270deg)");
    let set = background(&mut Parser::new(&mut input)).unwrap();
    let names: Vec<&str> = set.iter().map(|(name, _)| name.as_str()).collect();
    assert_eq!(names, [BACKGROUND_COLOR, BACKGROUND_IMAGE, BACKGROUND_GRADIENT]);
    let PropertyValue::Value(gradients) = &set[2].1 else {
        panic!("no gradients: {set:?}");
    };
    let gradients = gradients.downcast_value_ref::<BackgroundGradient>().unwrap();
    assert_eq!(degrees(&conic(&gradients.0).stops), [Some(0.0), Some(270.0), Some(270.0)]);

    let mut input = ParserInput::new("conic-gradient(from 190deg, red, blue)");
    let set = background_image(&mut Parser::new(&mut input)).unwrap();
    assert_eq!(set.len(), 1);
    assert_eq!(set[0].0.as_str(), BACKGROUND_GRADIENT);
}

/// A `background` or `background-image` is named as the engine's twin where it may hold a conic
/// gradient, written or by a variable; any other as it is.
#[test]
fn a_background_that_may_hold_a_conic_gradient_is_read_by_the_engine() {
    assert_eq!(twin("background", " conic-gradient(red, blue)"), Some("-abyss-background"));
    assert_eq!(
        twin("Background-Image", "CONIC-GRADIENT(red, blue)"),
        Some("-abyss-background-image")
    );
    assert_eq!(twin("background", "var(--rim)"), Some("-abyss-background"));
    assert_eq!(twin("background", "red"), None);
    assert_eq!(twin("background-image", "linear-gradient(red, blue)"), None);
    assert_eq!(
        twin("border-image", "conic-gradient(red, blue)"),
        None,
        "read by the engine anyway"
    );
    assert_eq!(twin("color", "var(--ink)"), None);
}

/// A sheet's conic gradients are drawn as written, past half a turn, in `background`, by a
/// variable, and in a border.
#[test]
fn a_sheets_conic_gradients_are_as_written() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-conic-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/rim.css"),
        ".ring { background: conic-gradient(red 0deg 270deg, transparent 270deg 360deg); }\n\
         .held { --rim: conic-gradient(from 225deg, red 0deg 300deg, blue 300deg); \
                 background-image: var(--rim); }\n\
         .edge { border: 2px; border-image: conic-gradient(red 0deg 200deg, blue 200deg); }\n",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/rim.css".into()] })).id();
    let element = |bevy: &mut World, class: &str| {
        bevy.spawn((Node::default(), UiClasses(class.into()), ChildOf(root))).id()
    };
    let ring = element(bevy, "ring");
    let held = element(bevy, "held");
    let edge = element(bevy, "edge");
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..500 {
        world.update_bevy().unwrap();
        let bevy = world.bevy_world();
        if bevy.get::<BackgroundGradient>(ring).is_some()
            && bevy.get::<BackgroundGradient>(held).is_some()
            && bevy.get::<BorderGradient>(edge).is_some()
        {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    let bevy = world.bevy_world();
    let ring = bevy.get::<BackgroundGradient>(ring).expect("the ring's gradient");
    assert_eq!(degrees(&conic(&ring.0).stops), [Some(0.0), Some(270.0), Some(270.0), Some(360.0)]);
    let held = bevy.get::<BackgroundGradient>(held).expect("the variable's gradient");
    assert_eq!(rounded(conic(&held.0).start), 225.0);
    assert_eq!(degrees(&conic(&held.0).stops), [Some(0.0), Some(300.0), Some(300.0)]);
    let edge = bevy.get::<BorderGradient>(edge).expect("the border's gradient");
    assert_eq!(degrees(&conic(&edge.0).stops), [Some(0.0), Some(200.0), Some(200.0)]);
    let _ = std::fs::remove_dir_all(folder);
}

/// What bevy_flair says of a `background` it cannot read names `background`, as the sheet wrote it,
/// not the engine's twin the sheet's text was read by.
#[test]
fn what_is_said_of_a_background_names_it_as_written() {
    crate::log::install();
    let folder = std::env::temp_dir().join(format!("abyss-ui-twin-said-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/menu.css"),
        ".panel { background: conic-gradient(red 0deg, blue 90deg) nonsense; }",
    )
    .unwrap();
    let from = crate::log::latest();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    bevy.spawn((Node::default(), UiClasses("panel".into()), ChildOf(root)));
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let said = |from: u64| {
        let mut found = Vec::new();
        let mut after = from;
        while let Some((at, message)) =
            crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
        {
            after = at;
            found.push(message);
        }
        found
    };
    let mut heard = Vec::new();
    for _ in 0..400 {
        world.update_bevy().unwrap();
        heard = said(from).into_iter().filter(|message| message.contains("menu.css")).collect();
        if !heard.is_empty() {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(5));
    }
    assert!(!heard.is_empty(), "flair said nothing of the sheet");
    assert!(heard.iter().all(|message| !message.contains("-abyss-")), "{heard:#?}");
    assert!(heard.iter().any(|message| message.contains("background")), "{heard:#?}");
    let _ = std::fs::remove_dir_all(folder);
}

/// A line of the sheet a report quotes keeps its length as its twin is named as written, so what is
/// drawn under it still points where it did; the report's own words name it plainly.
#[test]
fn a_quoted_line_keeps_its_marks_under_what_they_point_at() {
    let report = "Failed to parse '-abyss-background'\n 1 \u{2502} .panel { -abyss-background: x; }\n   \u{2502}                            ^";
    let written = as_written(report).unwrap();
    let lines: Vec<&str> = written.split('\n').collect();
    let quoted: Vec<&str> = report.split('\n').collect();
    assert_eq!(lines[0], "Failed to parse 'background'");
    assert_eq!(lines[1], " 1 \u{2502} .panel {        background: x; }");
    assert_eq!(lines[1].chars().count(), quoted[1].chars().count(), "the line keeps its length");
    assert_eq!(lines[2], quoted[2]);
    assert_eq!(as_written("nothing of a twin"), None);
}
