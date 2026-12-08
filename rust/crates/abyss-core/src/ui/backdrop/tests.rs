//! An element's backdrop filter, as a sheet writes it and as code sets it.

use bevy_flair::parser::cssparser::{Parser, ParserInput};
use bevy_ui::Node;

use super::*;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

fn read_css(text: &str) -> Result<BackdropFilter, String> {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    let read = filter(&mut parser).map_err(|error| format!("{error:?}"))?;
    parser.expect_exhausted().map_err(|error| format!("{error:?}"))?;
    Ok(read)
}

/// Each function sets its field, in any order, as a number, a percentage or pixels; what is not
/// named is as it is by default, and `none` is all of them so.
#[test]
fn a_backdrop_filter_is_read_from_its_functions() {
    assert_eq!(
        read_css("blur(16px) saturate(180%) brightness(0.8)").unwrap(),
        BackdropFilter {
            blur: 16.0,
            saturation: 1.8,
            brightness: 0.8,
            ..BackdropFilter::default()
        }
    );
    assert_eq!(
        read_css("liquid(20px) blur(1px)").unwrap(),
        BackdropFilter { blur: 1.0, liquid: 20.0, ..BackdropFilter::default() }
    );
    assert_eq!(read_css("BRIGHTNESS(80%)").unwrap().brightness, 0.8);
    assert_eq!(read_css("blur(0)").unwrap(), BackdropFilter::default());
    assert_eq!(read_css("none").unwrap(), BackdropFilter::default());
    assert!(BackdropFilter::default().is_nothing());
    assert!(!read_css("saturate(1.1)").unwrap().is_nothing());
}

/// What no filter can be is refused: a function it does not know, one twice, a length not in
/// pixels, a value below 0, an empty value.
#[test]
fn a_backdrop_filter_that_cannot_be_is_refused() {
    for wrong in [
        "sepia(1)",
        "blur(4px) blur(8px)",
        "blur(1em)",
        "blur(4)",
        "liquid(-2px)",
        "saturate(-1)",
        "blur(4px 2px)",
        "",
    ] {
        assert!(read_css(wrong).is_err(), "{wrong:?} is refused");
    }
}

/// A sheet's `backdrop-filter` gives the element its filter, and moves it over the transition the
/// sheet names, as any number; an element no rule gives one has none.
#[test]
fn a_sheets_backdrop_filter_moves_over_its_transition() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-backdrop-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/menu.css"),
        ".menu { backdrop-filter: blur(0px); transition: backdrop-filter 0.2s linear; }\n\
         .menu.open { backdrop-filter: blur(16px) saturate(180%) liquid(20px); }",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let menu = bevy.spawn((Node::default(), UiClasses("menu".into()), ChildOf(root))).id();
    let plain = bevy.spawn((Node::default(), ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let filter = |world: &AbyssWorld| world.bevy_world().get::<BackdropFilter>(menu).copied();
    let until = |world: &mut AbyssWorld, done: &dyn Fn(&AbyssWorld) -> bool| {
        for _ in 0..800 {
            world.update_bevy().unwrap();
            if done(world) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    };
    until(&mut world, &|world| filter(world) == Some(BackdropFilter::default()));
    assert!(world.bevy_world().get::<BackdropFilter>(plain).is_none(), "no rule gives it one");

    world.bevy_world_mut().entity_mut(menu).insert(UiClasses("menu open".into()));
    until(&mut world, &|world| filter(world).is_some_and(|now| now.blur > 0.0 && now.blur < 16.0));
    until(&mut world, &|world| {
        filter(world)
            == Some(BackdropFilter {
                blur: 16.0,
                saturation: 1.8,
                liquid: 20.0,
                ..BackdropFilter::default()
            })
    });
    let _ = std::fs::remove_dir_all(folder);
}

/// A sheet's `-abyss-backdrop-source` says what an element shows behind it: `scene`, the scene alone,
/// beside its filter; with none, everything, as CSS shows it; and a word it does not know is refused.
#[test]
fn a_sheet_says_what_an_element_shows_behind_it() {
    let folder =
        std::env::temp_dir().join(format!("abyss-ui-backdrop-source-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/glass-source.css"),
        ".cheap { backdrop-filter: liquid(20px); -abyss-backdrop-source: scene; }\n\
         .full { backdrop-filter: liquid(20px); }\n\
         .wrong { backdrop-filter: liquid(20px); -abyss-backdrop-source: everything; }",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root = bevy
        .spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/glass-source.css".into()] }))
        .id();
    let classed = |bevy: &mut World, class: &str| -> Entity {
        bevy.spawn((Node::default(), UiClasses(class.into()), ChildOf(root))).id()
    };
    let cheap = classed(bevy, "cheap");
    let full = classed(bevy, "full");
    let wrong = classed(bevy, "wrong");
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let source = |world: &AbyssWorld, element: Entity| {
        world.bevy_world().get::<BackdropFilter>(element).map(|filter| filter.source)
    };
    for _ in 0..800 {
        world.update_bevy().unwrap();
        if [cheap, full, wrong].iter().all(|&element| source(&world, element).is_some()) {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert_eq!(source(&world, cheap), Some(BackdropSource::Scene));
    assert_eq!(source(&world, full), Some(BackdropSource::All), "everything, as CSS shows it");
    assert_eq!(source(&world, wrong), Some(BackdropSource::All), "a word it does not know");
    let _ = std::fs::remove_dir_all(folder);
}

/// A game's Player says whether glass shows the interface under it, on until it says otherwise; a
/// world with no interface has no glass to say it of.
#[test]
fn a_world_is_told_whether_glass_shows_the_interface_under_it() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let shows =
        |world: &AbyssWorld| world.bevy_world().resource::<BackdropSettings>().shows_interface;
    assert!(shows(&world));
    world.set_ui_glass_shows_interface(false).unwrap();
    assert!(!shows(&world));
    world.set_ui_glass_shows_interface(true).unwrap();
    assert!(shows(&world));
    assert!(matches!(
        crate::world::AbyssWorld::new().set_ui_glass_shows_interface(false),
        Err(crate::AbyssError::AssetsNotEnabled)
    ));
}

/// A tween moves a filter's fields by the names `Fields.BackdropFilter` gives them, as any number:
/// a menu's blur and its glass's rim brought in as it opens.
#[test]
fn a_tween_moves_a_filters_blur_and_rim() {
    use crate::model::animation::LengthUnit;
    use crate::tween::{Ease, TweenTiming, start};

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        std::time::Duration::from_millis(100),
    ));
    world.update_bevy().unwrap();
    let menu = world.bevy_world_mut().spawn((Node::default(), BackdropFilter::default())).id();
    let timing = TweenTiming {
        seconds: 1.0,
        delay: 0.0,
        ease: Ease::Linear,
        loops: 1,
        ping_pong: false,
        unscaled: false,
    };
    let fields = ["BackdropFilter.blur", "BackdropFilter.liquid"];
    start(world.bevy_world_mut(), menu, &fields, &[16.0, 20.0], None, LengthUnit::Px, timing)
        .unwrap();
    for _ in 0..5 {
        world.update_bevy().unwrap();
        world.tick();
    }
    let halfway = *world.bevy_world().get::<BackdropFilter>(menu).unwrap();
    assert!(
        (halfway.blur - 8.0).abs() < 0.01 && (halfway.liquid - 10.0).abs() < 0.01,
        "{halfway:?}"
    );
    for _ in 0..6 {
        world.update_bevy().unwrap();
        world.tick();
    }
    let filter = *world.bevy_world().get::<BackdropFilter>(menu).unwrap();
    assert_eq!((filter.blur, filter.liquid, filter.saturation), (16.0, 20.0, 1.0));
}

/// A filter given by code, or the Inspector, to an element a sheet styles but gives none stays as
/// it was given: no rule takes it off.
#[test]
fn a_filter_given_by_code_stays_where_no_rule_gives_one() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-backdrop-own-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(folder.join("ui/menu.css"), ".menu { width: 40px; opacity: 0.9; }").unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let given = BackdropFilter { blur: 8.0, ..BackdropFilter::default() };
    let menu = bevy.spawn((Node::default(), UiClasses("menu".into()), given, ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..30 {
        world.update_bevy().unwrap();
    }
    world.bevy_world_mut().entity_mut(menu).insert(UiClasses("menu wide".into()));
    for _ in 0..30 {
        world.update_bevy().unwrap();
    }
    assert_eq!(world.bevy_world().get::<BackdropFilter>(menu), Some(&given));
    let _ = std::fs::remove_dir_all(folder);
}
