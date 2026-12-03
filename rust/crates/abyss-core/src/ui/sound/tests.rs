//! The sounds a stylesheet gives an interface.

use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ui::{Checked, InteractionDisabled, Node, Pressed};

use super::*;
use crate::game::GameMode;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, UiTheme, show};
use crate::world::{AbyssWorld, WorldSetup};

/// A sheet's sounds are read with their files found from its folder, from the root after a slash
/// and as written with a package's name; a volume as a number or a percentage, a bus by a word or
/// a string; and what it imports, from its folder too.
#[test]
fn a_sheets_sounds_are_read_with_their_files_found_from_its_folder() {
    let css = "@import \"base.css\" layer(x);\n\
               @sound tap { src: url(\"tap.ogg\"), url('../audio/tap-2.ogg'); volume: 50%; bus: \"UI\"; }\n\
               .button:active { sound-enter: tap; }\n\
               @sound on { src: \"/audio/on.ogg\", url(acme.demo://beep.ogg); volume: 0.25; bus: Menu; }";
    let found = read(css, "ui/menu.css");
    assert_eq!(found.imports, ["ui/base.css"]);
    assert_eq!(
        found.sounds,
        [
            SoundDefinition {
                name: "tap".into(),
                files: vec!["ui/tap.ogg".into(), "audio/tap-2.ogg".into()],
                volume: 0.5,
                bus: Some("UI".into()),
            },
            SoundDefinition {
                name: "on".into(),
                files: vec!["audio/on.ogg".into(), "acme.demo://beep.ogg".into()],
                volume: 0.25,
                bus: Some("Menu".into()),
            },
        ]
    );
    assert_eq!(found.problems, []);
    assert_eq!(
        read("@sound a { src: url(a.ogg); }", "acme.demo://ui/menu.css").sounds[0].files,
        ["acme.demo://ui/a.ogg"]
    );
}

/// The files a sheet's rules name themselves, for any of the four moments, are read too, nested
/// rules' as well, found as a sound's are; a name, `none` and another property's file are not
/// files of its sounds.
#[test]
fn the_files_a_sheets_rules_name_are_read_too() {
    let css = ".button:hover { sound-enter: url(\"hover.ogg\"); }\n\
               .list { .item:active { sound-leave: \"/audio/out.ogg\"; } }\n\
               .field { sound-submit: url(acme.demo://sent.ogg); sound-change: tap; }\n\
               .quiet { sound-enter: none; background-image: url(\"bg.png\"); }";
    assert_eq!(
        read(css, "ui/menu.css").files,
        ["ui/hover.ogg", "audio/out.ogg", "acme.demo://sent.ogg"]
    );
}

/// What a sheet says of sounds that cannot be read is said with its line, and a sound that plays
/// nothing is none.
#[test]
fn what_cannot_be_read_of_a_sound_is_said_with_its_line() {
    let css = "@sound { src: url(a.ogg); }\n@sound quiet { volume: 2; pitch: 1.2; }\n@sound late;";
    let found = read(css, "ui/menu.css");
    assert_eq!(found.sounds, []);
    let lines: Vec<u32> = found.problems.iter().map(|problem| problem.line).collect();
    assert_eq!(lines, [1, 2, 2, 2, 3], "{:?}", found.problems);
}

/// A file is found from the sheet's folder, from the root of its own files after a slash, and as
/// written where it names a package.
#[test]
fn a_file_is_found_as_flair_finds_one() {
    assert_eq!(resolved("ui/menu.css", "tap.ogg"), "ui/tap.ogg");
    assert_eq!(resolved("ui/menu.css", "./a/../b/tap.ogg"), "ui/b/tap.ogg");
    assert_eq!(resolved("ui/menu.css", "../../tap.ogg"), "../tap.ogg");
    assert_eq!(resolved("ui/menu.css", "/audio/tap.ogg"), "audio/tap.ogg");
    assert_eq!(resolved("acme.demo://ui/menu.css", "/tap.ogg"), "acme.demo://tap.ogg");
    assert_eq!(resolved("acme.demo://ui/menu.css", "tap.ogg"), "acme.demo://ui/tap.ogg");
    assert_eq!(resolved("ui/menu.css", "acme.demo://tap.ogg"), "acme.demo://tap.ogg");
    assert_eq!(sheet_of(Path::new("ui/menu.css.sheet-sounds")), Some(PathBuf::from("ui/menu.css")));
    assert_eq!(sheet_of(Path::new("ui/menu.png.sheet-sounds")), None);
}

/// A world reading `files` from a folder of its own, its plugins finished, each frame 10 ms.
fn project(name: &str, files: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-ui-sounds-{}-{name}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    for (path, text) in files {
        let file = root.join(path);
        std::fs::create_dir_all(file.parent().unwrap()).unwrap();
        std::fs::write(file, text).unwrap();
    }
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        std::time::Duration::from_millis(10),
    ));
    world.update_bevy().unwrap();
    (world, root)
}

/// Shows the document under `root` styled by `sheets`, and runs frames until its sheet is made and
/// a few after; what was played as they ran.
fn shown(world: &mut AbyssWorld, root: Entity, sheets: &[&str]) -> Vec<String> {
    let mut cursor = MessageCursor::default();
    let mut played = Vec::new();
    let bevy = world.bevy_world_mut();
    let sheets = sheets.iter().map(|path| (*path).to_owned()).collect();
    bevy.entity_mut(root).insert(UiStyleSheets { sheets });
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..500 {
        world.update_bevy().unwrap();
        played.extend(heard(world, &mut cursor));
        let composed =
            world.bevy_world().get::<DocumentStyle>(root).is_some_and(|style| style.is_composed());
        if composed {
            for _ in 0..3 {
                world.update_bevy().unwrap();
                played.extend(heard(world, &mut cursor));
            }
            return played;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    panic!("the document's sheet was never made");
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

/// What the interface has played since `cursor` last read, by file.
fn heard(world: &AbyssWorld, cursor: &mut MessageCursor<UiSoundPlayed>) -> Vec<String> {
    let messages = world.bevy_world().resource::<Messages<UiSoundPlayed>>();
    cursor.read(messages).map(|played| played.file.clone()).collect()
}

/// After `change`, a few frames, and what was played as they ran.
fn after(
    world: &mut AbyssWorld,
    cursor: &mut MessageCursor<UiSoundPlayed>,
    change: impl FnOnce(&mut World),
) -> Vec<String> {
    change(world.bevy_world_mut());
    let mut played = Vec::new();
    for _ in 0..3 {
        world.update_bevy().unwrap();
        played.extend(heard(world, cursor));
    }
    played
}

/// An element's enter plays as it takes a state or a class that gives it one, and not as it loses
/// one and its earlier enter is its own again: a button pressed plays its press, and let go of
/// plays nothing, where its lit enter would be played again from its value alone.
#[test]
fn an_enter_plays_as_a_state_is_taken_and_not_as_one_is_lost() {
    let (mut world, folder) = project(
        "enter",
        &[(
            "ui/menu.css",
            "@sound lit { src: url(\"lit.wav\"); }\n@sound tap { src: url(\"tap.wav\"); }\n\
             .button.lit { sound-enter: lit; }\n.button:active { sound-enter: tap; }",
        )],
    );
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let button = bevy.spawn((Node::default(), UiClasses("button".into()), ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();
    assert_eq!(heard(&world, &mut cursor), Vec::<String>::new());

    let lit = |on: bool| {
        move |bevy: &mut World| {
            let classes = if on { "button lit" } else { "button" };
            bevy.entity_mut(button).insert(UiClasses(classes.into()));
        }
    };
    assert_eq!(after(&mut world, &mut cursor, lit(true)), ["ui/lit.wav"]);
    let press = |bevy: &mut World| {
        bevy.entity_mut(button).insert(Pressed);
    };
    assert_eq!(after(&mut world, &mut cursor, press), ["ui/tap.wav"]);
    let release = |bevy: &mut World| {
        bevy.entity_mut(button).remove::<Pressed>();
    };
    assert_eq!(after(&mut world, &mut cursor, release), Vec::<String>::new());
    assert_eq!(after(&mut world, &mut cursor, lit(false)), Vec::<String>::new());
    assert_eq!(after(&mut world, &mut cursor, lit(true)), ["ui/lit.wav"]);
    let _ = std::fs::remove_dir_all(folder);
}

/// A toggle turned on plays its enter, and turned off its leave, the sound its checked state gave
/// it; a file named by `url()` plays at its whole volume on Master, and a sound at its own volume.
#[test]
fn a_leave_plays_the_sound_a_lost_state_gave() {
    let (mut world, folder) = project(
        "leave",
        &[(
            "ui/menu.css",
            "@sound off { src: url(\"off.wav\"); volume: 0.25; }\n\
             .toggle:checked { sound-enter: url(\"../audio/on.wav\"); sound-leave: off; }",
        )],
    );
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let toggle = bevy.spawn((Node::default(), UiClasses("toggle".into()), ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();

    let check = |bevy: &mut World| {
        bevy.entity_mut(toggle).insert(Checked);
    };
    assert_eq!(after(&mut world, &mut cursor, check), ["audio/on.wav"]);
    let uncheck = |bevy: &mut World| {
        bevy.entity_mut(toggle).remove::<Checked>();
    };
    let mut volumes = MessageCursor::<UiSoundPlayed>::default();
    let _ = volumes.read(world.bevy_world().resource::<Messages<UiSoundPlayed>>()).count();
    assert_eq!(after(&mut world, &mut cursor, uncheck), ["ui/off.wav"]);
    let messages = world.bevy_world().resource::<Messages<UiSoundPlayed>>();
    let off: Vec<(f32, u64)> =
        volumes.read(messages).map(|played| (played.volume, played.bus)).collect();
    assert_eq!(off, [(0.25, bus::MASTER)]);
    let _ = std::fs::remove_dir_all(folder);
}

/// A document shown plays its top's enter and nothing of an element shown in a state that gives it
/// one, and hidden plays its top's leave; and none of it while the game is not playing.
#[test]
fn a_document_plays_its_tops_enter_as_shown_and_its_leave_as_hidden() {
    let sheet = "@sound open { src: url(\"open.wav\"); }\n@sound lit { src: url(\"lit.wav\"); }\n\
                 .menu { sound-enter: open; sound-leave: url(\"close.wav\"); }\n\
                 .item.lit { sound-enter: lit; }";
    let (mut world, folder) = project("shown", &[("ui/menu.css", sheet)]);
    let mut cursor = MessageCursor::default();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Node::default(), UiClasses("menu".into()))).id();
    bevy.spawn((Node::default(), UiClasses("item lit".into()), ChildOf(root)));
    assert_eq!(shown(&mut world, root, &["ui/menu.css"]), ["ui/open.wav"]);
    let hide = |bevy: &mut World| {
        assert!(crate::ui::hide(bevy, root));
    };
    assert_eq!(after(&mut world, &mut cursor, hide), ["ui/close.wav"]);

    world.set_game_mode(GameMode::Editing).unwrap();
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn((Node::default(), UiClasses("menu".into()))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let hide = |bevy: &mut World| {
        assert!(crate::ui::hide(bevy, root));
    };
    assert_eq!(after(&mut world, &mut cursor, hide), Vec::<String>::new());
    let _ = std::fs::remove_dir_all(folder);
}

/// A document hears the sounds of its theme and its own sheets, a later one's over an earlier one's,
/// and a sheet's own over those of what it imports; a name none gives plays nothing.
#[test]
fn a_documents_sounds_are_its_themes_and_its_sheets() {
    let (mut world, folder) = project(
        "scope",
        &[
            (
                "theme.css",
                "@sound tap { src: url(\"theme.wav\"); }\n@sound only { src: url(\"only.wav\"); }",
            ),
            (
                "ui/base.css",
                "@sound tap { src: url(\"base.wav\"); }\n@sound mine { src: url(\"base-mine.wav\"); }",
            ),
            (
                "ui/menu.css",
                "@import \"base.css\";\n@sound mine { src: url(\"mine.wav\"); }\n\
                 .a.one { sound-enter: tap; }\n.a.two { sound-enter: only; }\n\
                 .a.three { sound-enter: mine; }\n.a.four { sound-enter: nobody; }",
            ),
        ],
    );
    world.bevy_world_mut().insert_resource(UiTheme(Some("theme.css".into())));
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let element = bevy.spawn((Node::default(), UiClasses("a".into()), ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();
    let mut played = |class: &str| {
        let classes = format!("a {class}");
        after(&mut world, &mut cursor, move |bevy: &mut World| {
            bevy.entity_mut(element).insert(UiClasses(classes));
        })
    };
    assert_eq!(played("one"), ["ui/base.wav"], "its import's over the theme's");
    assert_eq!(played("two"), ["only.wav"], "the theme's");
    assert_eq!(played("three"), ["ui/mine.wav"], "its own over its import's");
    assert_eq!(played("four"), Vec::<String>::new(), "a name none gives");
    let _ = std::fs::remove_dir_all(folder);
}

/// The files of a shown document's sounds - its sheets' `@sound`s and what their rules name - are
/// loaded as the game plays, so the first sound an element makes starts at once: as soon as a sheet
/// is read in a game playing, and as an editor plays it, Stop having forgotten every clip a path
/// loaded. Not while the game is edited, when nothing plays.
#[test]
fn a_documents_sound_files_are_loaded_before_they_are_played() {
    let (mut world, folder) = project(
        "preload",
        &[(
            "ui/menu.css",
            "@sound tap { src: url(\"tap.wav\"), url(\"tap-2.wav\"); }\n\
             .a:hover { sound-enter: url(\"/audio/hover.wav\"); }",
        )],
    );
    let asked = |world: &AbyssWorld| {
        let mut paths = world.bevy_world().resource::<AudioRequests>().take_unloaded();
        paths.sort();
        paths
    };
    let all = ["audio/hover.wav", "ui/tap-2.wav", "ui/tap.wav"];

    world.set_game_mode(GameMode::Editing).unwrap();
    let root = world.bevy_world_mut().spawn(Node::default()).id();
    shown(&mut world, root, &["ui/menu.css"]);
    assert_eq!(asked(&world), Vec::<String>::new(), "edited, nothing is loaded");

    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(asked(&world), all, "as it plays");

    world.set_game_mode(GameMode::Editing).unwrap();
    frames(&mut world, 1);
    world.set_game_mode(GameMode::Playing).unwrap();
    frames(&mut world, 1);
    assert_eq!(asked(&world), all, "and as it plays again");

    let other = world.bevy_world_mut().spawn(Node::default()).id();
    std::fs::write(folder.join("ui/late.css"), "@sound late { src: url(\"late.wav\"); }").unwrap();
    shown(&mut world, other, &["ui/late.css"]);
    assert_eq!(asked(&world), ["ui/late.wav"], "a sheet read as the game plays");
    let _ = std::fs::remove_dir_all(folder);
}

/// A sound of several files plays each of them, picked at random.
#[test]
fn a_sound_of_several_files_plays_each_of_them() {
    let (mut world, folder) = project(
        "random",
        &[(
            "ui/menu.css",
            "@sound tap { src: url(\"a.wav\"), url(\"b.wav\"); }\n.on { sound-enter: tap; }",
        )],
    );
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let element = bevy.spawn((Node::default(), ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();
    let mut files = std::collections::HashSet::new();
    for _ in 0..24 {
        let on = |bevy: &mut World| {
            bevy.entity_mut(element).insert(UiClasses("on".into()));
        };
        files.extend(after(&mut world, &mut cursor, on));
        let off = |bevy: &mut World| {
            bevy.entity_mut(element).insert(UiClasses(String::new()));
        };
        after(&mut world, &mut cursor, off);
    }
    assert_eq!(files.len(), 2, "{files:?}");
    let _ = std::fs::remove_dir_all(folder);
}

/// A slider ticks as it passes each of its steps, a few times a second however fast it is dragged;
/// a field submitted plays its submit.
#[test]
fn a_slider_ticks_at_its_steps_and_a_field_submitted_plays() {
    let (mut world, folder) = project(
        "change",
        &[(
            "ui/menu.css",
            ".s { sound-change: url(\"tick.wav\"); }\n.f { sound-submit: url(\"enter.wav\"); }",
        )],
    );
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let slider = bevy
        .spawn((
            Node::default(),
            Slider::default(),
            SliderRange::new(0.0, 1.0),
            SliderStep(0.1),
            UiClasses("s".into()),
            ChildOf(root),
        ))
        .id();
    let field = bevy.spawn((Node::default(), UiClasses("f".into()), ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();
    let mut ticks = |world: &mut AbyssWorld, value: f32| {
        slid(world.bevy_world_mut(), slider, value);
        heard(world, &mut cursor).len()
    };
    assert_eq!(ticks(&mut world, 0.0), 1, "its first move");
    assert_eq!(ticks(&mut world, 0.02), 0, "still at the same step");
    frames(&mut world, 10);
    assert_eq!(ticks(&mut world, 0.12), 1, "at the next step");
    assert_eq!(ticks(&mut world, 0.5), 0, "too soon after the last");
    frames(&mut world, 10);
    assert_eq!(ticks(&mut world, 0.5), 1);

    crate::ui::controls::submit_field(world.bevy_world_mut(), field);
    assert_eq!(heard(&world, &mut cursor), ["ui/enter.wav"]);
    let _ = std::fs::remove_dir_all(folder);
}

/// Enter on a focused button gives it `:active` for a moment, as a press of the pointer does, and so
/// plays its press; and the pointer gives `:active` to a disabled button, a dropdown and an option
/// while it presses them.
#[test]
fn a_key_presses_a_button_briefly_and_a_disabled_one_is_pressed_too() {
    use bevy_input::keyboard::{Key, KeyboardInput};
    use bevy_picking::pointer::{Location, PointerButton, PointerId};

    let (mut world, folder) =
        project("press", &[("ui/menu.css", ".b:active { sound-enter: url(\"tap.wav\"); }")]);
    let bevy = world.bevy_world_mut();
    let root = bevy.spawn(Node::default()).id();
    let button = bevy.spawn((Node::default(), Button, UiClasses("b".into()), ChildOf(root))).id();
    let disabled = bevy.spawn((Node::default(), Button, InteractionDisabled, ChildOf(root))).id();
    shown(&mut world, root, &["ui/menu.css"]);
    let mut cursor = MessageCursor::default();

    let window = world.bevy_world_mut().spawn_empty().id();
    let enter = KeyboardInput {
        key_code: KeyCode::Enter,
        logical_key: Key::Enter,
        state: ButtonState::Pressed,
        text: None,
        repeat: false,
        window,
    };
    let key = |bevy: &mut World| bevy.trigger(FocusedInput::new(button, enter, window));
    assert_eq!(after(&mut world, &mut cursor, key), ["ui/tap.wav"]);
    assert!(world.bevy_world().get::<Pressed>(button).is_some(), "pressed for a moment");
    frames(&mut world, 12);
    assert!(world.bevy_world().get::<Pressed>(button).is_none(), "and let go of after it");

    let target = bevy_camera::RenderTarget::Image(bevy_camera::ImageRenderTarget {
        handle: bevy_asset::Handle::default(),
        scale_factor: 1.0,
    })
    .normalize(None)
    .unwrap();
    let pointer = || {
        let location = Location { target: target.clone(), position: bevy_math::Vec2::ZERO };
        bevy_picking::events::Pointer::new(PointerId::Mouse, location)
    };
    let hit = bevy_picking::backend::HitData::new(disabled, 0.0, None, None);
    world.bevy_world_mut().trigger(PointerPress {
        entity: disabled,
        pointer: pointer(),
        button: PointerButton::Primary,
        hit: hit.clone(),
        count: 1,
    });
    frames(&mut world, 1);
    assert!(world.bevy_world().get::<Pressed>(disabled).is_some(), ":active while pressed");
    world.bevy_world_mut().trigger(PointerRelease {
        entity: root,
        pointer: pointer(),
        button: PointerButton::Primary,
        hit,
    });
    frames(&mut world, 1);
    assert!(world.bevy_world().get::<Pressed>(disabled).is_none(), "let go of anywhere");

    // A dropdown, and an option in a list under it, the engine's own: a press on the option's text
    // presses the option alone, and one on the dropdown the dropdown.
    let bevy = world.bevy_world_mut();
    let dropdown = bevy.spawn((Node::default(), UiDropdown::default(), ChildOf(root))).id();
    let list = bevy.spawn((Node::default(), ChildOf(dropdown))).id();
    let option = bevy.spawn((Node::default(), UiDropdownOption, ChildOf(list))).id();
    let words = bevy.spawn((Node::default(), ChildOf(option))).id();
    for (on, pressed, not) in [(words, option, dropdown), (dropdown, dropdown, option)] {
        let hit = bevy_picking::backend::HitData::new(on, 0.0, None, None);
        world.bevy_world_mut().trigger(PointerPress {
            entity: on,
            pointer: pointer(),
            button: PointerButton::Primary,
            hit: hit.clone(),
            count: 1,
        });
        frames(&mut world, 1);
        assert!(world.bevy_world().get::<Pressed>(pressed).is_some(), ":active while pressed");
        assert!(world.bevy_world().get::<Pressed>(not).is_none(), "the innermost alone");
        world.bevy_world_mut().trigger(PointerRelease {
            entity: on,
            pointer: pointer(),
            button: PointerButton::Primary,
            hit,
        });
        frames(&mut world, 1);
        assert!(world.bevy_world().get::<Pressed>(pressed).is_none());
    }
    let _ = std::fs::remove_dir_all(folder);
}

/// What a sheet gives an element is read as it says: a name, a file, none.
#[test]
fn a_sound_is_read_as_a_name_a_file_or_none() {
    let read = |css: &str| {
        let mut input = ParserInput::new(css);
        let mut parser = Parser::new(&mut input);
        match parse_sound(&mut parser) {
            Ok(PropertyValue::Value(value)) => value.downcast_value_ref::<UiSound>().cloned(),
            _ => None,
        }
    };
    assert_eq!(read("tap"), Some(UiSound::Named("tap".into())));
    assert_eq!(read("None"), Some(UiSound::None));
    assert_eq!(read("url(\"ui/tap.ogg\")"), Some(UiSound::File("ui/tap.ogg".into())));
    assert_eq!(read("\"ui/tap.ogg\""), Some(UiSound::File("ui/tap.ogg".into())));
    assert_eq!(read("12px"), None);
    assert_eq!(UiSound::File("ui/tap.ogg".into()).to_string(), "url(\"ui/tap.ogg\")");
    // What the manual says keeps a pressed look off a disabled button, now that it is `:active`.
    assert_eq!(crate::ui::sheet::selector_problem("button:active:not(:disabled)", false), None);
}
