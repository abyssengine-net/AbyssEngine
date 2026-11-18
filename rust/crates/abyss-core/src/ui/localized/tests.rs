use bevy_ui::Node;
use bevy_ui::widget::Text;

use super::*;
use crate::localization::{Strings, Value, table_of};
use crate::ui::document::set_text;
use crate::world::{AbyssWorld, WorldSetup};

/// The C# tests' Menu table, as a file writes its identity.
const MENU: &str = "0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b";

/// A world in English and Russian, Menu's Play in both and its Coins in English alone.
fn localized() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let table = table_of(MENU).unwrap();
    let strings = |pairs: &[(u32, &str)]| {
        let mut strings = Strings::default();
        for &(entry, text) in pairs {
            strings.insert((table, entry), Value::Text(text.into()));
        }
        strings
    };
    let localization = world.localization().unwrap();
    localization.configure(&["en", "ru"], "en", true).unwrap();
    localization.set_strings("en", strings(&[(1, "Play"), (2, "{count} coins")])).unwrap();
    localization.set_strings("ru", strings(&[(1, "Играть")])).unwrap();
    world
}

fn play() -> LocalizedText {
    LocalizedText { table: MENU.into(), entry: 1, name: "Menu.Play".into() }
}

fn text(world: &mut AbyssWorld, element: Entity) -> String {
    world.bevy_world_mut().get::<Text>(element).unwrap().0.clone()
}

/// What a file keeps of an element's text.
fn kept(world: &mut AbyssWorld, element: Entity) -> String {
    let (id, ..) = world.component_lookup("Text").unwrap();
    let read = world.read_choices(element.to_bits(), id).unwrap();
    let json = read.iter().find(|(path, _)| path == "0").map(|(_, json)| json.clone()).unwrap();
    serde_json::from_str(&json).unwrap()
}

/// A localized text says its entry in the language in use, and again as it changes, while a file
/// keeps the words it was written as; words written over it are its own from then on and filled
/// over again; an entry no language has shows its name; while the game is not localized it says its
/// own words; and it says them again once it is no longer localized.
#[test]
fn a_localized_text_says_its_entry_in_the_language_in_use() {
    let mut world = localized();
    let element =
        world.bevy_world_mut().spawn((Node::default(), Text::new("Play now"), play())).id();
    world.update_bevy().unwrap();
    assert_eq!(text(&mut world, element), "Play");

    world.localization().unwrap().set_language("ru").unwrap();
    world.update_bevy().unwrap();
    assert_eq!(
        (text(&mut world, element), kept(&mut world, element)),
        ("Играть".into(), "Play now".into())
    );

    // Written over, as a scene loaded or the editor writes it.
    let (id, ..) = world.component_lookup("Text").unwrap();
    world.write_choice(element.to_bits(), id, "0", "\"Start\"").unwrap();
    world.update_bevy().unwrap();
    assert_eq!(
        (text(&mut world, element), kept(&mut world, element)),
        ("Играть".into(), "Start".into())
    );

    world.bevy_world_mut().get_mut::<LocalizedText>(element).unwrap().entry = 9;
    world.update_bevy().unwrap();
    assert_eq!(text(&mut world, element), "Menu.Play");

    world.bevy_world_mut().get_mut::<LocalizedText>(element).unwrap().entry = 1;
    world.localization().unwrap().configure(&[], "", true).unwrap();
    world.update_bevy().unwrap();
    assert_eq!(text(&mut world, element), "Start", "not localized");

    world.localization().unwrap().configure(&["en", "ru"], "en", true).unwrap();
    world.localization().unwrap().set_language("ru").unwrap();
    world.update_bevy().unwrap();
    world.bevy_world_mut().entity_mut(element).remove::<LocalizedText>();
    world.update_bevy().unwrap();
    assert_eq!(
        (text(&mut world, element), kept(&mut world, element)),
        ("Start".into(), "Start".into())
    );
    assert!(world.bevy_world_mut().get::<WrittenText>(element).is_none());
}

/// A text is filled again only as the language, the strings, its entry, its arguments or its words
/// change: a frame where none did writes nothing, so Bevy lays nothing out again.
#[test]
fn nothing_is_filled_in_a_frame_where_nothing_moved() {
    let mut world = localized();
    let element = world.bevy_world_mut().spawn((Node::default(), Text::new("Play"), play())).id();
    world.update_bevy().unwrap();
    let changed = |world: &mut AbyssWorld| {
        world.bevy_world_mut().entity(element).get_ref::<Text>().unwrap().last_changed()
    };
    let was = changed(&mut world);
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();
    assert_eq!(changed(&mut world), was);

    world.localization().unwrap().set_language("ru").unwrap();
    world.update_bevy().unwrap();
    assert_ne!(changed(&mut world), was);
}

/// Code localizes an element, filled at once with its arguments and again as they change; the words
/// it said are what it was written as; its text given by code is its own again; and an element with
/// no text is given one.
#[test]
fn code_localizes_an_element_with_arguments() {
    let mut world = localized();
    let bevy = world.bevy_world_mut();
    let element = bevy.spawn((Node::default(), Text::new("Gold"))).id();
    localize(
        bevy,
        element,
        MENU,
        2,
        "Menu.Coins",
        vec![("count".into(), "5".into(), crate::localization::Kind::Text)],
    )
    .unwrap();
    assert_eq!(bevy.get::<Text>(element).unwrap().0, "5 coins");
    localize(
        bevy,
        element,
        MENU,
        2,
        "Menu.Coins",
        vec![("count".into(), "7".into(), crate::localization::Kind::Text)],
    )
    .unwrap();
    assert_eq!(bevy.get::<Text>(element).unwrap().0, "7 coins");
    world.update_bevy().unwrap();
    assert_eq!(
        (text(&mut world, element), kept(&mut world, element)),
        ("7 coins".into(), "Gold".into())
    );

    let bevy = world.bevy_world_mut();
    set_text(bevy, element, "Silver").unwrap();
    bevy.flush();
    assert!(
        bevy.get::<LocalizedText>(element).is_none()
            && bevy.get::<LocalizedArguments>(element).is_none()
    );
    world.update_bevy().unwrap();
    assert_eq!(
        (text(&mut world, element), kept(&mut world, element)),
        ("Silver".into(), "Silver".into())
    );

    let bevy = world.bevy_world_mut();
    let bare = bevy.spawn(Node::default()).id();
    localize(bevy, bare, MENU, 1, "Menu.Play", Vec::new()).unwrap();
    assert_eq!(bevy.get::<Text>(bare).unwrap().0, "Play");
    assert!(
        localize(bevy, Entity::from_bits(u64::MAX >> 1), MENU, 1, "Menu.Play", Vec::new()).is_err()
    );
}

/// Arguments changed in the world, as a Rust plugin changes them, fill the text again.
#[test]
fn arguments_changed_in_the_world_fill_it_again() {
    let mut world = localized();
    let bevy = world.bevy_world_mut();
    let element = bevy.spawn((Node::default(), Text::new("Gold"))).id();
    localize(
        bevy,
        element,
        MENU,
        2,
        "Menu.Coins",
        vec![("count".into(), "5".into(), crate::localization::Kind::Text)],
    )
    .unwrap();
    world.update_bevy().unwrap();
    world.bevy_world_mut().get_mut::<LocalizedArguments>(element).unwrap().0 =
        vec![("count".into(), "9".into(), crate::localization::Kind::Text)];
    world.update_bevy().unwrap();
    assert_eq!(text(&mut world, element), "9 coins");
}
