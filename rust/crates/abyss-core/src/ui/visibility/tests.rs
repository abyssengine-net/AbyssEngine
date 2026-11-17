//! `visibility` stepping through a transition as on the web.

use bevy_camera::visibility::Visibility;
use bevy_ecs::prelude::*;
use bevy_ui::Node;

use super::*;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

/// Through a transition an element is shown the whole way where either end shows it, and at each
/// end as that end has it; between keyframes as well.
#[test]
fn visibility_shows_the_element_while_either_end_does() {
    let hiding = Steps(vec![(0.0, Visibility::Visible), (1.0, Visibility::Hidden)]);
    let times = [0.0, 0.01, 0.5, 0.99, 1.0];
    assert_eq!(
        times.map(|t| hiding.at(t)),
        [
            Visibility::Visible,
            Visibility::Visible,
            Visibility::Visible,
            Visibility::Visible,
            Visibility::Hidden
        ]
    );
    let showing = Steps(vec![(0.0, Visibility::Hidden), (1.0, Visibility::Inherited)]);
    assert_eq!(
        times.map(|t| showing.at(t)),
        [
            Visibility::Hidden,
            Visibility::Inherited,
            Visibility::Inherited,
            Visibility::Inherited,
            Visibility::Inherited
        ]
    );
    let keys = Steps(vec![
        (0.0, Visibility::Hidden),
        (0.5, Visibility::Hidden),
        (0.75, Visibility::Visible),
    ]);
    assert_eq!(
        [0.25, 0.5, 0.6, 0.9].map(|t| keys.at(t)),
        [Visibility::Hidden, Visibility::Hidden, Visibility::Visible, Visibility::Visible]
    );
    let curve = transition(None, ReflectValue::new(Visibility::Hidden));
    assert_eq!(
        curve.sample(0.5),
        Some(ReflectValue::new(Visibility::Inherited)),
        "from Bevy's default"
    );
    assert_eq!(curve.sample(1.0), Some(ReflectValue::new(Visibility::Hidden)));
}

/// A panel a sheet hides with a transition of its `visibility` is shown at once as it opens, and as
/// it closes is still shown until the transition ends, then hidden. Each frame is 10 ms.
#[test]
fn a_panel_closing_is_hidden_as_its_transition_ends() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-visibility-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(
        folder.join("ui/menu.css"),
        ".panel { visibility: hidden; transition: visibility 0.25s; }\n.panel.open { visibility: visible; }",
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(
        std::time::Duration::from_millis(10),
    ));
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let panel = bevy.spawn((Node::default(), UiClasses("panel".into()), ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    let seen = |world: &AbyssWorld| *world.bevy_world().get::<Visibility>(panel).unwrap();
    // The frames until `done`.
    let until = |world: &mut AbyssWorld, done: &dyn Fn(&AbyssWorld) -> bool| -> usize {
        for frame in 1..800 {
            world.update_bevy().unwrap();
            if done(world) {
                return frame;
            }
            std::thread::sleep(std::time::Duration::from_millis(1));
        }
        panic!("it never happened");
    };
    until(&mut world, &|world| seen(world) == Visibility::Hidden);

    world.bevy_world_mut().entity_mut(panel).insert(UiClasses("panel open".into()));
    assert!(until(&mut world, &|world| seen(world) != Visibility::Hidden) <= 3, "shown at once");
    // Its own transition run out, open.
    for _ in 0..40 {
        world.update_bevy().unwrap();
    }
    assert_eq!(seen(&world), Visibility::Visible);

    world.bevy_world_mut().entity_mut(panel).insert(UiClasses("panel".into()));
    let frames = until(&mut world, &|world| seen(world) == Visibility::Hidden);
    assert!((24..=30).contains(&frames), "hidden as its 250 ms end, after {frames} frames");
    let _ = std::fs::remove_dir_all(folder);
}
