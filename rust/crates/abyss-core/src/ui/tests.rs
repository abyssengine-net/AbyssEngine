//! Bevy's UI in every world with assets: laid out, its text drawn in Roboto, and its button pressed.

use bevy_asset::{AssetId, Assets};
use bevy_ecs::prelude::*;
use bevy_text::Font;
use bevy_ui::{ComputedNode, Node, Val};

use crate::world::{AbyssWorld, WorldSetup};

fn world() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

/// A world with assets has Bevy's UI: a root and the element in it are laid out, the element taking
/// the size it is given, with no window and no renderer.
#[test]
fn an_element_is_laid_out_without_a_window() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn(Node { width: Val::Px(400.0), height: Val::Px(300.0), ..Node::default() }).id();
    let child = bevy
        .spawn((
            Node { width: Val::Px(120.0), height: Val::Px(40.0), ..Node::default() },
            ChildOf(root),
        ))
        .id();
    world.update_bevy().unwrap();
    world.update_bevy().unwrap();

    let bevy = world.bevy_world_mut();
    let size = bevy.get::<ComputedNode>(child).unwrap().size();
    assert_eq!((size.x, size.y), (120.0, 40.0));
}

/// The font an element that names none finds is Roboto, compiled into the engine.
#[test]
fn the_default_font_is_roboto() {
    let mut world = world();
    let fonts = world.bevy_world_mut().resource::<Assets<Font>>();
    let font = fonts.get(AssetId::<Font>::default()).expect("a default font");
    assert!(font.data.as_ref().len() > 400_000, "Roboto's variable font, not a subset");
}

/// What an element's layout, its text and its styles work out for themselves is computed - bevy_ui's,
/// bevy_text's and bevy_flair's, which make it again - and what a document sets is not.
#[test]
fn what_an_element_works_out_is_computed() {
    use crate::inspect::COMPONENT_IS_COMPUTED;

    let mut world = world();
    // Each element is given flair's components as it is made.
    let element =
        world.bevy_world_mut().spawn((Node::default(), bevy_ui::widget::Text::new("Play"))).id();
    let computed = |world: &mut AbyssWorld, name: &str| {
        let (id, ..) = world.component_lookup(name).unwrap();
        world.component_traits(id).unwrap() & COMPONENT_IS_COMPUTED != 0
    };
    for name in [
        "ComputedNode",
        "ComputedStackIndex",
        "UiGlobalTransform",
        "ComputedTextBlock",
        "TextLayoutInfo",
        "bevy_flair_style::components::StyleData",
        "bevy_flair_style::components::TypeName",
    ] {
        assert!(computed(&mut world, name), "{name} is worked out, not set");
    }
    // And one flair does not reflect, which only the element carrying it names.
    let flags = world
        .bevy_world()
        .get_entity(element)
        .unwrap()
        .archetype()
        .components()
        .iter()
        .copied()
        .find(|&id| {
            world.bevy_world().components().get_info(id).unwrap().name().to_string()
                == "bevy_flair_style::components::StyleFlags"
        })
        .expect("flair's flags on the element");
    assert!(world.component_traits(flags.index() as u32).unwrap() & COMPONENT_IS_COMPUTED != 0);
    for name in ["Node", "Text", "BackgroundColor", "UiClasses", "UiStyleSheets"] {
        assert!(!computed(&mut world, name), "{name} is somebody's to set");
    }
}

/// An element copied and put back - duplicated, pasted, its delete undone - is styled again as it is
/// made, flair giving it its type name afresh rather than being given the one it had, which it refuses.
#[test]
fn an_element_kept_and_put_back_is_styled_afresh() {
    let mut world = world();
    let bevy = world.bevy_world_mut();
    let element = bevy
        .spawn((
            Node::default(),
            bevy_ui::widget::Text::new("Play"),
            crate::ui::UiClasses("label".into()),
        ))
        .id();
    world.update_bevy().unwrap();

    let bevy = world.bevy_world_mut();
    let (kept, _) = crate::snapshot::Taken::keep(bevy, element).unwrap();
    let put = kept.put_back(bevy).unwrap();
    let (_, copy) = put[0];
    assert_ne!(copy, element);
    assert!(bevy.get::<bevy_flair::style::components::TypeName>(copy).is_some());
    assert_eq!(
        bevy.get::<crate::ui::UiClasses>(copy).map(|classes| classes.0.as_str()),
        Some("label")
    );
    world.update_bevy().unwrap();
}

/// The names a document writes its elements' components by: Bevy's short names where only one
/// type has them; and `Button` for the unstyled control, which a document's button is, though Bevy has an
/// older marker of the name.
#[test]
fn a_document_names_its_elements_components() {
    let mut world = world();
    let named = |world: &mut AbyssWorld, name: &str| {
        let (id, ..) = world.component_lookup(name).unwrap();
        world.component_name(id).unwrap()
    };
    for name in
        ["Node", "Text", "TextFont", "TextColor", "BackgroundColor", "BorderColor", "ImageNode"]
    {
        assert_eq!(named(&mut world, name), name);
    }
    assert_eq!(named(&mut world, "Button"), "Button", "the control, by its short name");
    let (control, ..) = world.component_lookup("bevy_ui_widgets::button::Button").unwrap();
    assert_eq!(world.component_lookup("Button").unwrap().0, control);
    assert_eq!(named(&mut world, "UiDocument"), "UiDocument");
}

mod documents {
    use bevy_camera::{Camera, Camera2d, Camera3d};
    use bevy_ecs::message::Messages;
    use bevy_ecs::prelude::*;
    use bevy_ecs::system::RunSystemOnce;
    use bevy_math::Vec2;
    use bevy_picking::pointer::{PointerAction, PointerButton, PointerInput};
    use bevy_ui::{GlobalZIndex, Node, UiScale, UiTargetCamera};

    use super::world;
    use crate::engine::EngineOwned;
    use crate::input::actions::{Devices, InputActions, InputGate};
    use crate::input::mouse_button;
    use crate::ui::{
        DocumentPart, DocumentRoot, POINTER, UiDocument, UiEvents, UiReference, document, expect,
        focus, focused, hide, pointer, set_text, show, text_of, ui_event_kind,
    };

    /// A tree of three elements, under an entity it was built beneath.
    fn tree(world: &mut World) -> (Entity, Entity, Entity, Entity) {
        let beneath = world.spawn_empty().id();
        let root = world.spawn((Node::default(), ChildOf(beneath))).id();
        let panel = world.spawn((Node::default(), ChildOf(root))).id();
        let button = world.spawn((Node::default(), bevy_ui_widgets::Button, ChildOf(panel))).id();
        (beneath, root, panel, button)
    }

    /// Shown, a document's root is taken out from under what it was built beneath, every entity of
    /// it is the document's, and it is ordered as its document says; hidden, all of it goes.
    #[test]
    fn a_document_shown_is_apart_from_the_scene() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let owner = bevy
            .spawn(UiDocument { document: [1, 2], sort_order: 7, ..UiDocument::default() })
            .id();
        let (beneath, root, panel, button) = tree(bevy);

        show(bevy, root, owner).unwrap();
        assert!(bevy.get::<ChildOf>(root).is_none());
        assert_eq!(bevy.get::<DocumentRoot>(root), Some(&DocumentRoot { owner, document: [1, 2] }));
        assert_eq!(bevy.get::<GlobalZIndex>(root).map(|z| z.0), Some(7));
        for part in [root, panel, button] {
            assert_eq!(bevy.get::<DocumentPart>(part), Some(&DocumentPart { root }));
        }
        assert!(bevy.get::<DocumentPart>(beneath).is_none());
        let gone = bevy.spawn_empty().id();
        bevy.entity_mut(gone).despawn();
        assert!(show(bevy, root, gone).is_err());

        assert!(!hide(bevy, panel), "only a root is hidden");
        assert!(hide(bevy, root));
        for part in [root, panel, button] {
            assert!(bevy.get_entity(part).is_err());
        }
    }

    /// A document is drawn by the camera its owner is; on anything else, by the game's last active
    /// camera, never the engine's own nor an inactive one; with none, it points at its owner and is
    /// drawn by nothing; and it goes when its owner does. Its order follows its owner's.
    #[test]
    fn a_document_is_drawn_by_the_camera_the_engine_names() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let holder = bevy.spawn(UiDocument::default()).id();
        let (_, root, _, _) = tree(bevy);
        show(bevy, root, holder).unwrap();

        bevy.run_system_once(document::place).unwrap();
        assert_eq!(bevy.get::<UiTargetCamera>(root).map(|t| t.0), Some(holder), "no camera at all");

        bevy.spawn((Camera3d::default(), Camera { order: 0, ..Camera::default() }));
        let second = bevy.spawn((Camera2d, Camera { order: 2, ..Camera::default() })).id();
        bevy.spawn((
            Camera3d::default(),
            Camera { order: 5, is_active: false, ..Camera::default() },
        ));
        bevy.spawn((Camera3d::default(), Camera { order: 9, ..Camera::default() }, EngineOwned));
        bevy.run_system_once(document::place).unwrap();
        assert_eq!(bevy.get::<UiTargetCamera>(root).map(|t| t.0), Some(second), "the game's last");

        let shown_on = bevy.spawn((Camera3d::default(), UiDocument::default())).id();
        let (_, on_camera, _, _) = tree(bevy);
        show(bevy, on_camera, shown_on).unwrap();
        bevy.entity_mut(holder).insert(UiDocument {
            document: [0, 0],
            sort_order: 3,
            ..UiDocument::default()
        });
        bevy.run_system_once(document::place).unwrap();
        assert_eq!(bevy.get::<UiTargetCamera>(on_camera).map(|t| t.0), Some(shown_on));
        assert_eq!(bevy.get::<GlobalZIndex>(root).map(|z| z.0), Some(3));

        bevy.entity_mut(holder).despawn();
        bevy.run_system_once(document::place).unwrap();
        assert!(bevy.get_entity(root).is_err(), "gone with its owner");
        assert!(bevy.get_entity(on_camera).is_ok());
    }

    /// What the game's code is asked to show: every UI Document and the root of the document shown
    /// for it, where one is; a root's elements, root first; and a document taken away as its
    /// component names another, as the component goes, and as its owner does.
    #[test]
    fn what_is_wanted_is_listed_and_what_is_not_goes() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let owner = bevy.spawn(UiDocument { document: [5, 6], ..UiDocument::default() }).id();
        let other = bevy.spawn(UiDocument::default()).id();
        let listed = |bevy: &mut World| {
            let mut found = crate::ui::wanted(bevy);
            found.sort_by_key(|wanted| wanted.owner);
            found
        };
        let empty = |owner: Entity, document: [u64; 2]| crate::ui::UiWanted {
            owner: owner.to_bits(),
            document,
            root: 0,
        };
        let sorted = |mut expected: Vec<crate::ui::UiWanted>| {
            expected.sort_by_key(|wanted| wanted.owner);
            expected
        };
        assert_eq!(listed(bevy), sorted(vec![empty(owner, [5, 6]), empty(other, [0, 0])]));

        let (_, root, panel, button) = tree(bevy);
        assert!(crate::ui::parts(bevy, root).is_empty(), "no document's yet");
        show(bevy, root, owner).unwrap();
        assert_eq!(
            listed(bevy),
            sorted(vec![
                crate::ui::UiWanted {
                    owner: owner.to_bits(),
                    document: [5, 6],
                    root: root.to_bits()
                },
                empty(other, [0, 0]),
            ])
        );
        assert_eq!(crate::ui::parts(bevy, root), [root, panel, button]);

        bevy.entity_mut(owner).insert(UiDocument { document: [7, 8], ..UiDocument::default() });
        assert!(listed(bevy).contains(&empty(owner, [7, 8])), "another document wanted");
        bevy.run_system_once(document::place).unwrap();
        assert!(bevy.get_entity(root).is_err(), "the one it named before goes");

        let (_, root, _, _) = tree(bevy);
        show(bevy, root, owner).unwrap();
        bevy.entity_mut(owner).remove::<UiDocument>();
        bevy.run_system_once(document::place).unwrap();
        assert!(bevy.get_entity(root).is_err(), "gone with the component");
    }

    /// What the gate gives the game moves, presses and lets go of the engine's pointer: moved where
    /// the cursor is in the game's picture, pressed and let go as each of its buttons is, scrolled
    /// by its wheel; canceled on the window and started again on the Game panel's image as the
    /// game is shown there; let go and canceled as the cursor leaves; and nothing while the game
    /// has no mouse.
    #[test]
    fn the_pointer_follows_what_the_game_has_of_the_mouse() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let frame = |bevy: &mut World, devices: Devices| -> Vec<String> {
            bevy.resource_mut::<InputActions>().advance(&devices, 0.1);
            bevy.resource_mut::<Messages<PointerInput>>().clear();
            bevy.run_system_once(pointer::feed).unwrap();
            bevy.resource::<Messages<PointerInput>>()
                .iter_current_update_messages()
                .inspect(|input| assert_eq!(input.pointer_id, POINTER))
                .map(|input| format!("{:?}", input.action))
                .collect()
        };
        let at = |x: f32, y: f32| Some(Vec2::new(x, y));

        // No window and no Game panel image: nothing to point at.
        assert!(frame(bevy, Devices { cursor: at(10.0, 20.0), ..Devices::default() }).is_empty());
        bevy.spawn((bevy_window::Window::default(), bevy_window::PrimaryWindow));

        let moved = frame(bevy, Devices { cursor: at(10.0, 20.0), ..Devices::default() });
        assert_eq!(moved, [format!("{:?}", PointerAction::Move { delta: Vec2::ZERO })]);
        let pressed = frame(
            bevy,
            Devices { cursor: at(12.0, 20.0), mouse: mouse_button::LEFT, ..Devices::default() },
        );
        assert_eq!(
            pressed,
            [
                format!("{:?}", PointerAction::Move { delta: Vec2::new(2.0, 0.0) }),
                format!("{:?}", PointerAction::Press(PointerButton::Primary)),
            ]
        );
        let scrolled = frame(
            bevy,
            Devices {
                cursor: at(12.0, 20.0),
                mouse: mouse_button::LEFT,
                scroll: Vec2::new(0.0, -1.0),
                ..Devices::default()
            },
        );
        assert!(
            matches!(scrolled.as_slice(), [one] if one.starts_with("Scroll") && one.contains("y: -1.0")),
            "{scrolled:?}"
        );
        let released = frame(
            bevy,
            Devices { cursor: at(12.0, 20.0), mouse: mouse_button::RIGHT, ..Devices::default() },
        );
        assert_eq!(
            released,
            [
                format!("{:?}", PointerAction::Press(PointerButton::Secondary)),
                format!("{:?}", PointerAction::Release(PointerButton::Primary)),
            ]
        );

        // The game shown in the Game panel's image from now on: what the pointer had on the window
        // is canceled, and it starts again on the image, the button held pressed there.
        crate::render::show_game_in(bevy, bevy_asset::Handle::default(), 1.0).unwrap();
        let moved_over = frame(
            bevy,
            Devices { cursor: at(12.0, 20.0), mouse: mouse_button::RIGHT, ..Devices::default() },
        );
        assert_eq!(
            moved_over,
            [
                format!("{:?}", PointerAction::Cancel),
                format!("{:?}", PointerAction::Move { delta: Vec2::ZERO }),
                format!("{:?}", PointerAction::Press(PointerButton::Secondary)),
            ]
        );
        let left = frame(bevy, Devices::default());
        assert_eq!(
            left,
            [
                format!("{:?}", PointerAction::Release(PointerButton::Secondary)),
                format!("{:?}", PointerAction::Cancel)
            ]
        );

        // The mouse not the game's: the gate gives it no cursor, and the pointer is not moved.
        bevy.resource_mut::<InputActions>()
            .set_gate(InputGate { keyboard_mouse: false, ..InputGate::default() });
        assert!(frame(bevy, Devices { cursor: at(30.0, 30.0), ..Devices::default() }).is_empty());
    }

    /// A click on a shown document's button is heard, once, for the game's code; one on a button of
    /// no document is not.
    #[test]
    fn a_click_on_a_document_is_heard() {
        let mut abyss = world();
        // Installed again, as a world that draws is given its renderer after its assets: once is
        // all it takes, and a click is still heard once.
        crate::ui::install(abyss.app_mut().unwrap());
        let bevy = abyss.bevy_world_mut();
        let owner = bevy.spawn(UiDocument::default()).id();
        let (_, root, _, button) = tree(bevy);
        show(bevy, root, owner).unwrap();
        let elsewhere = bevy.spawn((Node::default(), bevy_ui_widgets::Button)).id();

        bevy.trigger(bevy_ui_widgets::Activate { entity: button });
        bevy.trigger(bevy_ui_widgets::Activate { entity: elsewhere });
        let mut events = bevy.resource_mut::<UiEvents>();
        let heard: Vec<_> = events.take().iter().map(|event| (event.entity, event.kind)).collect();
        assert_eq!(heard, [(button.to_bits(), ui_event_kind::CLICKED)]);
        assert!(events.take().is_empty(), "taken once");
    }

    /// A press of the pointer's primary button on what is inside a document's button - its icon -
    /// is heard as the button's, once, as Bevy's press comes up to it; a press of the right button,
    /// one on a disabled button and one on a button of no document are not.
    #[test]
    fn a_press_inside_a_documents_button_is_the_buttons() {
        use bevy_picking::events::{Pointer, PointerPress};
        use bevy_picking::pointer::{Location, PointerButton, PointerId};

        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let owner = bevy.spawn(UiDocument::default()).id();
        let (_, root, panel, button) = tree(bevy);
        let icon = bevy.spawn((Node::default(), ChildOf(button))).id();
        let disabled = bevy
            .spawn((
                Node::default(),
                bevy_ui_widgets::Button,
                bevy_ui::InteractionDisabled,
                ChildOf(panel),
            ))
            .id();
        show(bevy, root, owner).unwrap();
        let elsewhere = bevy.spawn((Node::default(), bevy_ui_widgets::Button)).id();

        let target = bevy_camera::RenderTarget::Image(bevy_camera::ImageRenderTarget {
            handle: bevy_asset::Handle::default(),
            scale_factor: 1.0,
        })
        .normalize(None)
        .unwrap();
        for (on, with) in [
            (icon, PointerButton::Primary),
            (icon, PointerButton::Secondary),
            (disabled, PointerButton::Primary),
            (elsewhere, PointerButton::Primary),
        ] {
            let hit = bevy_picking::backend::HitData::new(on, 0.0, None, None);
            let location = Location { target: target.clone(), position: Vec2::ZERO };
            let pointer = Pointer::new(PointerId::Mouse, location);
            bevy.trigger(PointerPress { entity: on, pointer, button: with, hit, count: 1 });
        }

        let mut events = bevy.resource_mut::<UiEvents>();
        let heard: Vec<_> = events.take().iter().map(|event| (event.entity, event.kind)).collect();
        assert_eq!(heard, [(button.to_bits(), ui_event_kind::PRESSED)]);
    }

    /// Where a game's picture is in the tests below: the whole window, or the Game panel's image
    /// at a place in it and a scale of its own, as the editor shows a game.
    #[derive(Clone, Copy)]
    enum Shown {
        Window,
        Panel { min: Vec2, scale: f32 },
    }

    /// What a click heard: each event's element and kind, and whether it came as the button went
    /// down rather than as it was let go of.
    type Heard = Vec<(u64, u32, bool)>;

    /// Clicks with the mouse, as the game is given it, at `at` in the game's picture and then
    /// beside the button, in a world showing a document whose button is in the middle; what was
    /// heard each time, and whether the button was hovered as the pointer rested there.
    fn clicks(shown: Shown, pressed: u32) -> (Heard, Heard, u64, [bool; 2]) {
        let (mut abyss, button, min, size) = shown_button(shown);
        let mut click = |at: Vec2| -> (Heard, bool) {
            let mut windows = abyss
                .bevy_world_mut()
                .query_filtered::<&mut bevy_window::Window, With<bevy_window::PrimaryWindow>>();
            windows.single_mut(abyss.bevy_world_mut()).unwrap().set_cursor_position(Some(min + at));
            for _ in 0..3 {
                abyss.update_bevy().unwrap();
            }
            let hovered = abyss
                .bevy_world()
                .get::<bevy_picking::hover::Hovered>(button)
                .is_some_and(|hovered| hovered.0);
            let mut heard = Heard::new();
            for down in [true, false] {
                let bevy = abyss.bevy_world_mut();
                crate::input::actions::inject_mouse_button(bevy, pressed, down).unwrap();
                abyss.update_bevy().unwrap();
                abyss.update_bevy().unwrap();
                let mut events = abyss.bevy_world_mut().resource_mut::<UiEvents>();
                heard.extend(events.take().iter().map(|event| (event.entity, event.kind, down)));
            }
            (heard, hovered)
        };

        let (on, hovered_on) = click(size / 2.0);
        let (beside, hovered_beside) = click(Vec2::new(10.0, 10.0));
        (on, beside, button.to_bits(), [hovered_on, hovered_beside])
    }

    /// A world showing a document whose button, 300 by 120, is in the middle of the game's
    /// picture, shown as `shown` says; the button, and where the picture is in the window and how
    /// big, in logical pixels.
    fn shown_button(shown: Shown) -> (crate::world::AbyssWorld, Entity, Vec2, Vec2) {
        use bevy_ui::{AlignItems, JustifyContent, Val};

        let mut abyss = world();
        // What a world that draws has, which picking reads: an element is hit only where it is
        // visible, which this propagates.
        abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        let bevy = abyss.bevy_world_mut();
        bevy.resource_mut::<InputActions>().use_set(crate::input::actions::ActionSet::default());

        let window = bevy_window::Window::default();
        let window_size = Vec2::new(window.resolution.width(), window.resolution.height());
        bevy.spawn((window, bevy_window::PrimaryWindow));

        // The picture: its place in the window and its size there, in logical pixels, and the
        // camera drawing it sized as the renderer sizes one by its target, which a world that
        // does not draw leaves to whoever spawns one.
        let (min, size, scale) = match shown {
            Shown::Window => (Vec2::ZERO, window_size, 1.0),
            Shown::Panel { min, scale } => (min, Vec2::new(800.0, 450.0), scale),
        };
        let mut camera = Camera::default();
        camera.computed.target_info = Some(bevy_camera::RenderTargetInfo {
            physical_size: (size * scale).as_uvec2(),
            scale_factor: scale,
        });
        let camera = bevy.spawn((Camera2d, camera)).id();
        if let Shown::Panel { .. } = shown {
            let image = bevy
                .resource_mut::<bevy_asset::Assets<bevy_image::Image>>()
                .add(bevy_image::Image::default());
            crate::render::show_game_in(bevy, image.clone(), scale).unwrap();
            bevy.entity_mut(camera).insert(bevy_camera::RenderTarget::Image(
                bevy_camera::ImageRenderTarget { handle: image, scale_factor: scale },
            ));
            bevy.resource_mut::<InputActions>().set_gate(InputGate {
                picture: Some(crate::input::actions::GamePicture {
                    window: None,
                    min,
                    size,
                    game: size,
                }),
                cursor: false,
                ..InputGate::default()
            });
        }

        let owner = bevy.spawn(UiDocument::default()).id();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                justify_content: JustifyContent::Center,
                align_items: AlignItems::Center,
                ..Node::default()
            })
            .id();
        let button = bevy
            .spawn((
                Node { width: Val::Px(300.0), height: Val::Px(120.0), ..Node::default() },
                bevy_ui_widgets::Button,
                ChildOf(root),
            ))
            .id();
        show(bevy, root, owner).unwrap();
        (abyss, button, min, size)
    }

    /// A finger tapping a document's button, as a phone's player does: pressed as it touches and
    /// clicked as it lifts, a tap quick enough to touch and lift within one frame as one held for
    /// frames; and once the finger is gone the button is hovered no more, nothing being over it.
    #[test]
    fn a_finger_taps_a_documents_button_and_leaves_it_unhovered() {
        use bevy_input::touch::TouchPhase;

        let (mut abyss, button, _, size) = shown_button(Shown::Window);
        let middle = size / 2.0;
        // Laid out first, as a document is by the time a player can touch it.
        for _ in 0..3 {
            abyss.update_bevy().unwrap();
        }
        for held in [0, 3] {
            crate::input::actions::inject_touch(
                abyss.bevy_world_mut(),
                1,
                TouchPhase::Started,
                middle,
            );
            for _ in 0..held {
                abyss.update_bevy().unwrap();
            }
            let hovered = abyss
                .bevy_world()
                .get::<bevy_picking::hover::Hovered>(button)
                .is_some_and(|hovered| hovered.0);
            assert_eq!(hovered, held > 0, "held {held} frames: hovered while the finger is on it");
            crate::input::actions::inject_touch(
                abyss.bevy_world_mut(),
                1,
                TouchPhase::Ended,
                middle,
            );
            for _ in 0..4 {
                abyss.update_bevy().unwrap();
            }

            let mut events = abyss.bevy_world_mut().resource_mut::<UiEvents>();
            let heard: Vec<(u64, u32)> =
                events.take().iter().map(|event| (event.entity, event.kind)).collect();
            assert_eq!(
                heard,
                [
                    (button.to_bits(), ui_event_kind::PRESSED),
                    (button.to_bits(), ui_event_kind::CLICKED)
                ],
                "held {held} frames"
            );
            let hovered = abyss
                .bevy_world()
                .get::<bevy_picking::hover::Hovered>(button)
                .is_some_and(|hovered| hovered.0);
            assert!(!hovered, "held {held} frames: not hovered once the finger has gone");
        }
    }

    /// A click from the mouse, as the game is given it, goes all the way to a document's button: the
    /// engine's pointer, Bevy's picking over the laid-out element, and the button's `Activate`,
    /// heard for the game's code - pressed as the button goes down, before it is let go of, and
    /// clicked as it comes up. One beside the button is not. And the pointer resting on the button
    /// hovers it, which a sheet's `:hover` reads, and beside it does not.
    #[test]
    fn a_click_from_the_mouse_reaches_a_documents_button() {
        let (on, beside, button, hovered) = clicks(Shown::Window, mouse_button::LEFT);
        let heard =
            [(button, ui_event_kind::PRESSED, true), (button, ui_event_kind::CLICKED, false)];
        assert_eq!(on, heard, "on the button");
        assert!(beside.is_empty(), "beside it");
        assert_eq!(hovered, [true, false], "hovered on it, not beside it");
    }

    /// A right click and a middle one on a document's button press nothing: only the left button
    /// presses an element of a document, as a player expects, where Bevy's controls take any.
    #[test]
    fn only_the_left_button_presses_a_documents_button() {
        for pressed in [mouse_button::RIGHT, mouse_button::MIDDLE] {
            let (on, _, _, hovered) = clicks(Shown::Window, pressed);
            assert!(on.is_empty(), "{pressed}: not clicked");
            assert!(hovered[0], "though it was over it");
        }
    }

    /// A press and a release on two parts of one control - its label and the control around it, as
    /// a button that grows under the pointer moves its label from under a pointer held still - are
    /// the control's click, either way round: a button clicked, a checkbox flipped, once. Let go of
    /// beside the control, it is pressed and not clicked.
    #[test]
    fn a_press_and_a_release_on_two_parts_of_one_control_click_it() {
        use bevy_ui::Val;

        for checkbox in [false, true] {
            for (label_first, beside) in [(false, false), (true, false), (true, true)] {
                let (mut abyss, control, min, size) = shown_button(Shown::Window);
                let bevy = abyss.bevy_world_mut();
                if checkbox {
                    bevy.entity_mut(control)
                        .remove::<bevy_ui_widgets::Button>()
                        .insert(bevy_ui_widgets::Checkbox);
                }
                let label = bevy
                    .spawn((
                        Node { width: Val::Px(100.0), height: Val::Px(40.0), ..Node::default() },
                        ChildOf(control),
                    ))
                    .id();
                for _ in 0..3 {
                    abyss.update_bevy().unwrap();
                }

                // The control in the middle and its label at its top left, each as large as the
                // interface's scale draws it: in physical pixels, the window's at its scale of 1.
                let laid = |entity: Entity| {
                    abyss.bevy_world().get::<bevy_ui::ComputedNode>(entity).unwrap().size()
                };
                let (whole, part) = (laid(control), laid(label));
                let corner = min + (size - whole) / 2.0;
                let label = corner + part / 2.0;
                let around = corner + whole * Vec2::new(0.85, 0.8);
                let (down, up) = match (label_first, beside) {
                    (true, false) => (label, around),
                    (false, _) => (around, label),
                    (true, true) => (label, min + Vec2::new(10.0, 10.0)),
                };

                let mut heard = Vec::new();
                for (place, pressing) in [(down, true), (up, false)] {
                    let mut windows = abyss.bevy_world_mut().query_filtered::<
                        &mut bevy_window::Window,
                        With<bevy_window::PrimaryWindow>,
                    >();
                    windows
                        .single_mut(abyss.bevy_world_mut())
                        .unwrap()
                        .set_cursor_position(Some(place));
                    for _ in 0..3 {
                        abyss.update_bevy().unwrap();
                    }
                    crate::input::actions::inject_mouse_button(
                        abyss.bevy_world_mut(),
                        mouse_button::LEFT,
                        pressing,
                    )
                    .unwrap();
                    abyss.update_bevy().unwrap();
                    abyss.update_bevy().unwrap();
                    let mut events = abyss.bevy_world_mut().resource_mut::<UiEvents>();
                    heard.extend(events.take().iter().map(|event| event.kind));
                }

                let expected: &[u32] = match (checkbox, beside) {
                    (false, false) => &[ui_event_kind::PRESSED, ui_event_kind::CLICKED],
                    (false, true) => &[ui_event_kind::PRESSED],
                    (true, false) => &[ui_event_kind::TOGGLED],
                    (true, true) => &[],
                };
                assert_eq!(
                    heard, expected,
                    "checkbox {checkbox}, from the label first {label_first}, let go of beside {beside}"
                );
            }
        }
    }

    /// The engine's pointer is Bevy's mouse pointer, spawned once; where something spawned that
    /// already - Bevy's own input, brought in by a game's plugin - it is the one fed, and no second.
    #[test]
    fn bevys_mouse_pointer_is_spawned_once() {
        use bevy_picking::pointer::PointerId;

        let mice = |abyss: &mut crate::world::AbyssWorld| {
            let bevy = abyss.bevy_world_mut();
            let mut pointers = bevy.query::<&PointerId>();
            pointers.iter(bevy).filter(|pointer| **pointer == PointerId::Mouse).count()
        };

        let mut abyss = world();
        for _ in 0..3 {
            abyss.update_bevy().unwrap();
        }
        assert_eq!(mice(&mut abyss), 1, "spawned where there was none");

        let mut abyss = world();
        abyss.bevy_world_mut().spawn(PointerId::Mouse);
        for _ in 0..3 {
            abyss.update_bevy().unwrap();
        }
        assert_eq!(mice(&mut abyss), 1, "none more where there was one");
    }

    /// So does one in the editor's Game panel: the picture an image at a place in the window and at
    /// a scale of its own, the cursor measured in it.
    #[test]
    fn a_click_in_the_game_panel_reaches_a_documents_button() {
        let (on, beside, button, hovered) =
            clicks(Shown::Panel { min: Vec2::new(120.0, 80.0), scale: 1.25 }, mouse_button::LEFT);
        let heard =
            [(button, ui_event_kind::PRESSED, true), (button, ui_event_kind::CLICKED, false)];
        assert_eq!(on, heard, "on the button");
        assert!(beside.is_empty(), "beside it");
        assert_eq!(hovered, [true, false], "hovered on it, not beside it");
    }

    /// The interface is drawn at the reference resolution's scale: matching the height, a 4K screen
    /// draws it twice as big and 720p two thirds as big; matching the width, an ultrawide one by its
    /// width; between them, between on a logarithmic scale; and off, at one.
    #[test]
    fn the_interface_scales_with_the_screen() {
        let height = UiReference::default();
        assert_eq!(height.scale_for(Vec2::new(3840.0, 2160.0)), 2.0);
        assert!((height.scale_for(Vec2::new(1280.0, 720.0)) - 2.0 / 3.0).abs() < 1e-5);
        assert_eq!(
            height.scale_for(Vec2::new(3440.0, 1080.0)),
            1.0,
            "an ultrawide screen has room at the sides"
        );

        let width = UiReference { match_height: 0.0, ..UiReference::default() };
        assert!((width.scale_for(Vec2::new(3440.0, 1440.0)) - 3440.0 / 1920.0).abs() < 1e-5);
        let between = UiReference { match_height: 0.5, ..UiReference::default() };
        assert!(
            (between.scale_for(Vec2::new(3840.0, 540.0)) - 1.0).abs() < 1e-5,
            "twice as wide, half as high"
        );
        assert_eq!(
            UiReference { on: false, ..UiReference::default() }
                .scale_for(Vec2::new(3840.0, 2160.0)),
            1.0
        );
        assert_eq!(height.scale_for(Vec2::ZERO), 1.0);

        // With no document shown there is nothing to measure, and the scale is one.
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        bevy.resource_mut::<UiScale>().0 = 3.0;
        bevy.run_system_once(pointer::scale).unwrap();
        assert_eq!(bevy.resource::<UiScale>().0, 1.0);
    }

    /// An instance asked for as a document is shown in the frame it is built, before Bevy draws it
    /// as anything else; one not built yet waits; one forgotten, or whose owner is gone, is not
    /// shown and not kept; and everything is forgotten at once.
    #[test]
    fn an_instance_expected_is_shown_as_it_is_built() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let owner = bevy.spawn(UiDocument::default()).id();
        let adopt = |bevy: &mut World| bevy.run_system_once(document::adopt).unwrap();
        let expected = |bevy: &World| bevy.resource::<document::Expected>().len();

        // Reserved as an instance's top is, and spawned at as its build spawns it.
        let root = bevy.entity_allocator().alloc_many(1).next().unwrap();
        expect(bevy, Some(root), Some(owner));
        adopt(bevy);
        assert_eq!(expected(bevy), 1, "not built yet");
        bevy.spawn_empty_at(root).unwrap().insert(Node::default());
        adopt(bevy);
        assert_eq!(bevy.get::<DocumentRoot>(root).map(|shown| shown.owner), Some(owner));
        assert_eq!(expected(bevy), 0);

        let forgotten = bevy.spawn(Node::default()).id();
        expect(bevy, Some(forgotten), Some(owner));
        expect(bevy, Some(forgotten), None);
        adopt(bevy);
        assert!(bevy.get::<DocumentRoot>(forgotten).is_none());

        let orphan = bevy.spawn(Node::default()).id();
        let gone = bevy.spawn_empty().id();
        bevy.despawn(gone);
        expect(bevy, Some(orphan), Some(gone));
        adopt(bevy);
        assert!(bevy.get::<DocumentRoot>(orphan).is_none());
        assert_eq!(expected(bevy), 0, "let go of");

        expect(bevy, Some(orphan), Some(owner));
        expect(bevy, Some(forgotten), Some(owner));
        expect(bevy, None, None);
        assert_eq!(expected(bevy), 0, "all at once");
    }

    /// An element's text is read and written, one with none given some, and the text it says
    /// already no change.
    #[test]
    fn an_element_s_text_is_read_and_written() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let element = bevy.spawn(Node::default()).id();
        assert_eq!(text_of(bevy, element).unwrap(), None);
        set_text(bevy, element, "New Game").unwrap();
        assert_eq!(text_of(bevy, element).unwrap().as_deref(), Some("New Game"));
        set_text(bevy, element, "Continue").unwrap();
        assert_eq!(text_of(bevy, element).unwrap().as_deref(), Some("Continue"));

        // The text it says already is no change, so Bevy lays nothing out again.
        let changed = |bevy: &World| {
            bevy.entity(element).get_ref::<bevy_ui::widget::Text>().unwrap().last_changed()
        };
        let was = changed(bevy);
        bevy.increment_change_tick();
        set_text(bevy, element, "Continue").unwrap();
        assert_eq!(changed(bevy), was, "the same text");
        set_text(bevy, element, "Quit").unwrap();
        assert_ne!(changed(bevy), was, "another");

        let gone = bevy.spawn_empty().id();
        bevy.entity_mut(gone).despawn();
        assert!(text_of(bevy, gone).is_err());
        assert!(set_text(bevy, gone, "x").is_err());
    }

    /// The interface's focus is let go of while the game has no keyboard.
    #[test]
    fn the_focus_is_let_go_of_without_the_keyboard() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let element = bevy.spawn(Node::default()).id();
        bevy.insert_resource(bevy_input_focus::InputFocus::from_entity(element));
        bevy.run_system_once(pointer::unfocus).unwrap();
        assert_eq!(
            bevy.resource::<bevy_input_focus::InputFocus>().get(),
            Some(element),
            "the game's keyboard"
        );
        bevy.resource_mut::<InputActions>()
            .set_gate(InputGate { keyboard_mouse: false, ..InputGate::default() });
        bevy.run_system_once(pointer::unfocus).unwrap();
        assert_eq!(bevy.resource::<bevy_input_focus::InputFocus>().get(), None);
    }

    /// An element given the focus has it, as the world says; one that is gone is refused, and the
    /// focus stays where it was.
    #[test]
    fn an_element_is_given_the_focus() {
        let mut abyss = world();
        let bevy = abyss.bevy_world_mut();
        let first = bevy.spawn(Node::default()).id();
        let second = bevy.spawn(Node::default()).id();
        assert_eq!(focused(bevy), None);

        focus(bevy, first).unwrap();
        assert_eq!(focused(bevy), Some(first));
        focus(bevy, second).unwrap();
        assert_eq!(focused(bevy), Some(second));

        bevy.despawn(first);
        assert!(matches!(focus(bevy, first), Err(crate::AbyssError::EntityNotFound(_))));
        assert_eq!(focused(bevy), Some(second));
    }
}

/// A scene writes a UI element's image where a load would not give it as it is: none is what a load
/// gives, one of the engine's shapes is not.
#[test]
fn an_elements_image_is_written_where_a_load_does_not_give_it() {
    use bevy_ui::widget::ImageNode;

    let root = std::env::temp_dir().join(format!("abyss-ui-image-given-{}", std::process::id()));
    std::fs::create_dir_all(&root).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let (node, ..) = world.component_lookup("ImageNode").unwrap();
    let at = world.component_choices(node).unwrap().iter().position(|c| c.path == "image").unwrap();
    let bits = world.bevy_world_mut().spawn(ImageNode::default()).id().to_bits();
    let same = |world: &mut AbyssWorld| world.given(bits, &[node], &[node]).unwrap()[0].choices[at];

    assert!(same(&mut world), "none, as a load gives it");
    world.write_choice(bits, node, "image", r#"{"shape":"Circle"}"#).unwrap();
    assert!(!same(&mut world), "a shape, which a load does not give");
}

/// A UI element's image is one of its choices, kept as a sprite's is: one of the engine's shapes by
/// its name, a file by its identity and its path, and none as `null`; written whole, an element
/// given an `ImageNode` where it had none, and what names no image refused.
#[test]
fn an_elements_image_is_one_of_its_choices() {
    use crate::asset::index::{AssetIndex, FileId};
    use bevy_ui::widget::ImageNode;

    let root = std::env::temp_dir().join(format!("abyss-ui-image-{}", std::process::id()));
    std::fs::create_dir_all(root.join("ui")).unwrap();
    std::fs::write(
        root.join("ui").join("logo.png"),
        include_bytes!("../../../../../assets/textures/checker.png"),
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let logo = FileId([9; 16]);
    let mut index = AssetIndex::default();
    index.insert(logo, "ui/logo.png");
    world.use_asset_index(index);

    let (node, ..) = world.component_lookup("ImageNode").unwrap();
    let choices = world.component_choices(node).unwrap();
    let last = choices.last().unwrap();
    assert_eq!((last.path.as_str(), last.variants.len()), ("image", 0));

    let entity = world.bevy_world_mut().spawn(ImageNode::default()).id();
    let bits = entity.to_bits();
    let image = |world: &AbyssWorld| {
        let read = world.read_choices(bits, node).unwrap();
        read.iter().find(|(path, _)| path == "image").map(|(_, json)| json.clone())
    };
    assert_eq!(image(&world).as_deref(), Some("null"), "none");

    world.write_choice(bits, node, "image", r#"{"shape":"Circle"}"#).unwrap();
    assert_eq!(image(&world).as_deref(), Some(r#"{"shape":"Circle"}"#));

    world
        .write_choice(
            bits,
            node,
            "image",
            &format!(r#"{{"image":"old/logo.png","guid":"{}"}}"#, logo.text()),
        )
        .unwrap();
    let read: serde_json::Value = serde_json::from_str(&image(&world).unwrap()).unwrap();
    assert_eq!(read, serde_json::json!({ "image": "ui/logo.png", "guid": logo.text() }));

    // The rest of the element kept; and one with no image yet given one.
    world.bevy_world_mut().get_mut::<ImageNode>(entity).unwrap().flip_x = true;
    world.write_choice(bits, node, "image", "null").unwrap();
    assert_eq!(image(&world).as_deref(), Some("null"));
    assert!(world.bevy_world().get::<ImageNode>(entity).unwrap().flip_x);
    let bare = world.bevy_world_mut().spawn(Node::default()).id();
    crate::ui::image::choose_image(
        world.bevy_world_mut(),
        &mut crate::asset::AssetRegistry::default(),
        bare,
        "null",
    )
    .unwrap();
    assert!(world.bevy_world().get::<ImageNode>(bare).is_some());

    for refused in [r#"{"shape":"Star"}"#, "{}", "42", "not json"] {
        assert!(
            matches!(
                world.write_choice(bits, node, "image", refused),
                Err(crate::AbyssError::InvalidChoice(_))
            ),
            "{refused}"
        );
    }

    let gone = world.bevy_world_mut().spawn(Node::default()).id();
    world.bevy_world_mut().despawn(gone);
    assert!(matches!(
        crate::ui::image::choose_image(
            world.bevy_world_mut(),
            &mut crate::asset::AssetRegistry::default(),
            gone,
            "null",
        ),
        Err(crate::AbyssError::EntityNotFound(_))
    ));

    let _ = std::fs::remove_dir_all(&root);
}

/// Stylesheets on a world's interface: read from files and applied by bevy_flair.
mod styles {
    use bevy_camera::visibility::Visibility;
    use bevy_color::Alpha;
    use bevy_color::Color;
    use bevy_ecs::prelude::*;
    use bevy_flair::style::components::{ClassList, RawInlineStyle, Styled};
    use bevy_text::TextColor;
    use bevy_ui::widget::{ImageNode, Text};
    use bevy_ui::{BackgroundColor, Node, Outline, Pressed, Val};

    use crate::ui::{DocumentRoot, UiClasses, UiDocument, UiInline, UiStyleSheets, show, style};
    use crate::world::{AbyssWorld, WorldSetup};

    const YELLOW: Color = Color::srgb(1.0, 1.0, 0.0);
    const RED: Color = Color::srgb(1.0, 0.0, 0.0);
    const BLUE: Color = Color::srgb(0.0, 0.0, 1.0);

    /// A folder of the project's named `name` with the files given, and a world reading from it.
    fn project(name: &str, files: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
        let root =
            std::env::temp_dir().join(format!("abyss-ui-styles-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        for (path, text) in files {
            let file = root.join(path);
            std::fs::create_dir_all(file.parent().unwrap()).unwrap();
            std::fs::write(file, text).unwrap();
        }
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
        // Its plugins finished, as a world's first frame finishes them, before anything is read.
        world.update_bevy().unwrap();
        (world, root)
    }

    /// Frames until `done`, or panics.
    fn until(world: &mut AbyssWorld, done: impl Fn(&World) -> bool) {
        for _ in 0..500 {
            world.update_bevy().unwrap();
            if done(world.bevy_world()) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    }

    /// A sheet read from the project's folder styles the elements under the root that names it,
    /// by their classes.
    #[test]
    fn a_sheet_styles_an_element_by_its_class() {
        let (mut world, root) = project("class", &[("ui/menu.css", ".wide { width: 50px; }")]);
        let bevy = world.bevy_world_mut();
        let sheet = bevy.resource::<bevy_asset::AssetServer>().load("ui/menu.css");
        let top = bevy.spawn((Node::default(), Styled::StyleSheet(sheet))).id();
        let wide = bevy.spawn((Node::default(), ClassList::new("wide"), ChildOf(top))).id();
        let plain = bevy.spawn((Node::default(), ChildOf(top))).id();

        until(&mut world, |bevy| bevy.get::<Node>(wide).unwrap().width == Val::Px(50.0));
        assert_eq!(world.bevy_world().get::<Node>(plain).unwrap().width, Val::Auto);
        let _ = std::fs::remove_dir_all(root);
    }

    /// A document shown under `root` by its own entity, with the sheets at `sheets`.
    fn shown(world: &mut AbyssWorld, root: Entity, sheets: &[&str]) {
        let bevy = world.bevy_world_mut();
        let sheets = sheets.iter().map(|path| (*path).to_owned()).collect();
        bevy.entity_mut(root).insert(UiStyleSheets { sheets });
        let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
    }

    /// Whether the document under `root` is styled by the sheet made for it.
    fn composed(root: Entity) -> impl Fn(&World) -> bool {
        move |bevy| matches!(bevy.get::<Styled>(root), Some(Styled::StyleSheet(_)))
    }

    /// A document's sheet reads the screen's safe area as the variables of its top, and a web page's
    /// `env()` of it as the same; and reads it again as it moves, the phone turned: upright, the
    /// notch at the top, then on its side, the notch at the left; and as a view of the game's own
    /// covers more of it, a banner ad at the top, and lets it go.
    #[test]
    fn a_documents_sheet_reads_the_safe_area() {
        let (mut world, folder) = project(
            "safe",
            &[(
                "ui/menu.css",
                ".bar { padding-top: var(--safe-area-inset-top); padding-left: env(safe-area-inset-left); }",
            )],
        );
        let upright = crate::display::SafeArea { top: 47.0, right: 0.0, bottom: 34.0, left: 0.0 };
        world.bevy_world_mut().insert_resource(upright);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let bar = bevy.spawn((Node::default(), UiClasses("bar".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        let padded = |top: f32, left: f32| {
            move |bevy: &World| {
                let padding = bevy.get::<Node>(bar).unwrap().padding;
                padding.top == Val::Px(top) && padding.left == Val::Px(left)
            }
        };
        until(&mut world, padded(47.0, 0.0));

        let sideways = crate::display::SafeArea { top: 0.0, right: 47.0, bottom: 21.0, left: 47.0 };
        world.bevy_world_mut().insert_resource(sideways);
        until(&mut world, padded(0.0, 47.0));

        let banner = crate::display::SafeArea { top: 50.0, right: 0.0, bottom: 0.0, left: 0.0 };
        crate::display::set_covered(world.bevy_world_mut(), "ads", banner);
        until(&mut world, padded(50.0, 47.0));
        crate::display::set_covered(
            world.bevy_world_mut(),
            "ads",
            crate::display::SafeArea::default(),
        );
        until(&mut world, padded(0.0, 47.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document is styled by a package's sheet as by one of the game's, read through its package by
    /// its path there; read again, the rule it says now is drawn.
    #[test]
    fn a_document_is_styled_by_a_packages_sheet() {
        let (mut world, folder) = project("package", &[("ui/own.css", "")]);
        let package = folder.join("acme.demo");
        std::fs::create_dir_all(package.join("assets").join("ui")).unwrap();
        let sheet = package.join("assets").join("ui").join("menu.css");
        std::fs::write(&sheet, ".tinted { background-color: red; }").unwrap();
        world.put_package("acme.demo", &package).unwrap();

        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let tinted = bevy
            .spawn((
                Node::default(),
                BackgroundColor(YELLOW),
                UiClasses("tinted".into()),
                ChildOf(root),
            ))
            .id();
        shown(&mut world, root, &["acme.demo://ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(tinted).unwrap().0 == RED);

        std::fs::write(&sheet, ".tinted { width: 10px; }").unwrap();
        crate::ui::style::reload(world.bevy_world(), "acme.demo://ui/menu.css");
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(tinted).unwrap().0 == YELLOW);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// An element's color, as its document gives it, is what it has again as a rule that changed it
    /// stops: a button pressed and let go of is yellow again, not without a color.
    #[test]
    fn an_element_has_its_own_value_again_as_a_rule_stops() {
        let (mut world, folder) =
            project("own", &[("ui/menu.css", ".button:active { background-color: red; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let button = bevy
            .spawn((
                Node::default(),
                BackgroundColor(YELLOW),
                UiClasses("button".into()),
                ChildOf(root),
            ))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));
        world.update_bevy().unwrap();
        assert_eq!(world.bevy_world().get::<BackgroundColor>(button).unwrap().0, YELLOW);

        world.bevy_world_mut().entity_mut(button).insert(Pressed);
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(button).unwrap().0 == RED);
        world.bevy_world_mut().entity_mut(button).remove::<Pressed>();
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(button).unwrap().0 == YELLOW);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What reading elements' own values takes of flair's properties is worked out as the first
    /// document is shown, and kept for every one shown after.
    #[test]
    fn what_reading_own_values_takes_is_worked_out_once() {
        let (mut world, folder) =
            project("reading", &[("ui/menu.css", ".button:active { background-color: red; }")]);
        let bevy = world.bevy_world_mut();
        let first = bevy.spawn(Node::default()).id();
        let second = bevy.spawn(Node::default()).id();
        shown(&mut world, first, &["ui/menu.css"]);
        let kept = world.bevy_world().resource::<crate::ui::style::StyleReading>().0.clone();
        shown(&mut world, second, &["ui/menu.css"]);
        let again = world.bevy_world().resource::<crate::ui::style::StyleReading>();
        assert!(std::sync::Arc::ptr_eq(&kept, &again.0), "the second document took the first's");
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What an element sets over its sheets ([`UiInline`]) is drawn over every rule that sets it, as a
    /// style attribute is - a hover's included - and said to be by the rules found for it; the rest
    /// of its own values stay beneath the rules, and a name flair does not know is passed over.
    #[test]
    fn what_an_element_sets_over_its_sheets_is_drawn_over_their_rules() {
        let (mut world, folder) = project(
            "inline",
            &[(
                "ui/menu.css",
                ".button { background-color: red; width: 50px; }\n.button:active { background-color: blue; }",
            )],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let node = Node { width: Val::Px(10.0), ..Node::default() };
        let button = bevy
            .spawn((
                node,
                BackgroundColor(YELLOW),
                UiClasses("button".into()),
                UiInline("background-color no-such-thing".into()),
                ChildOf(root),
            ))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(button).unwrap().width == Val::Px(50.0));
        world.update_bevy().unwrap();
        assert_eq!(world.bevy_world().get::<BackgroundColor>(button).unwrap().0, YELLOW);

        world.bevy_world_mut().entity_mut(button).insert(Pressed);
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(world.bevy_world().get::<BackgroundColor>(button).unwrap().0, YELLOW);

        let root_folder = folder.clone();
        let read = move |sheet: &str| std::fs::read_to_string(root_folder.join(sheet)).ok();
        let found = crate::ui::rules::of(world.bevy_world(), button, &read);
        let color = found.iter().find(|rule| rule.css == "background-color").unwrap();
        assert_eq!((color.overridden, color.selector.as_deref()), (true, Some(".button:active")));
        assert!(!found.iter().find(|rule| rule.css == "width").unwrap().overridden);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What the game's code sets on an element shown, as a template's card is given its icon as it
    /// is shown, is drawn through the first styling of it and through a rule that sets it after, as
    /// a browser's script setting an element's style is - not what its document gave it: its image
    /// and its place. The latest set is drawn, and a set of what is there already is no change.
    #[test]
    fn what_code_sets_on_an_element_shown_is_drawn_over_its_sheets() {
        let (mut world, folder) = project(
            "held",
            &[("ui/menu.css", ".icon { width: 20px; }\n.icon.lit { left: 50px; top: 50px; }")],
        );
        let pixel = |world: &mut AbyssWorld, red: u8| {
            let color = crate::asset::ImageColor::Srgb;
            world.create_image(1, 1, &[red, 0, 0, 255], color).unwrap()
        };
        let (placeholder, icon_image, later) =
            (pixel(&mut world, 1), pixel(&mut world, 2), pixel(&mut world, 3));
        let handle = |world: &AbyssWorld, id| world.assets().image(id).unwrap();

        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let icon = bevy.spawn((Node::default(), UiClasses("icon".into()), ChildOf(root))).id();
        let tip = bevy.spawn((Node::default(), ChildOf(root))).id();
        world.set_ui_image(icon.to_bits(), placeholder, None).unwrap();
        shown(&mut world, root, &["ui/menu.css"]);

        // Given its icon and its place as it is shown, before it is first styled: the inline style
        // holding them moves it to another table the first time, which the world's shape says.
        let shape = world.version();
        world.set_ui_image(icon.to_bits(), icon_image, Some([0.0, 0.0, 1.0, 1.0])).unwrap();
        assert_ne!(world.version(), shape);
        let shape = world.version();
        world.move_ui(icon.to_bits(), 7.0, 9.0).unwrap();
        assert_eq!(world.version(), shape);
        world.move_ui(tip.to_bits(), 1.0, 2.0).unwrap();
        assert_ne!(world.version(), shape);
        until(&mut world, |bevy| bevy.get::<Node>(icon).unwrap().width == Val::Px(20.0));
        world.update_bevy().unwrap();
        let drawn = |world: &AbyssWorld| {
            let node = world.bevy_world().get::<ImageNode>(icon).unwrap();
            let place = world.bevy_world().get::<Node>(icon).unwrap();
            (node.image.clone(), node.rect, place.left, place.top)
        };
        let region = Some(bevy_math::Rect::new(0.0, 0.0, 1.0, 1.0));
        let (seven, nine) = (Val::Px(7.0), Val::Px(9.0));
        assert_eq!(drawn(&world), (handle(&world, icon_image), region, seven, nine));

        world.bevy_world_mut().entity_mut(icon).insert(UiClasses("icon lit".into()));
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(drawn(&world), (handle(&world, icon_image), region, seven, nine));

        // The latest drawn, through the sheet read again, which styles it afresh.
        world.set_ui_image(icon.to_bits(), later, None).unwrap();
        let sheet = folder.join("ui").join("menu.css");
        std::fs::write(&sheet, ".icon { width: 30px; }\n.icon.lit { left: 50px; }").unwrap();
        crate::ui::style::reload(world.bevy_world(), "ui/menu.css");
        until(&mut world, |bevy| bevy.get::<Node>(icon).unwrap().width == Val::Px(30.0));
        world.update_bevy().unwrap();
        assert_eq!(drawn(&world), (handle(&world, later), None, seven, nine));
        let inline = |world: &AbyssWorld| {
            world.bevy_world().get::<RawInlineStyle>(icon).unwrap().style_block_id()
        };
        let before = inline(&world);
        world.set_ui_image(icon.to_bits(), later, None).unwrap();
        world.move_ui(icon.to_bits(), 7.0, 9.0).unwrap();
        assert_eq!(inline(&world), before);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A font the game's code gives an element, by its path, is drawn over its sheet's `font-family`,
    /// through a rule that sets it after; a font given again is no change.
    #[test]
    fn a_font_code_gives_an_element_is_drawn_over_its_sheets() {
        let (mut world, folder) = project(
            "font",
            &[(
                "ui/menu.css",
                "@font-face { font-family: \"Plain\"; src: url(\"/fonts/plain.ttf\"); }
.line { font-family: \"Plain\"; }
.line.lit { font-size: 30px; }",
            )],
        );
        std::fs::create_dir_all(folder.join("fonts")).unwrap();
        std::fs::write(folder.join("fonts").join("plain.ttf"), crate::ui::DEFAULT_FONT).unwrap();
        std::fs::write(folder.join("fonts").join("given.ttf"), crate::ui::DEFAULT_FONT).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let line = bevy
            .spawn((Node::default(), Text::new("Hi"), UiClasses("line".into()), ChildOf(root)))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        world.set_ui_font(line.to_bits(), "fonts/given.ttf").unwrap();
        let drawn_in = |world: &AbyssWorld| {
            let font = world.bevy_world().get::<bevy_text::TextFont>(line).unwrap();
            let bevy_text::FontSource::Handle(handle) = &font.font else {
                return None;
            };
            handle.path().map(|path| path.to_string())
        };
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(drawn_in(&world).as_deref(), Some("fonts/given.ttf"));

        world.bevy_world_mut().entity_mut(line).insert(UiClasses("line lit".into()));
        until(&mut world, |bevy| {
            bevy.get::<bevy_text::TextFont>(line).unwrap().font_size
                == bevy_text::FontSize::Px(30.0)
        });
        assert_eq!(drawn_in(&world).as_deref(), Some("fonts/given.ttf"));

        let inline = |world: &AbyssWorld| {
            world.bevy_world().get::<RawInlineStyle>(line).unwrap().style_block_id()
        };
        let before = inline(&world);
        world.set_ui_font(line.to_bits(), "fonts/given.ttf").unwrap();
        assert_eq!(inline(&world), before);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A world whose clock moves a tenth of a second a frame, for tweens, and a tween of `entity`'s
    /// `fields` to `to` over `seconds`, at an even pace; its id.
    fn tweened(
        world: &mut AbyssWorld,
        entity: Entity,
        fields: &[&str],
        to: &[f32],
        seconds: f32,
    ) -> u64 {
        use crate::tween::{Ease, TweenTiming};
        let bevy = world.bevy_world_mut();
        let step = std::time::Duration::from_millis(100);
        bevy.insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(step));
        let timing = TweenTiming {
            seconds,
            delay: 0.0,
            ease: Ease::Linear,
            loops: 1,
            ping_pong: false,
            unscaled: false,
        };
        let px = crate::model::animation::LengthUnit::Px;
        crate::tween::start(bevy, entity, fields, to, None, px, timing).unwrap()
    }

    /// A background's four parts, as a tween names them.
    const BACKGROUND: [&str; 4] =
        ["BackgroundColor.r", "BackgroundColor.g", "BackgroundColor.b", "BackgroundColor.a"];

    /// What a tween leaves of an element shown - where one that ended left it, and where one
    /// stopped was - is drawn over its sheets' rules, as a browser's script setting its style is:
    /// through a class that restyles it and the sheet read again, not put back to the rule's. Given
    /// back, one at a time, the rule that selects it now is drawn again, the rest still held.
    #[test]
    fn what_a_tween_leaves_of_an_element_is_drawn_over_its_sheets() {
        let sheet = ".bar { width: 100px; height: 10px; background-color: red; }
.bar.lit { width: 80px; height: 12px; background-color: blue; }";
        let (mut world, folder) = project("tweened", &[("ui/menu.css", sheet)]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let bar = bevy.spawn((Node::default(), UiClasses("bar".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(bar).unwrap().width == Val::Px(100.0));

        tweened(&mut world, bar, &["Node.width"], &[40.0], 0.3);
        tweened(&mut world, bar, &BACKGROUND, &[1.0, 1.0, 0.0, 1.0], 0.3);
        let tall = tweened(&mut world, bar, &["Node.height"], &[50.0], 1.0);
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert!(crate::tween::stop(world.bevy_world_mut(), tall, false));
        let drawn = |bevy: &World| {
            let node = bevy.get::<Node>(bar).unwrap();
            let color = bevy.get::<BackgroundColor>(bar).unwrap().0.to_srgba();
            (node.width, node.height, [color.red, color.green, color.blue].map(|part| part.round()))
        };
        let left = drawn(world.bevy_world());
        assert!(
            matches!(left.1, Val::Px(high) if high > 10.0 && high < 50.0),
            "stopped on its way: {left:?}"
        );
        assert_eq!((left.0, left.2), (Val::Px(40.0), [1.0, 1.0, 0.0]));

        world.bevy_world_mut().entity_mut(bar).insert(UiClasses("bar lit".into()));
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(drawn(world.bevy_world()), left, "a class restyled it");

        let again = format!("{sheet}\n.bar {{ min-height: 3px; }}");
        std::fs::write(folder.join("ui").join("menu.css"), again).unwrap();
        style::reload(world.bevy_world(), "ui/menu.css");
        until(&mut world, |bevy| bevy.get::<Node>(bar).unwrap().min_height == Val::Px(3.0));
        world.update_bevy().unwrap();
        assert_eq!(drawn(world.bevy_world()), left, "the sheet read again restyled it");

        style::clear(world.bevy_world_mut(), bar, &["Node.width"]).unwrap();
        until(&mut world, |bevy| bevy.get::<Node>(bar).unwrap().width == Val::Px(80.0));
        assert_eq!(drawn(world.bevy_world()).1, left.1, "its height is still held");
        style::clear(world.bevy_world_mut(), bar, &BACKGROUND).unwrap();
        style::clear(world.bevy_world_mut(), bar, &["Node.height"]).unwrap();
        until(&mut world, |bevy| drawn(bevy) == (Val::Px(80.0), Val::Px(12.0), [0.0, 0.0, 1.0]));
        assert!(world.bevy_world().get::<style::HeldStyle>(bar).is_none(), "nothing is held");

        assert!(matches!(
            style::clear(world.bevy_world_mut(), bar, &["Node.nothing"]),
            Err(crate::AbyssError::InvalidUiRequest(_))
        ));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What the game's code set of an element of a document with no sheet, which nothing styles,
    /// given back is what its document gave it at once; what it did not give back stays.
    #[test]
    fn what_is_given_back_in_a_document_with_no_sheet_is_its_documents() {
        let (mut world, folder) = project("unstyled", &[]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let node = Node { left: Val::Px(5.0), ..Node::default() };
        let bar = bevy.spawn((node, ChildOf(root))).id();
        shown(&mut world, root, &[]);
        world.update_bevy().unwrap();
        world.move_ui(bar.to_bits(), 12.0, 30.0).unwrap();
        world.update_bevy().unwrap();

        style::clear(world.bevy_world_mut(), bar, &["Node.left"]).unwrap();
        let node = world.bevy_world().get::<Node>(bar).unwrap();
        assert_eq!((node.left, node.top), (Val::Px(5.0), Val::Px(30.0)));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What a tween leaves where its element's sheet has a transition of it is drawn as the tween
    /// left it every frame after: not moved back to the rule's and over again, as the transition,
    /// which starts from what the sheet said last, would move it.
    #[test]
    fn a_sheets_transition_does_not_move_what_a_tween_left() {
        let sheet = ".bar { width: 100px; transition: width 0.5s; }";
        let (mut world, folder) = project("tween-transition", &[("ui/menu.css", sheet)]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let bar = bevy.spawn((Node::default(), UiClasses("bar".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(bar).unwrap().width == Val::Px(100.0));

        let id = tweened(&mut world, bar, &["Node.width"], &[40.0], 0.2);
        until(&mut world, |bevy| crate::tween::state(bevy, id) == crate::tween::TweenState::Done);
        for frame in 0..10 {
            world.update_bevy().unwrap();
            let width = world.bevy_world().get::<Node>(bar).unwrap().width;
            assert_eq!(width, Val::Px(40.0), "{frame} frames after it ended");
        }
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What a tween leaves of an element shown before its sheet first styles it is drawn over the
    /// rule that first styling gives it.
    #[test]
    fn what_a_tween_leaves_before_the_first_styling_is_drawn_over_it() {
        let (mut world, folder) =
            project("tween-first", &[("ui/menu.css", ".bar { width: 100px; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let bar = bevy.spawn((Node::default(), UiClasses("bar".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        tweened(&mut world, bar, &["Node.width"], &[40.0], 0.0);
        until(&mut world, composed(root));
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(world.bevy_world().get::<Node>(bar).unwrap().width, Val::Px(40.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A toggle that is a row holding its box and its label, turned on and off, restyles the box by
    /// the toggle's state, so the label is part of what is clicked and the box shows it.
    #[test]
    fn a_toggle_s_state_restyles_what_it_holds() {
        let (mut world, folder) = project(
            "checked",
            &[("ui/menu.css", ".toggle:checked > .box { background-color: red; }")],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let toggle = bevy
            .spawn((
                Node::default(),
                bevy_ui_widgets::Checkbox,
                UiClasses("toggle".into()),
                ChildOf(root),
            ))
            .id();
        let held = bevy
            .spawn((
                Node::default(),
                BackgroundColor(YELLOW),
                UiClasses("box".into()),
                ChildOf(toggle),
            ))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));

        world.bevy_world_mut().entity_mut(toggle).insert(bevy_ui::Checked);
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(held).unwrap().0 == RED);
        world.bevy_world_mut().entity_mut(toggle).remove::<bevy_ui::Checked>();
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(held).unwrap().0 == YELLOW);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// An outline a rule gives an element that has none, a ring for its state, goes as the rule
    /// stops: what it has beneath is an outline drawing nothing, not Bevy's white line.
    #[test]
    fn an_outline_a_rule_gave_goes_as_it_stops() {
        let (mut world, folder) = project(
            "outline",
            &[("ui/menu.css", ".button:active { outline-width: 3px; outline-color: red; }")],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let button = bevy.spawn((Node::default(), UiClasses("button".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));
        world.update_bevy().unwrap();

        world.bevy_world_mut().entity_mut(button).insert(Pressed);
        until(&mut world, |bevy| {
            bevy.get::<Outline>(button).is_some_and(|ring| ring.width == Val::Px(3.0))
        });
        world.bevy_world_mut().entity_mut(button).remove::<Pressed>();
        until(&mut world, |bevy| {
            bevy.get::<Outline>(button)
                .is_some_and(|ring| ring.width == Val::Px(0.0) && ring.color.alpha() == 0.0)
        });
        let _ = std::fs::remove_dir_all(folder);
    }

    /// Text its document leaves the color of as it starts takes the color a sheet gives what it is
    /// in; text its document colored keeps its own.
    #[test]
    fn text_takes_the_color_of_what_it_is_in_unless_its_document_gave_it_one() {
        let (mut world, folder) = project("inherit", &[("ui/menu.css", ".menu { color: red; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), UiClasses("menu".into()))).id();
        let plain = bevy.spawn((Text::new("plain"), ChildOf(root))).id();
        let blue = bevy.spawn((Text::new("blue"), TextColor(BLUE), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);

        until(&mut world, |bevy| bevy.get::<TextColor>(plain).unwrap().0 == RED);
        assert_eq!(world.bevy_world().get::<TextColor>(blue).unwrap().0, BLUE);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// Text that took its color from a rule on what it is in has the color it started with again
    /// as the rule stops.
    #[test]
    fn text_has_its_color_again_as_a_rule_on_what_it_is_in_stops() {
        let (mut world, folder) =
            project("inherit-stops", &[("ui/menu.css", ".menu:active { color: red; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), UiClasses("menu".into()))).id();
        let text = bevy.spawn((Text::new("plain"), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));

        world.bevy_world_mut().entity_mut(root).insert(Pressed);
        until(&mut world, |bevy| bevy.get::<TextColor>(text).unwrap().0 == RED);
        world.bevy_world_mut().entity_mut(root).remove::<Pressed>();
        until(&mut world, |bevy| bevy.get::<TextColor>(text).unwrap().0 == TextColor::default().0);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What a game's code sets on an element is left as it is while the rules that come and go set
    /// something else.
    #[test]
    fn a_value_set_from_code_stands_while_rules_set_others() {
        let (mut world, folder) =
            project("from-code", &[("ui/menu.css", ".b:active { background-color: red; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let button = bevy.spawn((Node::default(), UiClasses("b".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));
        world.update_bevy().unwrap();

        world.bevy_world_mut().get_mut::<Node>(button).unwrap().width = Val::Px(40.0);
        world.bevy_world_mut().entity_mut(button).insert(Pressed);
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(button).unwrap().0 == RED);
        world.bevy_world_mut().entity_mut(button).remove::<Pressed>();
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(button).unwrap().0 != RED);
        assert_eq!(world.bevy_world().get::<Node>(button).unwrap().width, Val::Px(40.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A sheet's own layers are above what a document gives its elements itself, as every layer of
    /// a sheet is above the engine's, which comes first.
    #[test]
    fn a_sheets_layers_are_above_an_elements_own_values() {
        let (mut world, folder) =
            project("layers", &[("ui/menu.css", "@layer look { .wide { width: 50px; } }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let node = Node { width: Val::Px(10.0), ..Node::default() };
        let child = bevy.spawn((node, UiClasses("wide".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(50.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A theme named before a world's first frame - as a game names it as it starts - is not read
    /// until a frame runs, when flair's loader is there, and then styles what is shown.
    #[test]
    fn a_theme_named_before_the_first_frame_is_read_in_one() {
        let root = std::env::temp_dir()
            .join(format!("abyss-ui-styles-{}-before-first", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(root.join("ui")).unwrap();
        std::fs::write(root.join("ui/theme.css"), ".a { width: 4px; }").unwrap();
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();

        world.set_ui_theme(r#"{"css":"ui/theme.css"}"#).unwrap();
        let server = world.bevy_world().resource::<bevy_asset::AssetServer>();
        assert!(server.get_handle::<bevy_flair::style::StyleSheet>("ui/theme.css").is_none());

        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("a".into()), ChildOf(top))).id();
        shown(&mut world, top, &[]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(4.0));
        let _ = std::fs::remove_dir_all(root);
    }

    /// The project's theme styles every document beneath its own sheets: what a document's sheet
    /// says as specifically is said over it, and the rest of it stands.
    #[test]
    fn the_theme_is_beneath_a_documents_own_sheets() {
        let (mut world, folder) = project(
            "theme",
            &[
                ("ui/theme.css", ".box { width: 10px; height: 10px; }"),
                ("ui/menu.css", ".box { width: 20px; }"),
            ],
        );
        world.set_ui_theme(r#"{"css":"ui/theme.css"}"#).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("box".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);

        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(20.0));
        assert_eq!(world.bevy_world().get::<Node>(child).unwrap().height, Val::Px(10.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document's sheets are kept among its top element's choices as files, each found by its
    /// identity where the asset index knows it - so a sheet moved since is still found - and by its
    /// path where it does not; and written back by where each is now.
    #[test]
    fn a_documents_sheets_are_a_choice_naming_files() {
        use crate::asset::index::{AssetIndex, FileId};

        let (mut world, folder) = project(
            "choice",
            &[("ui/menu.css", ".a { width: 3px; }"), ("ui/more.css", ".a { height: 4px; }")],
        );
        let menu = FileId([9; 16]);
        let mut index = AssetIndex::default();
        index.insert(menu, "ui/menu.css");
        world.use_asset_index(index);

        let (sheets, ..) = world.component_lookup("UiStyleSheets").unwrap();
        let choices = world.component_choices(sheets).unwrap();
        assert_eq!(
            choices.iter().map(|choice| choice.path.as_str()).collect::<Vec<_>>(),
            ["sheets"]
        );

        let root = world.bevy_world_mut().spawn(Node::default()).id();
        let bits = root.to_bits();
        world.bevy_world_mut().entity_mut(root).insert(UiStyleSheets::default());
        let read = |world: &AbyssWorld| {
            let read = world.read_choices(bits, sheets).unwrap();
            let json = read.into_iter().find(|(path, _)| path == "sheets").unwrap().1;
            serde_json::from_str::<serde_json::Value>(&json).unwrap()
        };
        assert_eq!(read(&world), serde_json::Value::Null, "none, as no list of numbers");

        let listed = format!(
            r#"[{{"css":"old/menu.css","guid":"{}"}},{{"css":"ui/more.css"}}]"#,
            menu.text()
        );
        world.write_choice(bits, sheets, "sheets", &listed).unwrap();
        assert_eq!(
            read(&world),
            serde_json::json!([{ "css": "ui/menu.css", "guid": menu.text() }, { "css": "ui/more.css" }])
        );
        assert!(world.write_choice(bits, sheets, "sheets", r#"{"css":"ui/menu.css"}"#).is_err());
        assert!(world.write_choice(bits, sheets, "sheets", r#"[{"guid":"nothing"}]"#).is_err());
        assert!(world.set_ui_theme("[]").is_err());
        world.write_choice(bits, sheets, "sheets", "null").unwrap();
        assert_eq!(read(&world), serde_json::Value::Null);
        assert!(world.bevy_world().get::<UiStyleSheets>(root).unwrap().sheets.is_empty());
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A built game reads a sheet out of its pack, as the editor packed it: no file in the folder;
    /// and from the folder again as the pack is taken away.
    #[test]
    fn a_sheet_is_read_out_of_a_pack() {
        use crate::asset::index::FileId;
        use crate::pack::{EntryKind, PackWriter};

        let (mut world, folder) = project(
            "packed",
            &[("ui/menu.css", ".a { width: 2px; }"), ("ui/other.css", ".b { height: 3px; }")],
        );
        let pack = folder.join("game.abypack");
        let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
        let css = b".a { width: 9px; }";
        writer.add(FileId([5; 16]), 0, EntryKind::StyleSheet, "ui/menu.css", css, &[]).unwrap();
        // Bytes of another kind are no sheet's, though they read as one: the folder's is read.
        let settings = b".b { height: 77px; }";
        writer.add(FileId([6; 16]), 0, EntryKind::Settings, "ui/other.css", settings, &[]).unwrap();
        writer.finish().unwrap();
        world.mount_pack(&pack).unwrap();

        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("a b".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css", "ui/other.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(9.0));
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().height == Val::Px(3.0));

        // Taken away, the pack is read no more: the sheet read again is the folder's.
        assert!(world.unmount_pack(&pack));
        style::reload(world.bevy_world(), "ui/menu.css");
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(2.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A built game reads the font a sheet's `@font-face` names out of its pack, as the file's own
    /// bytes, with no file in the folder: the text it styles is drawn in it.
    #[test]
    fn a_sheets_font_is_read_out_of_a_pack() {
        use bevy_text::{Font, FontSource, TextFont};

        use crate::asset::index::FileId;
        use crate::pack::{EntryKind, PackWriter};

        let css = "@font-face { font-family: \"Pixel\"; src: url(\"/fonts/pixel.ttf\"); }\n\
                   .a { font-family: \"Pixel\"; }";
        let (mut world, folder) = project("packed-font", &[("ui/menu.css", css)]);
        let pack = folder.join("game.abypack");
        let mut writer = PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
        writer
            .add(
                FileId([7; 16]),
                0,
                EntryKind::Font,
                "fonts/pixel.ttf",
                crate::ui::DEFAULT_FONT,
                &[],
            )
            .unwrap();
        writer.finish().unwrap();
        world.mount_pack(&pack).unwrap();

        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let text = bevy
            .spawn((Node::default(), Text::new("Play"), UiClasses("a".into()), ChildOf(root)))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| {
            let Some(TextFont { font: FontSource::Handle(font), .. }) = bevy.get::<TextFont>(text)
            else {
                return false;
            };
            font.path().is_some_and(|path| path.path().ends_with("fonts/pixel.ttf"))
                && bevy.resource::<bevy_asset::Assets<Font>>().contains(font.id())
        });
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document is hidden until its sheet is made, never seen unstyled - styled in the frame it is
    /// seen - and seen as it was then.
    #[test]
    fn a_document_is_hidden_until_its_sheet_is_made() {
        let (mut world, folder) = project("hidden", &[("ui/menu.css", ".a { width: 5px; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), Visibility::Visible)).id();
        let child = bevy.spawn((Node::default(), UiClasses("a".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        assert_eq!(world.bevy_world().get::<Visibility>(root), Some(&Visibility::Hidden));

        until(&mut world, |bevy| bevy.get::<Visibility>(root) != Some(&Visibility::Hidden));
        assert_eq!(world.bevy_world().get::<Visibility>(root), Some(&Visibility::Visible));
        assert_eq!(
            world.bevy_world().get::<Node>(child).unwrap().width,
            Val::Px(5.0),
            "styled as it is seen"
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document shown again - as its instance is built, then as the game's code makes its class -
    /// is seen once its sheet is made, whether it was made between or not, and keeps what its document
    /// gave it as its own, not what its sheet did.
    #[test]
    fn a_document_shown_again_is_seen_and_keeps_its_own_values() {
        let (mut world, folder) = project(
            "again-shown",
            &[("ui/menu.css", ".b { background-color: red; } .b:active { width: 7px; }")],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), Visibility::Visible)).id();
        let button = bevy
            .spawn((Node::default(), BackgroundColor(YELLOW), UiClasses("b".into()), ChildOf(root)))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        let owner = world.bevy_world().get::<DocumentRoot>(root).unwrap().owner;

        // Again before its sheet is made.
        show(world.bevy_world_mut(), root, owner).unwrap();
        until(&mut world, |bevy| bevy.get::<Visibility>(root) == Some(&Visibility::Visible));
        until(&mut world, |bevy| bevy.get::<BackgroundColor>(button).unwrap().0 == RED);

        // And after: what the sheet gave it is not taken for its own.
        show(world.bevy_world_mut(), root, owner).unwrap();
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(world.bevy_world().get::<Visibility>(root), Some(&Visibility::Visible));
        world.bevy_world_mut().entity_mut(button).insert(Pressed);
        until(&mut world, |bevy| bevy.get::<Node>(button).unwrap().width == Val::Px(7.0));
        world.bevy_world_mut().entity_mut(button).remove::<Pressed>();
        until(&mut world, |bevy| bevy.get::<Node>(button).unwrap().width == Val::Auto);
        assert_eq!(world.bevy_world().get::<BackgroundColor>(button).unwrap().0, RED);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// What no element of a document holds is not given to it by the engine: none of its elements
    /// is given flair's text decoration, which would ask, as the document is despawned, for what it
    /// brings to be taken from entities gone.
    #[test]
    fn what_no_element_holds_is_not_given_to_a_document() {
        let (mut world, folder) =
            project("decoration", &[("ui/menu.css", ".menu { color: red; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), UiClasses("menu".into()))).id();
        let text = bevy.spawn((Text::new("plain"), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<TextColor>(text).unwrap().0 == RED);
        for entity in [root, text] {
            assert!(
                world
                    .bevy_world()
                    .get::<bevy_flair::core::helper_components::TextDecoration>(entity)
                    .is_none()
            );
        }
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document with no sheet, and no theme, is left as its document gives it: never hidden, nor
    /// styled.
    #[test]
    fn a_document_with_no_sheet_is_left_alone() {
        let (mut world, folder) = project("none", &[]);
        let root = world.bevy_world_mut().spawn((Node::default(), Visibility::Visible)).id();
        shown(&mut world, root, &[]);
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        assert_eq!(world.bevy_world().get::<Visibility>(root), Some(&Visibility::Visible));
        assert!(matches!(world.bevy_world().get::<Styled>(root), Some(Styled::Inherited)));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// An element's classes given from code are what its sheet selects it by, and taken away, are
    /// not.
    #[test]
    fn classes_given_and_taken_away_are_what_a_sheet_selects() {
        let (mut world, folder) = project("given", &[("ui/menu.css", ".wide { width: 30px; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));

        world.bevy_world_mut().entity_mut(child).insert(UiClasses("tall wide".into()));
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(30.0));
        world.bevy_world_mut().entity_mut(child).remove::<UiClasses>();
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Auto);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A game's code adds, takes away and toggles an element's classes one at a time, and asks after
    /// one, leaving the others as they are; a name that is no class is refused.
    #[test]
    fn classes_are_changed_one_at_a_time() {
        use crate::ui::style::ClassChange::{Add, Has, Remove, Toggle};

        let (mut world, folder) = project("change", &[]);
        let element = world.bevy_world_mut().spawn(Node::default()).id();
        let bits = element.to_bits();
        let classes = |world: &AbyssWorld| {
            world.bevy_world().get::<UiClasses>(element).map(|held| held.0.clone())
        };

        assert!(!world.change_ui_class(bits, "wide", Has).unwrap());
        assert_eq!(classes(&world), None, "asked after, not given");
        assert!(!world.change_ui_class(bits, "wide", Remove).unwrap());
        assert_eq!(classes(&world), None);
        assert!(world.change_ui_class(bits, "wide", Add).unwrap());
        assert!(world.change_ui_class(bits, "tall", Add).unwrap());
        assert!(world.change_ui_class(bits, "tall", Add).unwrap());
        assert_eq!(classes(&world).as_deref(), Some("wide tall"));
        assert!(world.change_ui_class(bits, "wide", Has).unwrap());
        assert!(!world.change_ui_class(bits, "wid", Has).unwrap(), "a whole name");

        assert!(!world.change_ui_class(bits, "wide", Toggle).unwrap());
        assert_eq!(classes(&world).as_deref(), Some("tall"));
        assert!(world.change_ui_class(bits, "lit", Toggle).unwrap());
        assert_eq!(classes(&world).as_deref(), Some("tall lit"));
        assert!(!world.change_ui_class(bits, "tall", Remove).unwrap());
        assert_eq!(classes(&world).as_deref(), Some("lit"));

        for name in ["", "two words", "tab\tbed"] {
            assert!(matches!(
                world.change_ui_class(bits, name, Add),
                Err(crate::AbyssError::InvalidUiClass(_))
            ));
        }
        assert_eq!(classes(&world).as_deref(), Some("lit"));

        // Written apart by one space, however its document spaced them.
        world.bevy_world_mut().entity_mut(element).insert(UiClasses(" a   b ".into()));
        assert!(world.change_ui_class(bits, "c", Add).unwrap());
        assert_eq!(classes(&world).as_deref(), Some("a b c"));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A value a transition moves goes there over its time, and lands where the sheet says, not a
    /// frame short of it, and stays.
    #[test]
    fn a_transition_ends_where_it_was_going() {
        let (mut world, folder) = project(
            "transition",
            &[(
                "ui/menu.css",
                ".b { width: 10px; transition: width 0.2s; } .b.wide { width: 40px; }",
            )],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("b".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(10.0));

        world.bevy_world_mut().get_mut::<UiClasses>(child).unwrap().0 = "b wide".into();
        until(
            &mut world,
            |bevy| matches!(bevy.get::<Node>(child).unwrap().width, Val::Px(moving) if moving > 10.0 && moving < 40.0),
        );
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(40.0));
        for _ in 0..10 {
            world.update_bevy().unwrap();
        }
        assert_eq!(world.bevy_world().get::<Node>(child).unwrap().width, Val::Px(40.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document's sheets changed while it is shown, and the theme named after, restyle it: each
    /// sheet named now read, and what the earlier one alone said gone.
    #[test]
    fn sheets_and_a_theme_named_while_shown_restyle_it() {
        let (mut world, folder) = project(
            "renamed",
            &[
                ("ui/first.css", ".a { width: 5px; }"),
                ("ui/second.css", ".a { height: 6px; }"),
                ("ui/theme.css", ".a { min-width: 3px; }"),
            ],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("a".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/first.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(5.0));

        world.bevy_world_mut().get_mut::<UiStyleSheets>(root).unwrap().sheets =
            vec!["ui/second.css".into()];
        until(&mut world, |bevy| {
            let node = bevy.get::<Node>(child).unwrap();
            node.height == Val::Px(6.0) && node.width == Val::Auto
        });

        world.set_ui_theme(r#"{"css":"ui/theme.css"}"#).unwrap();
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().min_width == Val::Px(3.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A sheet saved again and read again restyles the documents it styles.
    #[test]
    fn a_sheet_read_again_restyles_its_documents() {
        let (mut world, folder) = project("again", &[("ui/menu.css", ".a { width: 5px; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), UiClasses("a".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(5.0));

        std::fs::write(folder.join("ui/menu.css"), ".a { width: 7px; }").unwrap();
        style::reload(world.bevy_world(), "ui/menu.css");
        until(&mut world, |bevy| bevy.get::<Node>(child).unwrap().width == Val::Px(7.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// Each element of a document shown is given what picking says the pointer is over it by, so a
    /// sheet's `:hover` reaches it.
    #[test]
    fn every_element_shown_can_be_hovered() {
        let (mut world, folder) = project("hover", &[]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let child = bevy.spawn((Node::default(), ChildOf(root))).id();
        shown(&mut world, root, &[]);
        for entity in [root, child] {
            assert!(world.bevy_world().get::<bevy_picking::hover::Hovered>(entity).is_some());
        }
        let _ = std::fs::remove_dir_all(folder);
    }

    /// In a language written right to left every element of a shown document is laid out right to
    /// left, a text aligned left aligned right and one centered as it is, and its top given the class
    /// `rtl`, by which a sheet keeps a part as it was; one with no sheets of its own is mirrored too;
    /// and back in English each is as it was.
    #[test]
    fn a_document_is_mirrored_in_a_language_written_right_to_left() {
        use bevy_text::{Justify, TextLayout};
        use bevy_ui::InlineDirection;

        let css = ".rtl .keep { direction: ltr; }";
        let (mut world, folder) = project("mirrored", &[("ui/menu.css", css)]);
        world.localization().unwrap().configure(&["en", "ar"], "en", true).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let row = bevy.spawn((Node::default(), ChildOf(root))).id();
        let kept = bevy.spawn((Node::default(), UiClasses("keep".into()), ChildOf(root))).id();
        let left = bevy
            .spawn((
                Node::default(),
                Text::new("a"),
                TextLayout::justify(Justify::Left),
                ChildOf(root),
            ))
            .id();
        let centered = bevy
            .spawn((
                Node::default(),
                Text::new("b"),
                TextLayout::justify(Justify::Center),
                ChildOf(root),
            ))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        let bare = world.bevy_world_mut().spawn(Node::default()).id();
        let bare_child = world.bevy_world_mut().spawn((Node::default(), ChildOf(bare))).id();
        shown(&mut world, bare, &[]);
        until(&mut world, composed(root));
        let direction = |bevy: &World, entity: Entity| bevy.get::<Node>(entity).unwrap().direction;
        let justify =
            |bevy: &World, entity: Entity| bevy.get::<TextLayout>(entity).unwrap().justify;
        let classes = |bevy: &World, entity: Entity| {
            bevy.get::<ClassList>(entity).is_some_and(|list| list.contains("rtl"))
        };
        assert_eq!(direction(world.bevy_world(), row), InlineDirection::Ltr);

        world.localization().unwrap().set_language("ar").unwrap();
        until(&mut world, |bevy| direction(bevy, row) == InlineDirection::Rtl);
        let bevy = world.bevy_world();
        assert_eq!(direction(bevy, root), InlineDirection::Rtl);
        assert_eq!(direction(bevy, kept), InlineDirection::Ltr, "a sheet keeps what it says");
        assert_eq!(
            (justify(bevy, left), justify(bevy, centered)),
            (Justify::Right, Justify::Center)
        );
        assert!(classes(bevy, root) && !classes(bevy, row));
        until(&mut world, |bevy| direction(bevy, bare_child) == InlineDirection::Rtl);

        world.localization().unwrap().set_language("en").unwrap();
        until(&mut world, |bevy| direction(bevy, row) == InlineDirection::Ltr);
        let bevy = world.bevy_world();
        assert_eq!(justify(bevy, left), Justify::Left);
        assert!(!classes(bevy, root));
        until(&mut world, |bevy| direction(bevy, bare_child) == InlineDirection::Ltr);

        // Pseudo RTL mirrors it whatever its language.
        world.localization().unwrap().set_pseudo_right_to_left(true);
        until(&mut world, |bevy| direction(bevy, row) == InlineDirection::Rtl);
        let _ = std::fs::remove_dir_all(folder);
    }

    /// In a language written right to left an element's own sides change places, as its document
    /// gave them: its left and right, margins and paddings, while its borders and rounded corners
    /// stay as drawn; and so do those its Inspector holds over its sheets, while a sheet's left stays
    /// left. A place the game's code put an element at stays where the code put it. Back in English
    /// each is as it was.
    #[test]
    fn an_elements_own_sides_are_mirrored_in_a_language_written_right_to_left() {
        use bevy_ui::{BorderRadius, UiRect, Val};

        let css = ".icon { margin-left: 3px; }";
        let (mut world, folder) = project("mirrored-sides", &[("ui/menu.css", css)]);
        world.localization().unwrap().configure(&["en", "ar"], "en", true).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let sided = bevy
            .spawn((
                Node {
                    left: Val::Px(5.0),
                    margin: UiRect { left: Val::Px(10.0), ..Default::default() },
                    padding: UiRect { right: Val::Px(4.0), ..Default::default() },
                    border: UiRect { left: Val::Px(2.0), ..Default::default() },
                    border_radius: BorderRadius {
                        top_left: Val::Px(6.0).into(),
                        ..Default::default()
                    },
                    ..Node::default()
                },
                ChildOf(root),
            ))
            .id();
        let icon = bevy
            .spawn((
                Node {
                    margin: UiRect { left: Val::Px(7.0), ..Default::default() },
                    ..Node::default()
                },
                UiClasses("icon".into()),
                crate::ui::UiInline("margin-left".into()),
                ChildOf(root),
            ))
            .id();
        let moved = bevy.spawn((Node::default(), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));
        let at = bevy_math::Vec2::new(20.0, 1.0);
        crate::ui::document::move_to(world.bevy_world_mut(), moved, at).unwrap();
        let node = |bevy: &World, entity: Entity| bevy.get::<Node>(entity).unwrap().clone();
        until(&mut world, |bevy| node(bevy, icon).margin.left == Val::Px(7.0));

        world.localization().unwrap().set_language("ar").unwrap();
        until(&mut world, |bevy| node(bevy, sided).margin.right == Val::Px(10.0));
        let now = node(world.bevy_world(), sided);
        assert_eq!((now.left, now.right), (Val::Auto, Val::Px(5.0)));
        assert_eq!(
            (now.margin.left, now.padding.left, now.padding.right),
            (Val::Px(0.0), Val::Px(4.0), Val::Px(0.0))
        );
        assert_eq!((now.border.left, now.border.right), (Val::Px(2.0), Val::Px(0.0)), "as drawn");
        assert_eq!(
            (now.border_radius.top_left, now.border_radius.top_right),
            (Val::Px(6.0).into(), bevy_ui::CornerRadius::from((Val::Px(0.0), Val::Px(0.0))))
        );
        until(&mut world, |bevy| node(bevy, icon).margin.right == Val::Px(7.0));
        assert_eq!(
            node(world.bevy_world(), icon).margin.left,
            Val::Px(3.0),
            "the sheet's left as it says"
        );
        assert_eq!(node(world.bevy_world(), moved).left, Val::Px(20.0), "where the code put it");

        world.localization().unwrap().set_language("en").unwrap();
        until(&mut world, |bevy| node(bevy, sided).margin.left == Val::Px(10.0));
        let now = node(world.bevy_world(), sided);
        assert_eq!(
            (now.left, now.right, now.border_radius.top_left),
            (Val::Px(5.0), Val::Auto, Val::Px(6.0).into())
        );
        until(&mut world, |bevy| node(bevy, icon).margin.left == Val::Px(7.0));
        assert_eq!(node(world.bevy_world(), icon).margin.right, Val::Px(0.0));
        assert_eq!(node(world.bevy_world(), moved).left, Val::Px(20.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A slider's thumb stays where its value is once its document's sheet is made, which is after
    /// the thumb was first placed; and goes where a new value is.
    #[test]
    fn a_sliders_thumb_stays_at_its_value_under_a_sheet() {
        use bevy_ui_widgets::{Slider, SliderThumb, SliderValue};

        let css = ".slider { width: 200px; height: 20px; } .handle { position: absolute; width: 20px; height: 20px; }";
        let (mut world, folder) = project("slider", &[("ui/menu.css", css)]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let slider = bevy
            .spawn((
                Node::default(),
                Slider::default(),
                SliderValue(0.8),
                UiClasses("slider".into()),
                ChildOf(root),
            ))
            .id();
        let thumb = bevy
            .spawn((Node::default(), SliderThumb, UiClasses("handle".into()), ChildOf(slider)))
            .id();
        shown(&mut world, root, &["ui/menu.css"]);
        until(&mut world, composed(root));
        for _ in 0..3 {
            world.update_bevy().unwrap();
        }
        let left = |bevy: &World| bevy.get::<Node>(thumb).unwrap().left;
        assert_eq!(left(world.bevy_world()), Val::Percent(80.0));

        world.bevy_world_mut().entity_mut(slider).insert(SliderValue(0.25));
        until(&mut world, |bevy| left(bevy) == Val::Percent(25.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A document is first styled once the font its sheet names is read, so its text is never seen
    /// a frame in the default font; one whose sheet names a font there is none of is styled anyway.
    #[test]
    fn a_document_is_styled_once_its_fonts_are_read() {
        use bevy_asset::AssetServer;

        let css = "@font-face { font-family: \"Own\"; src: url(\"../fonts/own.ttf\"); }\n.title { font-family: \"Own\"; }";
        let lost = "@font-face { font-family: \"Lost\"; src: url(\"/fonts/lost.ttf\"); }\n.title { font-family: \"Lost\"; }";
        let (mut world, folder) = project("fonts", &[("ui/menu.css", css), ("ui/lost.css", lost)]);
        std::fs::create_dir_all(folder.join("fonts")).unwrap();
        std::fs::write(folder.join("fonts/own.ttf"), crate::ui::DEFAULT_FONT).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        bevy.spawn((Text::new("a"), UiClasses("title".into()), ChildOf(root)));
        let other = bevy.spawn(Node::default()).id();
        bevy.spawn((Text::new("b"), UiClasses("title".into()), ChildOf(other)));
        shown(&mut world, root, &["ui/menu.css"]);
        shown(&mut world, other, &["ui/lost.css"]);
        for _ in 0..500 {
            world.update_bevy().unwrap();
            if composed(root)(world.bevy_world()) {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(1));
        }
        assert!(composed(root)(world.bevy_world()), "never styled");
        let bevy = world.bevy_world();
        let server = bevy.resource::<AssetServer>();
        let font = server.get_handle_untyped("fonts/own.ttf").expect("the sheet's font asked for");
        assert!(server.is_loaded(font.id()), "its font read before it was styled");
        until(&mut world, composed(other));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A sheet's logical sides follow the language, in the sheet a document names and in one it
    /// imports: `margin-inline-start` the left margin in English and the right one in Arabic. A
    /// physical side stays where it is, and a later rule of either kind overrides an earlier one, as
    /// on the web. Back in English each is as it was.
    #[test]
    fn a_sheets_logical_sides_follow_the_language() {
        use bevy_ui::Val;

        let base = ".row { padding-inline-end: 4px; }";
        let menu = "@import \"base.css\";
.icon { margin-inline-start: 10px; }
.icon.near { margin-left: 3px; }";
        let (mut world, folder) =
            project("logical", &[("ui/base.css", base), ("ui/menu.css", menu)]);
        world.localization().unwrap().configure(&["en", "ar"], "en", true).unwrap();
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn((Node::default(), UiClasses("row".into()))).id();
        let icon = bevy.spawn((Node::default(), UiClasses("icon".into()), ChildOf(root))).id();
        let near = bevy.spawn((Node::default(), UiClasses("icon near".into()), ChildOf(root))).id();
        shown(&mut world, root, &["ui/menu.css"]);
        let node = |bevy: &World, entity: Entity| bevy.get::<Node>(entity).unwrap().clone();
        until(&mut world, |bevy| node(bevy, icon).margin.left == Val::Px(10.0));
        let bevy = world.bevy_world();
        assert_eq!(node(bevy, root).padding.right, Val::Px(4.0), "the sheet it imports");
        assert_eq!(node(bevy, near).margin.left, Val::Px(3.0), "the later rule's left");

        world.localization().unwrap().set_language("ar").unwrap();
        until(&mut world, |bevy| node(bevy, icon).margin.right == Val::Px(10.0));
        let bevy = world.bevy_world();
        assert_eq!(node(bevy, icon).margin.left, Val::Px(0.0));
        assert_eq!(
            (node(bevy, root).padding.left, node(bevy, root).padding.right),
            (Val::Px(4.0), Val::Px(0.0))
        );
        assert_eq!(
            (node(bevy, near).margin.left, node(bevy, near).margin.right),
            (Val::Px(3.0), Val::Px(10.0))
        );
        // The Inspector finds the rule that set it in the sheet's own file, by its line.
        let root_folder = folder.clone();
        let read = move |sheet: &str| {
            crate::ui::logical::sheet_text(sheet, |file| {
                std::fs::read_to_string(root_folder.join(file)).ok()
            })
        };
        let ruled = crate::ui::rules::of(bevy, icon, &read);
        let margin = ruled.iter().find(|rule| rule.css == "margin-right").unwrap();
        assert_eq!(
            (margin.sheet.as_str(), margin.selector.as_deref(), margin.line),
            ("ui/menu.css", Some(".icon"), 2)
        );

        // The sheet saved, as the editor saves it, is read again as its twin too.
        let saved = menu.replace("10px", "12px");
        std::fs::write(folder.join("ui/menu.css"), saved).unwrap();
        crate::ui::style::reload(world.bevy_world(), "ui/menu.css");
        until(&mut world, |bevy| node(bevy, icon).margin.right == Val::Px(12.0));

        world.localization().unwrap().set_language("en").unwrap();
        until(&mut world, |bevy| node(bevy, icon).margin.left == Val::Px(12.0));
        let bevy = world.bevy_world();
        assert_eq!(node(bevy, icon).margin.right, Val::Px(0.0));
        assert_eq!(node(bevy, root).padding.right, Val::Px(4.0));
        let _ = std::fs::remove_dir_all(folder);
    }
}

/// A document's controls and moving between them: the UI map's Navigate, Submit and Cancel, by keys
/// and a gamepad; a toggle, a slider and a text field, heard as they change; and a modal document
/// holding the game.
mod controls {
    use bevy_camera::{Camera, Camera2d};
    use bevy_ecs::name::Name;
    use bevy_ecs::prelude::*;
    use bevy_input_focus::directional_navigation::DirectionalNavigationMap;
    use bevy_math::Vec2;
    use bevy_ui::{FlexDirection, Node, PositionType, Val};
    use bevy_ui_widgets::{Button, Checkbox, Slider, SliderStep, SliderThumb, SliderValue};
    use serde_json::json;

    use super::world;
    use crate::AbyssError;
    use crate::input::Key;
    use crate::input::actions::{
        ActionSet, InputActions, PadAxis, PadButton, inject_key, inject_pad, inject_pad_axis,
        inject_pad_button,
    };
    use crate::localization::system::SystemNumbers;
    use crate::ui::controls::{
        UiFocusFirst, UiNavigation, UiNumberContent, UiNumberField, UiTextContent, UiTextField,
        ValueKind, password_of, set_password, set_value, value_of,
    };
    use crate::ui::document::ui_event_kind;
    use crate::ui::keyboard::{PressKeepsField, ScreenKeyboard};
    use crate::ui::{UiDocument, UiEvents, focused, show, text_of};
    use crate::world::AbyssWorld;

    /// The Player map, on, and the UI map, off, as a game that says nothing has them: Navigate on
    /// the arrows, W, A, S and D, the pad's arrows and the left stick, Submit on Enter and South,
    /// Cancel on Escape and East.
    fn actions() -> ActionSet {
        let id = |n: u64| format!("{n:016x}");
        let file = json!({"abyssInput": 1, "maps": [
            {"id": id(1), "name": "Player", "priority": 0, "enabled": true, "actions": [
                {"id": id(2), "name": "Jump", "type": "Button", "bindings": [{"id": id(3), "key": "Space"}]},
            ]},
            {"id": id(4), "name": "UI", "priority": 10, "enabled": false, "actions": [
                {"id": id(5), "name": "Navigate", "type": "Vector2", "bindings": [
                    {"id": id(6), "composite": {"up": {"key": "ArrowUp"}, "down": {"key": "ArrowDown"}, "left": {"key": "ArrowLeft"}, "right": {"key": "ArrowRight"}}},
                    {"id": id(7), "stick": "DPad"},
                    {"id": id(8), "stick": "Left", "deadzone": 0.2},
                    {"id": id(15), "composite": {"up": {"key": "W"}, "down": {"key": "S"}, "left": {"key": "A"}, "right": {"key": "D"}}},
                ]},
                {"id": id(9), "name": "Submit", "type": "Button", "bindings": [{"id": id(10), "key": "Enter"}, {"id": id(11), "button": "South"}]},
                {"id": id(12), "name": "Cancel", "type": "Button", "bindings": [{"id": id(13), "key": "Escape"}, {"id": id(14), "button": "East"}]},
            ]},
        ]});
        ActionSet::parse(&file.to_string()).unwrap()
    }

    /// The elements of the menu below.
    struct Menu {
        root: Entity,
        play: Entity,
        music: Entity,
        volume: Entity,
        thumb: Entity,
        name: Entity,
    }

    fn menu(modal: bool, first: bool) -> (AbyssWorld, Menu) {
        menu_down(modal, first, Down::Guessed)
    }

    /// Where Down goes from Play in a menu.
    #[derive(Clone, Copy, PartialEq, Eq)]
    enum Down {
        /// Where it is drawn.
        Guessed,
        /// To Name, and Up from Name to Play.
        ToName,
        /// To an entity of no document.
        Away,
    }

    /// A world with a window and a camera drawing it, the actions above, and a menu shown - Play,
    /// Music, Volume and Name in a column, Modal as said, Play first where `first`, and Down from
    /// Play going as `down` says - laid out.
    fn menu_down(modal: bool, first: bool, down: Down) -> (AbyssWorld, Menu) {
        let mut abyss = world();
        abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        let bevy = abyss.bevy_world_mut();
        bevy.resource_mut::<InputActions>().use_set(actions());
        let window = bevy_window::Window::default();
        let size = Vec2::new(window.resolution.width(), window.resolution.height());
        bevy.spawn((window, bevy_window::PrimaryWindow));
        let mut camera = Camera::default();
        camera.computed.target_info = Some(bevy_camera::RenderTargetInfo {
            physical_size: size.as_uvec2(),
            scale_factor: 1.0,
        });
        bevy.spawn((Camera2d, camera));

        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                row_gap: Val::Px(20.0),
                ..Node::default()
            })
            .id();
        let sized = |width: f32, height: f32| Node {
            width: Val::Px(width),
            height: Val::Px(height),
            ..Node::default()
        };
        let play = bevy.spawn((sized(200.0, 40.0), Button, Name::new("Play"), ChildOf(root))).id();
        if first {
            bevy.entity_mut(play).insert(UiFocusFirst);
        }
        let music =
            bevy.spawn((sized(40.0, 20.0), Checkbox, Name::new("Music"), ChildOf(root))).id();
        let volume = bevy
            .spawn((
                sized(200.0, 20.0),
                Slider::default(),
                SliderValue(0.5),
                SliderStep(0.1),
                Name::new("Volume"),
                ChildOf(root),
            ))
            .id();
        let rail = bevy
            .spawn((
                Node {
                    position_type: PositionType::Absolute,
                    left: Val::Px(0.0),
                    right: Val::Px(10.0),
                    top: Val::Px(0.0),
                    bottom: Val::Px(0.0),
                    ..Node::default()
                },
                ChildOf(volume),
            ))
            .id();
        let thumb = bevy
            .spawn((
                Node {
                    position_type: PositionType::Absolute,
                    width: Val::Px(10.0),
                    height: Val::Px(20.0),
                    ..Node::default()
                },
                SliderThumb,
                ChildOf(rail),
            ))
            .id();
        let name = bevy
            .spawn((
                sized(200.0, 30.0),
                UiTextField {
                    value: "Wanderer".into(),
                    max_characters: 16,
                    ..UiTextField::default()
                },
                Name::new("Name"),
                ChildOf(root),
            ))
            .id();
        match down {
            Down::Guessed => {}
            Down::ToName => {
                bevy.entity_mut(play)
                    .insert(UiNavigation { down: name.to_bits(), ..UiNavigation::default() });
                bevy.entity_mut(name)
                    .insert(UiNavigation { up: play.to_bits(), ..UiNavigation::default() });
            }
            Down::Away => {
                let away = bevy.spawn((sized(200.0, 40.0), Button)).id();
                bevy.entity_mut(play)
                    .insert(UiNavigation { down: away.to_bits(), ..UiNavigation::default() });
            }
        }
        let owner =
            bevy.spawn(UiDocument { document: [1, 1], modal, ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        frames(&mut abyss, 3);
        (abyss, Menu { root, play, music, volume, thumb, name })
    }

    fn frames(world: &mut AbyssWorld, count: usize) {
        for _ in 0..count {
            world.update_bevy().unwrap();
        }
    }

    /// A key pressed and let go of, a frame each.
    fn tap(world: &mut AbyssWorld, key: Key) {
        inject_key(world.bevy_world_mut(), key, true);
        frames(world, 1);
        inject_key(world.bevy_world_mut(), key, false);
        frames(world, 1);
    }

    fn events(world: &mut AbyssWorld) -> Vec<(Entity, u32, f32)> {
        let mut heard = world.bevy_world_mut().resource_mut::<UiEvents>();
        heard
            .take()
            .iter()
            .map(|event| (Entity::from_bits(event.entity), event.kind, event.value))
            .collect()
    }

    fn has_focus(world: &AbyssWorld) -> Option<Entity> {
        focused(world.bevy_world())
    }

    /// A modal document gives its first element focus as it is shown, and the UI map's arrows move
    /// it to the element in that direction, by where each is drawn, its ring shown; an element
    /// naming where Down goes from it goes there, and one naming an element of no document goes
    /// where it is drawn.
    #[test]
    fn the_arrows_move_focus_by_where_elements_are() {
        let (mut world, menu) = menu(true, false);
        assert_eq!(has_focus(&world), Some(menu.play), "its first element, as it is shown");

        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.music));
        assert!(world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0, "its ring");
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.volume));
        tap(&mut world, Key::ArrowUp);
        assert_eq!(has_focus(&world), Some(menu.music));

        let (mut away, far) = menu_down(true, false, Down::Away);
        tap(&mut away, Key::ArrowDown);
        assert_eq!(has_focus(&away), Some(far.music), "an element of no document is the guess");

        let (mut world, menu) = menu_down(true, false, Down::ToName);
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.name), "where Play names, past the rest");
        tap(&mut world, Key::ArrowUp);
        assert_eq!(has_focus(&world), Some(menu.play), "and Up where Name names");

        let named = |world: &AbyssWorld| {
            let map = world.bevy_world().resource::<DirectionalNavigationMap>();
            map.get_neighbors(menu.play).is_some()
        };
        assert!(named(&world));
        world.bevy_world_mut().entity_mut(menu.root).despawn();
        frames(&mut world, 1);
        assert!(!named(&world), "forgotten as the document goes");
    }

    /// A gamepad's stick moves focus and South presses: a button clicked, a toggle turned on and off; and
    /// a stick across a slider steps it.
    #[test]
    fn a_gamepad_moves_focus_and_presses() {
        let (mut world, menu) = menu(true, false);
        let pad = inject_pad(world.bevy_world_mut(), None);
        frames(&mut world, 1);
        let _ = events(&mut world);
        let press = |world: &mut AbyssWorld| {
            inject_pad_button(world.bevy_world_mut(), pad, PadButton::South, 1.0);
            frames(world, 1);
            inject_pad_button(world.bevy_world_mut(), pad, PadButton::South, 0.0);
            frames(world, 2);
        };
        let push = |world: &mut AbyssWorld, axis: PadAxis, value: f32| {
            inject_pad_axis(world.bevy_world_mut(), pad, axis, value);
            frames(world, 1);
            inject_pad_axis(world.bevy_world_mut(), pad, axis, 0.0);
            frames(world, 2);
        };

        press(&mut world);
        assert_eq!(events(&mut world), [(menu.play, ui_event_kind::CLICKED, 0.0)]);

        push(&mut world, PadAxis::LeftStickY, -1.0);
        assert_eq!(has_focus(&world), Some(menu.music));
        press(&mut world);
        assert_eq!(events(&mut world), [(menu.music, ui_event_kind::TOGGLED, 1.0)]);
        assert!(world.bevy_world().entity(menu.music).contains::<bevy_ui::Checked>(), "toggled");
        press(&mut world);
        assert_eq!(events(&mut world), [(menu.music, ui_event_kind::TOGGLED, 0.0)], "and off");
        assert!(!world.bevy_world().entity(menu.music).contains::<bevy_ui::Checked>());

        push(&mut world, PadAxis::LeftStickY, -1.0);
        assert_eq!(has_focus(&world), Some(menu.volume));
        push(&mut world, PadAxis::LeftStickX, 1.0);
        assert!((world.bevy_world().get::<SliderValue>(menu.volume).unwrap().0 - 0.6).abs() < 1e-5);
        assert_eq!(has_focus(&world), Some(menu.volume), "across a slider steps it, not leaves it");
    }

    /// Enter on a focused button presses it once - its own key, not Submit as well - and the
    /// arrows across a focused slider step it once.
    #[test]
    fn a_controls_own_keys_press_it_once() {
        let (mut world, menu) = menu(true, false);
        let _ = events(&mut world);
        tap(&mut world, Key::Enter);
        frames(&mut world, 1);
        assert_eq!(events(&mut world), [(menu.play, ui_event_kind::CLICKED, 0.0)]);

        tap(&mut world, Key::ArrowDown);
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.volume));
        let _ = events(&mut world);
        tap(&mut world, Key::ArrowRight);
        frames(&mut world, 1);
        let value = world.bevy_world().get::<SliderValue>(menu.volume).unwrap().0;
        assert!((value - 0.6).abs() < 1e-5, "one step: {value}");
        let heard = events(&mut world);
        assert!(
            heard.iter().any(|&(e, kind, _)| e == menu.volume && kind == ui_event_kind::CHANGED),
            "{heard:?}"
        );
        assert!(
            heard
                .iter()
                .any(|&(e, kind, _)| e == menu.volume && kind == ui_event_kind::CHANGE_ENDED),
            "{heard:?}"
        );
        assert_eq!(has_focus(&world), Some(menu.volume));
    }

    /// A modal document holds the game while it is shown - the UI map on, the Player map off,
    /// another document's elements out of reach - and hears Cancel; gone, all is as it was, an
    /// element's own picking given back.
    #[test]
    fn a_modal_document_holds_the_game_and_hears_cancel() {
        let (mut world, menu) = menu(false, false);
        let on = |world: &mut AbyssWorld, map: u32| {
            world.bevy_world_mut().resource_mut::<InputActions>().map_enabled(0, map).unwrap()
        };
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (true, false), "as the game has them");
        let own = bevy_picking::Pickable { should_block_lower: false, is_hoverable: true };
        world.bevy_world_mut().entity_mut(menu.music).insert(own);

        let bevy = world.bevy_world_mut();
        let top = bevy
            .spawn(Node { width: Val::Px(100.0), height: Val::Px(40.0), ..Node::default() })
            .id();
        let ok = bevy
            .spawn((
                Node { width: Val::Px(80.0), height: Val::Px(30.0), ..Node::default() },
                Button,
                ChildOf(top),
            ))
            .id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], sort_order: 5, modal: true }).id();
        show(bevy, top, owner).unwrap();
        frames(&mut world, 2);
        assert_eq!(has_focus(&world), Some(ok), "the modal one's first element has focus");
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (false, true), "the game held");
        let under = world.bevy_world().entity(menu.play);
        assert_eq!(under.get::<bevy_picking::Pickable>(), Some(&bevy_picking::Pickable::IGNORE));
        assert!(
            !under.contains::<bevy_ui::auto_directional_navigation::AutoDirectionalNavigation>()
        );

        let _ = events(&mut world);
        tap(&mut world, Key::Escape);
        assert_eq!(events(&mut world), [(top, ui_event_kind::CANCELED, 0.0)]);

        crate::ui::hide(world.bevy_world_mut(), top);
        frames(&mut world, 2);
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (true, false), "as it was");
        let under = world.bevy_world().entity(menu.play);
        assert!(under.get::<bevy_picking::Pickable>().is_none());
        assert!(
            under.contains::<bevy_ui::auto_directional_navigation::AutoDirectionalNavigation>()
        );
        let music = world.bevy_world().get::<bevy_picking::Pickable>(menu.music);
        assert_eq!(music, Some(&own), "its own picking given back");
        assert!(world.bevy_world().get_entity(menu.root).is_ok(), "the menu under it stays");
    }

    /// A modal document shown as the game's actions are put in use again - as Play starts, the
    /// game's code adding a map, every player starting again with its maps as the file says -
    /// holds the game again: the UI map on and the others off, as the file's are put back once it
    /// goes. The editor shows a document before Play, which put the game's maps back on under the
    /// person's settings menu, so a gamepad moved the player and not the menu.
    #[test]
    fn a_modal_document_holds_the_game_through_its_actions_put_in_use_again() {
        let (mut world, menu) = menu(true, false);
        let on = |world: &mut AbyssWorld, map: u32| {
            world.bevy_world_mut().resource_mut::<InputActions>().map_enabled(0, map).unwrap()
        };
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (false, true), "held");

        world.bevy_world_mut().resource_mut::<InputActions>().use_set(actions());
        frames(&mut world, 1);
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (false, true), "held again");

        assert!(crate::ui::hide(world.bevy_world_mut(), menu.root));
        frames(&mut world, 2);
        assert_eq!((on(&mut world, 0), on(&mut world, 1)), (true, false), "as the file has them");
    }

    /// Of two modal documents, the one drawn on top by its sort order holds the other.
    #[test]
    fn the_topmost_modal_document_holds_the_rest() {
        let (mut world, menu) = menu(true, false);
        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(sized_node(100.0, 40.0)).id();
        let ok = bevy.spawn((sized_node(80.0, 30.0), Button, ChildOf(top))).id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], sort_order: 5, modal: true }).id();
        show(bevy, top, owner).unwrap();
        frames(&mut world, 2);

        let held = |world: &AbyssWorld, element: Entity| {
            let pickable = world.bevy_world().get::<bevy_picking::Pickable>(element);
            pickable == Some(&bevy_picking::Pickable::IGNORE)
        };
        assert!(held(&world, menu.play), "the one beneath, though it is modal too");
        assert!(!held(&world, ok), "not the topmost");
    }

    /// A modal document shown over another and gone gives the one beneath back what it held: its
    /// clicks and its directions, as a title screen has them again after its About screen.
    #[test]
    fn a_modal_document_beneath_one_that_goes_is_given_back() {
        let (mut world, menu) = menu(true, false);
        let reached = |world: &AbyssWorld, element: Entity| {
            let found = world.bevy_world().entity(element);
            found.get::<bevy_picking::Pickable>() != Some(&bevy_picking::Pickable::IGNORE)
                && found
                    .contains::<bevy_ui::auto_directional_navigation::AutoDirectionalNavigation>()
        };
        assert!(reached(&world, menu.play), "before anything is over it");

        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(sized_node(100.0, 40.0)).id();
        bevy.spawn((sized_node(80.0, 30.0), Button, ChildOf(top)));
        let owner = bevy.spawn(UiDocument { document: [2, 2], sort_order: 5, modal: true }).id();
        show(bevy, top, owner).unwrap();
        frames(&mut world, 2);
        assert!(!reached(&world, menu.play), "held under the one over it");

        world.bevy_world_mut().entity_mut(owner).despawn();
        if let Ok(root) = world.bevy_world_mut().get_entity_mut(top) {
            root.despawn();
        }
        frames(&mut world, 2);
        assert!(reached(&world, menu.play), "given back as the one over it goes");
    }

    /// A modal document opened from a menu its keys moved through shows its ring where its focus
    /// goes, as an About screen opened by Enter shows its Back; one shown before any key, none.
    #[test]
    fn a_menu_opened_by_keys_shows_where_its_focus_went() {
        let (mut world, menu) = menu(true, false);
        let ring = |world: &AbyssWorld| {
            world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0
        };
        assert!(!ring(&world), "no key moved focus yet");
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.music));

        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(sized_node(100.0, 40.0)).id();
        let back = bevy.spawn((sized_node(80.0, 30.0), Button, ChildOf(top))).id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], sort_order: 5, modal: true }).id();
        show(bevy, top, owner).unwrap();
        frames(&mut world, 2);
        assert_eq!(has_focus(&world), Some(back), "its first element");
        assert!(ring(&world), "its ring, as the keys showed it on the menu");
    }

    /// A world with a window and a camera drawing it, and the actions above.
    fn drawn() -> AbyssWorld {
        let mut abyss = world();
        abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        let bevy = abyss.bevy_world_mut();
        bevy.resource_mut::<InputActions>().use_set(actions());
        let window = bevy_window::Window::default();
        let size = Vec2::new(window.resolution.width(), window.resolution.height());
        bevy.spawn((window, bevy_window::PrimaryWindow));
        let mut camera = Camera::default();
        camera.computed.target_info = Some(bevy_camera::RenderTargetInfo {
            physical_size: size.as_uvec2(),
            scale_factor: 1.0,
        });
        bevy.spawn((Camera2d, camera));
        abyss
    }

    /// A modal document holding a list of six items in a scroll view a hundred pixels tall, laid
    /// out: the world, the list and its items.
    fn list() -> (AbyssWorld, Entity, Vec<Entity>) {
        let mut abyss = drawn();
        let bevy = abyss.bevy_world_mut();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                ..Node::default()
            })
            .id();
        let list = bevy
            .spawn((
                Node {
                    width: Val::Px(200.0),
                    height: Val::Px(100.0),
                    flex_direction: FlexDirection::Column,
                    overflow: bevy_ui::Overflow::scroll_y(),
                    ..Node::default()
                },
                bevy_ui_widgets::ScrollArea,
                ChildOf(root),
            ))
            .id();
        let items = (1..=6)
            .map(|at| {
                bevy.spawn((
                    Node {
                        width: Val::Px(200.0),
                        height: Val::Px(40.0),
                        flex_shrink: 0.0,
                        ..Node::default()
                    },
                    Button,
                    Name::new(format!("Item {at}")),
                    ChildOf(list),
                ))
                .id()
            })
            .collect::<Vec<_>>();
        let owner =
            bevy.spawn(UiDocument { document: [1, 1], modal: true, ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        frames(&mut abyss, 3);
        (abyss, list, items)
    }

    /// A modal document of a column - Top, Field, a list of six items in a scroll view a hundred
    /// pixels tall, and Bottom, whose Up names Field - laid out: the world and those, the items last.
    fn list_between() -> (AbyssWorld, [Entity; 4], Vec<Entity>) {
        let mut abyss = drawn();
        let bevy = abyss.bevy_world_mut();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                ..Node::default()
            })
            .id();
        let button = |bevy: &mut World, name: &str| {
            bevy.spawn((sized_node(200.0, 40.0), Button, Name::new(name.to_owned()), ChildOf(root)))
                .id()
        };
        let top = button(bevy, "Top");
        let field = button(bevy, "Field");
        let list = bevy
            .spawn((
                Node {
                    width: Val::Px(200.0),
                    height: Val::Px(100.0),
                    flex_shrink: 0.0,
                    flex_direction: FlexDirection::Column,
                    overflow: bevy_ui::Overflow::scroll_y(),
                    ..Node::default()
                },
                bevy_ui_widgets::ScrollArea,
                ChildOf(root),
            ))
            .id();
        let items = (1..=6)
            .map(|at| {
                let item = Node { flex_shrink: 0.0, ..sized_node(200.0, 40.0) };
                bevy.spawn((item, Button, Name::new(format!("Item {at}")), ChildOf(list))).id()
            })
            .collect::<Vec<_>>();
        let bottom = button(bevy, "Bottom");
        bevy.entity_mut(bottom)
            .insert(UiNavigation { up: field.to_bits(), ..UiNavigation::default() });
        let owner = bevy.spawn(UiDocument { document: [3, 3], sort_order: 9, modal: true }).id();
        show(bevy, root, owner).unwrap();
        frames(&mut abyss, 3);
        (abyss, [top, field, list, bottom], items)
    }

    /// A direction from outside a scroll view does not go to an item scrolled out of sight in it,
    /// which Bevy weighs where it is scrolled to: Up from just above a list scrolled to its end
    /// goes to what is above, not to an item hidden above the list's top. Inside the list it does,
    /// and scrolls to it.
    #[test]
    fn a_direction_does_not_go_to_what_is_scrolled_out_of_sight() {
        let (mut world, [top, field, list, bottom], items) = list_between();
        crate::ui::focus(world.bevy_world_mut(), items[5]).unwrap();
        frames(&mut world, 3);
        let end = scrolled(&world, list);
        assert!(end > 100.0, "scrolled to its end");
        crate::ui::focus(world.bevy_world_mut(), bottom).unwrap();
        frames(&mut world, 2);

        tap(&mut world, Key::ArrowUp);
        assert_eq!(has_focus(&world), Some(field), "where Bottom names");
        tap(&mut world, Key::ArrowUp);
        assert_eq!(
            has_focus(&world),
            Some(top),
            "what is above, not an item hidden above the list"
        );
        assert!((scrolled(&world, list) - end).abs() < 1.0, "the list left where it was");

        crate::ui::focus(world.bevy_world_mut(), items[3]).unwrap();
        frames(&mut world, 2);
        tap(&mut world, Key::ArrowUp);
        assert_eq!(has_focus(&world), Some(items[2]), "inside it, on to the one out of sight");
    }

    fn scrolled(world: &AbyssWorld, list: Entity) -> f32 {
        world.bevy_world().get::<bevy_ui::ScrollPosition>(list).unwrap().y
    }

    /// What focus moves to inside a scroll view is scrolled into view, by the arrows and by Tab,
    /// and the arrows go on from an element scrolled out of it. The interface is scaled to its reference
    /// screen, so a pixel of rounding is allowed.
    #[test]
    fn focus_moved_inside_a_scroll_view_is_scrolled_into_view() {
        let (mut world, list, items) = list();
        assert_eq!(has_focus(&world), Some(items[0]));
        for _ in 0..3 {
            tap(&mut world, Key::ArrowDown);
        }
        frames(&mut world, 2);
        assert_eq!(has_focus(&world), Some(items[3]), "the arrows reach the fourth");
        assert!(
            (scrolled(&world, list) - 60.0).abs() <= 1.0,
            "scrolled just far enough to show it"
        );

        tap(&mut world, Key::Tab);
        frames(&mut world, 2);
        assert_eq!(has_focus(&world), Some(items[4]), "Tab goes on to the fifth");
        assert!((scrolled(&world, list) - 100.0).abs() <= 1.0, "and shows it");

        world.bevy_world_mut().get_mut::<bevy_ui::ScrollPosition>(list).unwrap().y = 0.0;
        frames(&mut world, 2);
        tap(&mut world, Key::ArrowDown);
        frames(&mut world, 2);
        assert_eq!(has_focus(&world), Some(items[5]), "the arrows go on from one out of view");
        assert!((scrolled(&world, list) - 140.0).abs() <= 1.0, "scrolled to it");
        tap(&mut world, Key::ArrowUp);
        assert_eq!(has_focus(&world), Some(items[4]));
    }

    /// Characters typed, each a key going down and up with the text it types, as a keyboard's are.
    fn type_text(world: &mut AbyssWorld, text: &str) {
        type_on(world, bevy_input::keyboard::KeyCode::KeyA, text);
    }

    /// Characters typed, each on `key`.
    fn type_on(world: &mut AbyssWorld, key: bevy_input::keyboard::KeyCode, text: &str) {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::{Key as Logical, KeyboardInput};
        let bevy = world.bevy_world_mut();
        let mut windows = bevy.query_filtered::<Entity, With<bevy_window::PrimaryWindow>>();
        let window = windows.single(bevy).unwrap();
        for character in text.chars() {
            for state in [ButtonState::Pressed, ButtonState::Released] {
                world.bevy_world_mut().write_message(KeyboardInput {
                    key_code: key,
                    logical_key: Logical::Character(character.to_string().into()),
                    state,
                    text: (state == ButtonState::Pressed).then(|| character.to_string().into()),
                    repeat: false,
                    window,
                });
                frames(world, 1);
            }
        }
        frames(world, 2);
    }

    /// A text field's caret is drawn in its text's color, and what is typed into it, given focus by
    /// a key, replaces its text, all of which focus picked, and is heard as it changes, though not as
    /// the caret moves; it takes no more characters than its document says.
    #[test]
    fn a_text_field_shows_its_caret_and_what_is_typed_replaces_it() {
        let (mut world, menu) = menu(true, false);
        let color = world.bevy_world().get::<bevy_text::TextColor>(menu.name).unwrap().0;
        let caret = world.bevy_world().get::<bevy_text::TextCursorStyle>(menu.name).unwrap();
        assert_eq!(caret.color, color, "drawn, in its text's color");

        world.bevy_world_mut().get_mut::<bevy_text::TextColor>(menu.name).unwrap().0 = RED;
        frames(&mut world, 1);
        let caret = world.bevy_world().get::<bevy_text::TextCursorStyle>(menu.name).unwrap();
        assert_eq!(caret.color, RED, "and as a sheet or code colors it");

        for _ in 0..3 {
            tap(&mut world, Key::ArrowDown);
        }
        assert_eq!(has_focus(&world), Some(menu.name));
        let heard = events(&mut world);
        let changed = heard.iter().any(|&(_, kind, _)| kind == ui_event_kind::TEXT_CHANGED);
        assert!(!changed, "its text picked as focus came to it, which changes nothing heard");
        type_text(&mut world, "Hero");
        assert_eq!(text_of(world.bevy_world(), menu.name).unwrap().as_deref(), Some("Hero"));
        let heard = events(&mut world);
        assert!(heard.contains(&(menu.name, ui_event_kind::TEXT_CHANGED, 0.0)), "heard as typed");
        tap(&mut world, Key::ArrowLeft);
        tap(&mut world, Key::ArrowLeft);
        assert!(events(&mut world).is_empty(), "the caret moved, which changes nothing heard");
        type_text(&mut world, "abcdefghijklmnopqrst");
        let typed = text_of(world.bevy_world(), menu.name).unwrap().unwrap();
        assert_eq!(
            typed, "Heroabcdefghijkl",
            "no more than the sixteen characters its document takes"
        );
    }

    const RED: bevy_color::Color = bevy_color::Color::srgb(1.0, 0.0, 0.0);

    /// A slider's thumb added after its value was set, as a document built over several frames has
    /// it, is placed as the document is shown.
    #[test]
    fn a_thumb_added_after_its_value_is_placed_as_its_document_is_shown() {
        let (mut world, _) = menu(false, false);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let slider = bevy
            .spawn((sized_node(200.0, 20.0), Slider::default(), SliderValue(0.25), ChildOf(root)))
            .id();
        frames(&mut world, 2);

        let bevy = world.bevy_world_mut();
        let thumb = bevy
            .spawn((
                Node {
                    position_type: PositionType::Absolute,
                    width: Val::Px(10.0),
                    ..Node::default()
                },
                SliderThumb,
                ChildOf(slider),
            ))
            .id();
        let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        frames(&mut world, 2);
        assert_eq!(world.bevy_world().get::<Node>(thumb).unwrap().left, Val::Percent(25.0));
    }

    /// A slider of no set orientation is placed up it while it is laid out taller than wide, and
    /// along it once it is laid out wider, as a sheet sizes it after the editor's canvas first laid
    /// its copy out: its thumb at its value along it, and no longer raised by the side it stood on.
    #[test]
    fn a_slider_laid_out_the_other_way_places_its_thumb_again() {
        let (mut world, _) = menu(false, false);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let slider = bevy
            .spawn((sized_node(20.0, 200.0), Slider::default(), SliderValue(0.8), ChildOf(root)))
            .id();
        let thumb = bevy
            .spawn((
                Node {
                    position_type: PositionType::Absolute,
                    width: Val::Px(20.0),
                    height: Val::Px(20.0),
                    ..Node::default()
                },
                SliderThumb,
                ChildOf(slider),
            ))
            .id();
        let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        frames(&mut world, 4);
        let sides = |world: &crate::world::AbyssWorld| {
            let node = world.bevy_world().get::<Node>(thumb).unwrap();
            (node.left, node.bottom)
        };
        assert_eq!(sides(&world), (Val::Auto, Val::Percent(80.0)), "up it, laid out tall");

        world.bevy_world_mut().entity_mut(slider).insert(sized_node(200.0, 20.0));
        frames(&mut world, 4);
        assert_eq!(sides(&world), (Val::Percent(80.0), Val::Auto), "along it, laid out wide");
    }

    fn sized_node(width: f32, height: f32) -> Node {
        Node { width: Val::Px(width), height: Val::Px(height), ..Node::default() }
    }

    /// A direction held moves focus once, then again after a moment, then every tenth of a second.
    #[test]
    fn a_direction_held_moves_again_and_again() {
        let (mut world, menu) = menu(true, false);
        inject_key(world.bevy_world_mut(), Key::ArrowDown, true);
        let held = std::time::Instant::now();
        frames(&mut world, 1);
        assert_eq!(has_focus(&world), Some(menu.music), "at once");
        while held.elapsed() < std::time::Duration::from_millis(300) {
            frames(&mut world, 1);
            std::thread::sleep(std::time::Duration::from_millis(5));
        }
        assert_eq!(has_focus(&world), Some(menu.music), "not again yet");
        while held.elapsed() < std::time::Duration::from_millis(650) {
            frames(&mut world, 1);
            std::thread::sleep(std::time::Duration::from_millis(5));
        }
        inject_key(world.bevy_world_mut(), Key::ArrowDown, false);
        frames(&mut world, 1);
        assert_eq!(has_focus(&world), Some(menu.name), "past the slider, as it went on being held");
    }

    /// A stick turned from one direction to another without coming back moves focus at once.
    #[test]
    fn a_stick_turned_another_way_moves_at_once() {
        let (mut world, menu) = menu(true, false);
        let pad = inject_pad(world.bevy_world_mut(), None);
        frames(&mut world, 1);
        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickY, -1.0);
        frames(&mut world, 1);
        assert_eq!(has_focus(&world), Some(menu.music));
        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickY, 1.0);
        frames(&mut world, 1);
        assert_eq!(has_focus(&world), Some(menu.play), "back up, not waiting for the repeat");
    }

    /// A document on a panel in the world takes no focus as it is shown, though an element of it is
    /// ticked to have it first; and a direction where nothing has focus goes to the screen's first
    /// element, not the panel's, which a player reaches with the pointer.
    #[test]
    fn a_panel_in_the_world_takes_no_focus_from_the_keys() {
        let (mut world, menu) = menu(false, false);
        let bevy = world.bevy_world_mut();
        bevy.resource_mut::<InputActions>().set_map_enabled(0, 1, true).unwrap();
        let panel = bevy.spawn(crate::ui::panel::UiPanel::default()).id();
        let root = bevy.spawn(Node::default()).id();
        let ticked = bevy
            .spawn((
                Node { width: Val::Px(100.0), height: Val::Px(30.0), ..Node::default() },
                Button,
                UiFocusFirst,
                ChildOf(root),
            ))
            .id();
        show(bevy, root, panel).unwrap();
        frames(&mut world, 2);
        assert_ne!(has_focus(&world), Some(ticked), "none on a panel");

        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.play), "the screen's");

        // Nothing on the screen: nothing to go to.
        assert!(crate::ui::hide(world.bevy_world_mut(), menu.root));
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        tap(&mut world, Key::ArrowDown);
        assert_ne!(has_focus(&world), Some(ticked), "not the panel's");
    }

    /// A direction where nothing has focus goes to the element ticked to have it first.
    #[test]
    fn a_direction_where_nothing_has_focus_goes_to_the_one_ticked_first() {
        let (mut world, menu) = menu(true, false);
        world.bevy_world_mut().entity_mut(menu.volume).insert(UiFocusFirst);
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        frames(&mut world, 1);
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.volume));
    }

    /// A key across a slider that is not one of its own steps it, either way; and a stick to the
    /// left steps it back.
    #[test]
    fn keys_and_a_stick_across_a_slider_step_it_either_way() {
        let (mut world, menu) = menu(true, false);
        let value =
            |world: &AbyssWorld| world.bevy_world().get::<SliderValue>(menu.volume).unwrap().0;
        tap(&mut world, Key::ArrowDown);
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.volume));
        tap(&mut world, Key::D);
        assert!((value(&world) - 0.6).abs() < 1e-5, "D steps it up");
        tap(&mut world, Key::A);
        assert!((value(&world) - 0.5).abs() < 1e-5, "and A down");

        let pad = inject_pad(world.bevy_world_mut(), None);
        frames(&mut world, 1);
        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickX, -1.0);
        frames(&mut world, 1);
        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickX, 0.0);
        frames(&mut world, 2);
        assert!((value(&world) - 0.4).abs() < 1e-5, "the stick to the left steps it down");
    }

    /// A letter a direction is bound to, typed into a text field, is typed, not a direction.
    #[test]
    fn a_text_field_keeps_its_letters() {
        let (mut world, menu) = menu(true, false);
        for _ in 0..3 {
            tap(&mut world, Key::ArrowDown);
        }
        assert_eq!(has_focus(&world), Some(menu.name));
        type_on(&mut world, bevy_input::keyboard::KeyCode::KeyW, "w");
        assert_eq!(has_focus(&world), Some(menu.name), "W is Up, but not here");
        assert_eq!(text_of(world.bevy_world(), menu.name).unwrap().as_deref(), Some("w"));
    }

    /// What is typed into a text field of a document that is not modal is not the game's: Space
    /// there types a space and is no Jump of the Player map, as it is again once the field lets
    /// focus go.
    #[test]
    fn a_text_field_keeps_the_keyboard_from_the_game() {
        use crate::input::actions::action_flags::{HELD, PRESSED};
        use bevy_input::ButtonState;
        use bevy_input::keyboard::{Key as Logical, KeyCode, KeyboardInput};
        let (mut world, menu) = menu(false, false);
        let jump = |world: &mut AbyssWorld| {
            world.bevy_world_mut().resource_mut::<InputActions>().states(0).unwrap()[0].flags
        };
        let space = |world: &mut AbyssWorld, state: ButtonState| {
            let bevy = world.bevy_world_mut();
            let mut windows = bevy.query_filtered::<Entity, With<bevy_window::PrimaryWindow>>();
            let window = windows.single(bevy).unwrap();
            bevy.write_message(KeyboardInput {
                key_code: KeyCode::Space,
                logical_key: Logical::Space,
                state,
                text: (state == ButtonState::Pressed).then(|| " ".into()),
                repeat: false,
                window,
            });
            frames(world, 1);
        };
        crate::ui::focus(world.bevy_world_mut(), menu.name).unwrap();
        frames(&mut world, 1);

        space(&mut world, ButtonState::Pressed);
        assert_eq!(jump(&mut world), 0, "no Jump");
        space(&mut world, ButtonState::Released);
        frames(&mut world, 1);
        let typed = text_of(world.bevy_world(), menu.name).unwrap().unwrap_or_default();
        assert!(typed.contains(' '), "typed into the field: {typed:?}");

        crate::ui::focus(world.bevy_world_mut(), menu.play).unwrap();
        frames(&mut world, 1);
        space(&mut world, ButtonState::Pressed);
        assert_eq!(jump(&mut world), HELD | PRESSED, "the game's again");
    }

    /// A click simulated on a toggle turns it and is heard as turned, as a click from the mouse is;
    /// on a button, it is a click.
    #[test]
    fn a_click_simulated_on_a_toggle_turns_it() {
        let (mut world, menu) = menu(false, false);
        let _ = events(&mut world);
        crate::ui::click(world.bevy_world_mut(), menu.music).unwrap();
        frames(&mut world, 1);
        assert!(world.bevy_world().entity(menu.music).contains::<bevy_ui::Checked>());
        assert_eq!(events(&mut world), [(menu.music, ui_event_kind::TOGGLED, 1.0)]);
        crate::ui::click(world.bevy_world_mut(), menu.play).unwrap();
        frames(&mut world, 1);
        assert_eq!(events(&mut world), [(menu.play, ui_event_kind::CLICKED, 0.0)]);
    }

    /// What has focus under a modal document - given it by code - is neither pressed by Submit
    /// nor moved from: a direction goes into the modal document.
    #[test]
    fn what_has_focus_under_a_modal_document_is_out_of_reach() {
        let (mut world, menu) = menu(false, false);
        let bevy = world.bevy_world_mut();
        let top = bevy.spawn(sized_node(100.0, 40.0)).id();
        let ok = bevy.spawn((sized_node(80.0, 30.0), Button, ChildOf(top))).id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], sort_order: 5, modal: true }).id();
        show(bevy, top, owner).unwrap();
        frames(&mut world, 2);
        crate::ui::focus(world.bevy_world_mut(), menu.play).unwrap();
        frames(&mut world, 1);
        let _ = events(&mut world);

        let pad = inject_pad(world.bevy_world_mut(), None);
        frames(&mut world, 1);
        inject_pad_button(world.bevy_world_mut(), pad, PadButton::South, 1.0);
        frames(&mut world, 1);
        inject_pad_button(world.bevy_world_mut(), pad, PadButton::South, 0.0);
        frames(&mut world, 2);
        assert!(events(&mut world).is_empty(), "not pressed");

        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickY, -1.0);
        frames(&mut world, 1);
        inject_pad_axis(world.bevy_world_mut(), pad, PadAxis::LeftStickY, 0.0);
        frames(&mut world, 1);
        assert_eq!(has_focus(&world), Some(ok), "into the modal document");
    }

    /// Tab pressed while the editor has the keyboard reaches nothing of the game, a document that is
    /// not modal included, whose first element Bevy's Tab would have focused; the focus given back
    /// is where it was.
    #[test]
    fn tab_in_the_editor_reaches_nothing_of_the_game() {
        use crate::input::actions::InputGate;
        let (mut world, menu) = menu(false, false);
        crate::ui::focus(world.bevy_world_mut(), menu.music).unwrap();
        frames(&mut world, 1);
        let gate = |world: &mut AbyssWorld, keyboard_mouse: bool| {
            world
                .bevy_world_mut()
                .resource_mut::<InputActions>()
                .set_gate(InputGate { keyboard_mouse, ..InputGate::default() });
            frames(world, 1);
        };
        gate(&mut world, false);
        tap(&mut world, Key::Tab);
        assert_eq!(has_focus(&world), None);
        let mut keys = world
            .bevy_world_mut()
            .resource_mut::<bevy_ecs::message::Messages<bevy_input::keyboard::KeyboardInput>>();
        keys.update();
        keys.update();
        gate(&mut world, true);
        assert_eq!(has_focus(&world), Some(menu.music), "where it was, not where Tab would go");
    }

    /// A slider starts with a press on its track putting the thumb there, from a document and from
    /// code alike.
    #[test]
    fn a_slider_starts_snapping_to_a_press() {
        let (mut world, menu) = menu(false, false);
        let held = world.bevy_world().get::<Slider>(menu.volume).unwrap().track_click;
        assert_eq!(held, bevy_ui_widgets::TrackClick::Snap);
        let made = world.bevy_world_mut().spawn((Node::default(), Slider::default())).id();
        assert_eq!(
            world.bevy_world().get::<Slider>(made).unwrap().track_click,
            bevy_ui_widgets::TrackClick::Snap
        );
    }

    /// Tab pressed with Shift held, as a hand presses it.
    fn tap_back(world: &mut AbyssWorld) {
        inject_key(world.bevy_world_mut(), Key::ShiftLeft, true);
        frames(world, 1);
        tap(world, Key::Tab);
        inject_key(world.bevy_world_mut(), Key::ShiftLeft, false);
        frames(world, 1);
    }

    fn lose_focus(world: &mut AbyssWorld) {
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        frames(world, 1);
    }

    /// Tab where nothing has focus goes into the modal document, to its first element, and Shift+Tab
    /// to its last; Tab from there goes one on, as Bevy's does.
    #[test]
    fn tab_goes_into_a_modal_document_where_nothing_has_focus() {
        let (mut world, menu) = menu(true, false);
        lose_focus(&mut world);
        tap(&mut world, Key::Tab);
        assert_eq!(has_focus(&world), Some(menu.play), "its first, not the one after it");
        tap(&mut world, Key::Tab);
        assert_eq!(has_focus(&world), Some(menu.music), "and on from there");

        lose_focus(&mut world);
        tap_back(&mut world);
        assert_eq!(has_focus(&world), Some(menu.name), "its last");
        tap_back(&mut world);
        assert_eq!(has_focus(&world), Some(menu.volume));
    }

    /// Tab pressed with only a HUD shown - a game's own Tab, for its scoreboard - goes nowhere and
    /// says nothing: Bevy's Tab warns that it found nowhere to go, which the log does not keep.
    #[test]
    fn tab_with_nothing_to_focus_says_nothing() {
        crate::log::install();
        let mut abyss = world();
        abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        let bevy = abyss.bevy_world_mut();
        bevy.resource_mut::<InputActions>().use_set(actions());
        bevy.spawn((bevy_window::Window::default(), bevy_window::PrimaryWindow));
        bevy.spawn((Camera2d, Camera::default()));
        let hud = bevy.spawn(Node::default()).id();
        bevy.spawn((Node::default(), bevy_ui::widget::Text::new("100"), ChildOf(hud)));
        let owner = bevy.spawn(UiDocument { document: [3, 3], ..UiDocument::default() }).id();
        show(bevy, hud, owner).unwrap();
        frames(&mut abyss, 3);

        let from = crate::log::latest();
        tap(&mut abyss, Key::Tab);

        let mut said = Vec::new();
        let mut after = from;
        while let Some((next, target, message)) = crate::log::read_after(after, |entry, _| {
            (entry.sequence, entry.target.clone(), entry.message.clone())
        }) {
            after = next;
            said.push((target, message));
        }
        assert!(!said.iter().any(|(target, _)| target.starts_with("bevy_input_focus")), "{said:?}");
    }

    /// The focus is let go of while the game has no keyboard, and no key reaches what had it, Tab
    /// included; it is given back as the game has the keyboard again.
    #[test]
    fn focus_comes_back_as_the_game_has_the_keyboard_again() {
        use crate::input::actions::InputGate;
        let (mut world, menu) = menu(true, false);
        tap(&mut world, Key::ArrowDown);
        assert_eq!(has_focus(&world), Some(menu.music));

        let gate = |world: &mut AbyssWorld, keyboard_mouse: bool| {
            world
                .bevy_world_mut()
                .resource_mut::<InputActions>()
                .set_gate(InputGate { keyboard_mouse, ..InputGate::default() });
            frames(world, 1);
        };
        gate(&mut world, false);
        assert_eq!(has_focus(&world), None, "let go of");
        tap(&mut world, Key::Tab);
        assert_eq!(has_focus(&world), None, "and Tab is the editor's");
        // Long gone by the time the person is back, as a running game's frames drop a key after two.
        let mut keys = world
            .bevy_world_mut()
            .resource_mut::<bevy_ecs::message::Messages<bevy_input::keyboard::KeyboardInput>>();
        keys.update();
        keys.update();
        gate(&mut world, true);
        assert_eq!(has_focus(&world), Some(menu.music), "given back");
    }

    /// A text field's caret is a sixteenth of its font's size wide, not Bevy's fifth.
    #[test]
    fn a_text_field_s_caret_is_narrow() {
        let (world, menu) = menu(false, false);
        let editable = world.bevy_world().get::<bevy_text::EditableText>(menu.name).unwrap();
        assert_eq!(editable.cursor_width, 1.0 / 16.0);
    }

    /// A text field shown says its document's text, which code reads and writes and the class hears
    /// change; Enter on it is Submit, heard as its own.
    #[test]
    fn a_text_field_is_read_written_and_submitted() {
        let (mut world, menu) = menu(true, false);
        assert_eq!(text_of(world.bevy_world(), menu.name).unwrap().as_deref(), Some("Wanderer"));
        let _ = events(&mut world);
        crate::ui::set_text(world.bevy_world_mut(), menu.name, "Hero").unwrap();
        frames(&mut world, 2);
        assert_eq!(text_of(world.bevy_world(), menu.name).unwrap().as_deref(), Some("Hero"));
        assert!(events(&mut world).contains(&(menu.name, ui_event_kind::TEXT_CHANGED, 0.0)));
        crate::ui::set_text(world.bevy_world_mut(), menu.name, "Wanderer").unwrap();
        frames(&mut world, 2);
        let back = events(&mut world);
        assert!(
            back.contains(&(menu.name, ui_event_kind::TEXT_CHANGED, 0.0)),
            "and back as it was"
        );

        for _ in 0..3 {
            tap(&mut world, Key::ArrowDown);
        }
        assert_eq!(has_focus(&world), Some(menu.name));
        let _ = events(&mut world);
        tap(&mut world, Key::Enter);
        assert_eq!(events(&mut world), [(menu.name, ui_event_kind::SUBMITTED, 0.0)]);
    }

    /// A document that is not modal takes focus only where an element is ticked to have it first.
    #[test]
    fn focus_first_is_given_as_a_document_is_shown() {
        let (world, plain) = menu(false, false);
        let elements = [plain.root, plain.play, plain.music, plain.volume, plain.name];
        assert!(
            has_focus(&world).is_none_or(|focus| !elements.contains(&focus)),
            "a document that is not modal takes no focus: Bevy's window keeps it"
        );
        let (world, menu) = menu(false, true);
        assert_eq!(has_focus(&world), Some(menu.play));
        let ring = world.bevy_world().resource::<bevy_input_focus::InputFocusVisible>().0;
        assert!(!ring, "no ring for it: the keyboard was used last, not a gamepad");
    }

    /// Tab stays inside a modal document: from its last element to its first, not into another
    /// document shown under it.
    #[test]
    fn tab_stays_inside_a_modal_document() {
        let (mut world, menu) = menu(true, false);
        let bevy = world.bevy_world_mut();
        let under = bevy.spawn(Node::default()).id();
        let other = bevy.spawn((sized_node(100.0, 30.0), Button, ChildOf(under))).id();
        let owner = bevy.spawn(UiDocument { document: [2, 2], ..UiDocument::default() }).id();
        show(bevy, under, owner).unwrap();
        frames(&mut world, 2);

        let mut focus = world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>();
        focus.set(menu.name, bevy_input_focus::FocusCause::Navigated);
        frames(&mut world, 1);
        tap(&mut world, Key::Tab);
        assert_eq!(has_focus(&world), Some(menu.play), "round to its first");
        assert_ne!(has_focus(&world), Some(other));
    }

    /// A toggle's and a slider's values are read and set from code, a slider's kept in its range,
    /// and its thumb placed along it as its value is; code setting one is not heard.
    #[test]
    fn values_are_read_and_set_from_code() {
        let (mut world, menu) = menu(false, false);
        assert_eq!(value_of(world.bevy_world(), menu.music).unwrap(), (ValueKind::Toggle, 0.0));
        assert_eq!(value_of(world.bevy_world(), menu.volume).unwrap(), (ValueKind::Slider, 0.5));
        assert_eq!(value_of(world.bevy_world(), menu.play).unwrap(), (ValueKind::None, 0.0));
        assert_eq!(world.bevy_world().get::<Node>(menu.thumb).unwrap().left, Val::Percent(50.0));

        let _ = events(&mut world);
        set_value(world.bevy_world_mut(), menu.music, 1.0).unwrap();
        set_value(world.bevy_world_mut(), menu.volume, 3.0).unwrap();
        frames(&mut world, 1);
        assert_eq!(value_of(world.bevy_world(), menu.music).unwrap(), (ValueKind::Toggle, 1.0));
        assert_eq!(value_of(world.bevy_world(), menu.volume).unwrap(), (ValueKind::Slider, 1.0));
        assert_eq!(world.bevy_world().get::<Node>(menu.thumb).unwrap().left, Val::Percent(100.0));
        assert!(events(&mut world).is_empty(), "code setting a value is not heard");
    }

    /// A field of its own beside the menu, in a modal document of its own - which turns the UI map
    /// on, as a game shows a form - given focus as a key gives it: its text all picked, so what is
    /// typed replaces it.
    fn focused_field(world: &mut AbyssWorld, field: impl Bundle) -> Entity {
        focused_field_of_height(world, field, 30.0)
    }

    /// [`focused_field`], `height` pixels high.
    fn focused_field_of_height(world: &mut AbyssWorld, field: impl Bundle, height: f32) -> Entity {
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        let entity = bevy.spawn((sized_node(200.0, height), field, ChildOf(root))).id();
        let modal = UiDocument { document: [3, 3], modal: true, ..UiDocument::default() };
        let owner = bevy.spawn(modal).id();
        show(bevy, root, owner).unwrap();
        frames(world, 2);
        let mut focus = world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>();
        focus.set(entity, bevy_input_focus::FocusCause::Navigated);
        frames(world, 2);
        let _ = events(world);
        entity
    }

    /// What a field shows, as typed.
    fn shown(world: &AbyssWorld, field: Entity) -> String {
        world.bevy_world().get::<bevy_text::EditableText>(field).unwrap().value().to_string()
    }

    /// A field's line taller than its box shows in the box's middle, and stays there as each
    /// character is typed, where it jumped up and down by turns.
    #[test]
    fn a_line_taller_than_its_field_stays_in_its_middle() {
        let (mut world, _) = menu(false, false);
        // A 20 px font's line is 24 px high (bevy_text 0.20.1, `LineHeight::RelativeToFont(1.2)`).
        let field = focused_field_of_height(&mut world, UiTextField::default(), 20.0);
        let mut offsets = Vec::new();
        for character in ["g", "f", "g", "f"] {
            type_text(&mut world, character);
            let editable = world.bevy_world().get::<bevy_text::EditableText>(field).unwrap();
            offsets.push(editable.viewport.offset.y);
        }
        assert_eq!(shown(&world, field), "gfgf");
        let editable = world.bevy_world().get::<bevy_text::EditableText>(field).unwrap();
        let line = editable.editor.try_layout().unwrap().height();
        let middle = (line - editable.viewport.size.y) / 2.0;
        assert!(middle > 0.0, "the line, {line}, is taller than the box");
        assert_eq!(offsets, [middle; 4]);
    }

    /// Backspace pressed and let go of, as a keyboard's is.
    fn backspace(world: &mut AbyssWorld) {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::{Key as Logical, KeyCode, KeyboardInput};
        let bevy = world.bevy_world_mut();
        let mut windows = bevy.query_filtered::<Entity, With<bevy_window::PrimaryWindow>>();
        let window = windows.single(bevy).unwrap();
        for state in [ButtonState::Pressed, ButtonState::Released] {
            world.bevy_world_mut().write_message(KeyboardInput {
                key_code: KeyCode::Backspace,
                logical_key: Logical::Backspace,
                state,
                text: None,
                repeat: false,
                window,
            });
            frames(world, 1);
        }
    }

    /// A password field shows a dot for each character and holds what was typed, read by the game
    /// and heard as it changes, whether typed, taken away or set by code; showing its text again,
    /// as a show-password button does, is no change. An input method composes nothing into it.
    #[test]
    fn a_password_field_shows_dots_and_holds_what_is_typed() {
        let (mut world, _) = menu(false, false);
        let field =
            focused_field(&mut world, UiTextField { password: true, ..UiTextField::default() });
        type_text(&mut world, "pass\u{2022}");
        assert_eq!(shown(&world, field), "\u{2022}".repeat(4), "dots, never the letters");
        // Pasted with other characters, a dot would be held as one: the paste is refused whole.
        let mut editable =
            world.bevy_world_mut().get_mut::<bevy_text::EditableText>(field).unwrap();
        editable.queue_edit(bevy_text::TextEdit::Insert("x\u{2022}y".into()));
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "\u{2022}".repeat(4));
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("pass"));
        assert!(events(&mut world).contains(&(field, ui_event_kind::TEXT_CHANGED, 0.0)));
        if cfg!(not(any(target_os = "android", target_os = "ios"))) {
            assert!(!input_method(&mut world), "no input method composes into it");
        }

        backspace(&mut world);
        arrow_left(&mut world);
        type_text(&mut world, "X");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("paXs"));
        assert_eq!(shown(&world, field), "\u{2022}".repeat(4));

        crate::ui::set_text(world.bevy_world_mut(), field, "secret").unwrap();
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "\u{2022}".repeat(6), "set by code, shown as dots");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("secret"));
        assert!(events(&mut world).contains(&(field, ui_event_kind::TEXT_CHANGED, 0.0)));

        set_password(world.bevy_world_mut(), field, false).unwrap();
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "secret", "shown again");
        assert!(!password_of(world.bevy_world(), field).unwrap());
        type_text(&mut world, "!");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("secret!"));
        set_password(world.bevy_world_mut(), field, true).unwrap();
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "\u{2022}".repeat(7), "hidden again");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("secret!"));
        let heard = events(&mut world);
        assert_eq!(heard, [(field, ui_event_kind::TEXT_CHANGED, 0.0)], "the \"!\" alone");
    }

    /// What a phone's keyboard gives a password field whole reaches it as text and shows as dots,
    /// the caret between the same characters, and the keyboard is told the field's own text back.
    #[test]
    fn a_phone_keyboard_s_text_reaches_a_password_field() {
        use crate::ui::controls::{field_selection, put_field_text};
        let (mut world, _) = menu(false, false);
        let field =
            focused_field(&mut world, UiTextField { password: true, ..UiTextField::default() });
        let typed = "a\u{1F600}b";
        put_field_text(world.bevy_world_mut(), field, typed, (5, 5));
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "\u{2022}".repeat(3));
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some(typed));
        let found = world.bevy_world().get_entity(field).unwrap();
        assert_eq!(field_selection(found), Some((5, 5)), "after the emoji, its 4 bytes counted");
        assert!(events(&mut world).contains(&(field, ui_event_kind::TEXT_CHANGED, 0.0)));
    }

    /// Copying and cutting are dropped from a password field before Bevy applies them, and its
    /// other edits kept; a text field's own are left alone. Run on the queued edits alone, as a
    /// copy that went through would reach the system's clipboard.
    #[test]
    fn a_password_field_is_never_copied_or_cut() {
        use bevy_ecs::system::RunSystemOnce;
        use bevy_text::{EditableText, TextEdit};
        let mut bevy = World::new();
        let mut field = |password: bool| {
            let mut editable = EditableText::new("\u{2022}\u{2022}");
            for edit in [TextEdit::Copy, TextEdit::Cut, TextEdit::Insert("x".into())] {
                editable.queue_edit(edit);
            }
            bevy.spawn((UiTextField { password, ..UiTextField::default() }, editable)).id()
        };
        let (password, text) = (field(true), field(false));
        bevy.run_system_once(crate::ui::controls::no_copying_passwords).unwrap();
        let queued = |entity: Entity| {
            let editable = bevy.get::<EditableText>(entity).unwrap();
            editable.pending_edits.iter().map(|edit| format!("{edit:?}")).collect::<Vec<_>>()
        };
        // A new editor starts with its caret moved to its end.
        assert_eq!(queued(password), ["TextEnd(false)", "Insert(\"x\")"]);
        assert_eq!(queued(text), ["TextEnd(false)", "Copy", "Cut", "Insert(\"x\")"]);
    }

    /// A password field of digits, a PIN, takes digits alone, and no field takes the dot it shows,
    /// which would read as a character it held; what is no text field has no Password.
    #[test]
    fn a_pin_takes_digits_alone() {
        let (mut world, menu) = menu(false, false);
        let pin = UiTextField {
            password: true,
            content: UiTextContent::Digits,
            ..UiTextField::default()
        };
        let field = focused_field(&mut world, pin);
        type_text(&mut world, "12a3\u{2022}");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("123"));
        assert_eq!(shown(&world, field), "\u{2022}".repeat(3));
        assert!(matches!(
            set_password(world.bevy_world_mut(), menu.play, true),
            Err(AbyssError::InvalidUiRequest(_))
        ));
        assert!(matches!(
            password_of(world.bevy_world(), menu.play),
            Err(AbyssError::InvalidUiRequest(_))
        ));
    }

    /// The number a number field holds.
    fn number(world: &AbyssWorld, field: Entity) -> f64 {
        world.bevy_world().get::<UiNumberField>(field).unwrap().value
    }

    /// The left arrow pressed and let go of, as a keyboard's is: what moves a field's caret.
    fn arrow_left(world: &mut AbyssWorld) {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::{Key as Logical, KeyCode, KeyboardInput};
        let bevy = world.bevy_world_mut();
        let mut windows = bevy.query_filtered::<Entity, With<bevy_window::PrimaryWindow>>();
        let window = windows.single(bevy).unwrap();
        for state in [ButtonState::Pressed, ButtonState::Released] {
            world.bevy_world_mut().write_message(KeyboardInput {
                key_code: KeyCode::ArrowLeft,
                logical_key: Logical::ArrowLeft,
                state,
                text: None,
                repeat: false,
                window,
            });
            frames(world, 1);
        }
    }

    /// Whether the window's input method is on.
    fn input_method(world: &mut AbyssWorld) -> bool {
        let bevy = world.bevy_world_mut();
        let mut windows =
            bevy.query_filtered::<&bevy_window::Window, With<bevy_window::PrimaryWindow>>();
        windows.single(bevy).unwrap().ime_enabled
    }

    /// A Digits field takes digits alone, in whatever script, and the game reads them as 0 to 9; an
    /// input method composes no letters into it, as it does into a text field.
    #[test]
    fn a_digits_field_takes_digits_alone() {
        let (mut world, menu) = menu(true, false);
        for _ in 0..3 {
            tap(&mut world, Key::ArrowDown);
        }
        assert_eq!(has_focus(&world), Some(menu.name));
        assert!(input_method(&mut world), "on for text");
        let field = UiTextField { content: UiTextContent::Digits, ..UiTextField::default() };
        let field = focused_field(&mut world, field);
        assert!(!input_method(&mut world), "off for digits");
        type_text(&mut world, "a1 b2-\u{0663}");
        assert_eq!(shown(&world, field), "12\u{0663}", "shown as typed");
        assert_eq!(text_of(world.bevy_world(), field).unwrap().as_deref(), Some("123"));
    }

    /// A number field takes a number as it is typed, heard as each one is; what more typing cannot
    /// make a number is refused, its caret left where it was.
    #[test]
    fn a_number_field_takes_a_number_and_refuses_the_rest() {
        let (mut world, _) = menu(false, false);
        let field = focused_field(&mut world, UiNumberField::default());
        assert_eq!(shown(&world, field), "0");
        type_text(&mut world, "-12");
        assert_eq!(shown(&world, field), "-12");
        assert_eq!(number(&world, field), -12.0);
        let heard = events(&mut world);
        assert!(heard.contains(&(field, ui_event_kind::CHANGED, -1.0)), "{heard:?}");
        assert!(heard.contains(&(field, ui_event_kind::CHANGED, -12.0)), "{heard:?}");
        assert!(!heard.iter().any(|&(_, kind, _)| kind == ui_event_kind::TEXT_CHANGED));

        arrow_left(&mut world);
        type_text(&mut world, "-x.");
        assert_eq!(shown(&world, field), "-12", "a minus after a digit, a letter, a fraction");
        assert!(events(&mut world).is_empty(), "nothing changed");
        type_text(&mut world, "3");
        assert_eq!(shown(&world, field), "-132", "typed where the caret was");
        assert_eq!(number(&world, field), -132.0);
    }

    /// A decimal typed with either separator is written with the system's, and read the same.
    #[test]
    fn a_decimal_is_written_with_the_system_s_separator() {
        let (mut world, _) = menu(false, false);
        let comma = SystemNumbers { separator: ',', zero: '0' };
        world.bevy_world_mut().insert_resource(comma);
        let field = UiNumberField { content: UiNumberContent::Decimal, ..UiNumberField::default() };
        let field = focused_field(&mut world, field);
        type_text(&mut world, "2.5");
        assert_eq!(shown(&world, field), "2,5");
        assert_eq!(number(&world, field), 2.5);
        type_text(&mut world, ",");
        assert_eq!(shown(&world, field), "2,5", "one separator");
        type_text(&mut world, "7");
        assert_eq!(shown(&world, field), "2,57");
        assert_eq!(number(&world, field), 2.57);
    }

    /// A number out of its field's range is typed but not heard, and is kept in the range as the
    /// field is submitted or left; a field that takes no number below zero takes no minus.
    #[test]
    fn a_number_is_kept_in_its_range_as_the_field_is_finished() {
        let (mut world, _) = menu(false, false);
        let range = UiNumberField {
            value: 50.0,
            min: Some(10.0),
            max: Some(100.0),
            ..UiNumberField::default()
        };
        let field = focused_field(&mut world, range);
        type_text(&mut world, "-5");
        assert_eq!(shown(&world, field), "5", "no minus where nothing below zero is taken");
        assert_eq!(number(&world, field), 50.0, "five is below ten");
        assert!(events(&mut world).is_empty());
        tap(&mut world, Key::Enter);
        assert_eq!(shown(&world, field), "10");
        assert_eq!(number(&world, field), 10.0);
        let heard = events(&mut world);
        assert!(heard.contains(&(field, ui_event_kind::CHANGED, 10.0)), "{heard:?}");
        assert!(heard.iter().any(|&(at, kind, _)| at == field && kind == ui_event_kind::SUBMITTED));

        type_text(&mut world, "0700");
        assert_eq!(shown(&world, field), "100700");
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "100", "left, it is kept at its maximum");
        assert_eq!(number(&world, field), 100.0);
    }

    /// A number field emptied, or left with a minus alone, says the number it held as it is left.
    #[test]
    fn a_number_field_left_empty_says_its_number_again() {
        let (mut world, _) = menu(false, false);
        let seven = UiNumberField { value: 7.0, ..UiNumberField::default() };
        let field = focused_field(&mut world, seven);
        type_text(&mut world, "-");
        assert_eq!(shown(&world, field), "-");
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>().clear();
        frames(&mut world, 2);
        assert_eq!(shown(&world, field), "7");
        assert_eq!(number(&world, field), 7.0);
    }

    /// A number set by the game's code is kept as its field keeps one and written as the system
    /// writes it, unheard; one that is no number is left out.
    #[test]
    fn a_number_set_by_code_is_written_as_the_system_writes_it() {
        let (mut world, _) = menu(false, false);
        let arabic = SystemNumbers { separator: '\u{066B}', zero: '\u{0660}' };
        world.bevy_world_mut().insert_resource(arabic);
        let decimal = UiNumberField {
            content: UiNumberContent::Decimal,
            max: Some(10.0),
            ..UiNumberField::default()
        };
        let field = focused_field(&mut world, decimal);
        set_value(world.bevy_world_mut(), field, 3.5).unwrap();
        frames(&mut world, 1);
        assert_eq!(shown(&world, field), "\u{0663}\u{066B}\u{0665}");
        assert_eq!(value_of(world.bevy_world(), field).unwrap(), (ValueKind::Number, 3.5));
        set_value(world.bevy_world_mut(), field, 12.0).unwrap();
        set_value(world.bevy_world_mut(), field, f64::NAN).unwrap();
        frames(&mut world, 1);
        assert_eq!(number(&world, field), 10.0, "kept at its maximum, and no number left out");
        assert!(events(&mut world).is_empty(), "code setting a number is not heard");
    }

    /// A press of the pointer's primary button on `on`, as picking reports one.
    fn press_on(world: &mut AbyssWorld, on: Entity) {
        use bevy_picking::events::{Pointer, PointerPress};
        use bevy_picking::pointer::{Location, PointerButton, PointerId};
        let bevy = world.bevy_world_mut();
        let target = bevy_camera::RenderTarget::Image(bevy_camera::ImageRenderTarget {
            handle: bevy_asset::Handle::default(),
            scale_factor: 1.0,
        })
        .normalize(None)
        .unwrap();
        let hit = bevy_picking::backend::HitData::new(on, 0.0, None, None);
        let pointer = Pointer::new(PointerId::Mouse, Location { target, position: Vec2::ZERO });
        let button = PointerButton::Primary;
        bevy.trigger(PointerPress { entity: on, pointer, button, hit, count: 1 });
        bevy.flush();
        frames(world, 1);
    }

    /// On a phone a press on a document where nothing takes focus keeps a text field's, so its
    /// keyboard stays open, and one on the game outside every document lets go of it; on a desktop
    /// a click away lets go of it.
    #[test]
    fn a_press_beside_a_field_keeps_it_on_a_phone() {
        use bevy_input_focus::{FocusCause, InputFocus};
        let (mut world, _) = menu(false, false);
        let field = focused_field(&mut world, UiTextField::default());
        let root = world.bevy_world().get::<crate::ui::DocumentPart>(field).unwrap().root;
        let focus = |world: &AbyssWorld| world.bevy_world().resource::<InputFocus>().get();

        world.bevy_world_mut().insert_resource(PressKeepsField(false));
        press_on(&mut world, root);
        assert_eq!(focus(&world), None, "a desktop's click away");

        world.bevy_world_mut().resource_mut::<InputFocus>().set(field, FocusCause::Navigated);
        world.bevy_world_mut().insert_resource(PressKeepsField(true));
        press_on(&mut world, root);
        assert_eq!(focus(&world), Some(field), "kept on a phone");

        let outside = world.bevy_world_mut().spawn_empty().id();
        press_on(&mut world, outside);
        assert_eq!(focus(&world), None, "a press on the game lets go of it");
    }

    /// Where an element's center is drawn, down from the top of the window.
    fn drawn_y(world: &AbyssWorld, element: Entity) -> f32 {
        world.bevy_world().get::<bevy_ui::UiGlobalTransform>(element).unwrap().translation.y
    }

    /// While a phone's keyboard covers the field that has focus, what is in the documents on the
    /// screen moves up together until the field shows just above it, and back as it closes, while
    /// each document's root, the screen it is drawn on, stays; a field it does not cover moves
    /// nothing.
    #[test]
    fn documents_move_up_above_a_keyboard_covering_the_field() {
        let (mut world, menu) = menu(false, false);
        let bevy = world.bevy_world_mut();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                justify_content: bevy_ui::JustifyContent::FlexEnd,
                ..Node::default()
            })
            .id();
        let field =
            bevy.spawn((sized_node(200.0, 30.0), UiTextField::default(), ChildOf(root))).id();
        let modal = UiDocument { document: [3, 3], modal: true, ..UiDocument::default() };
        let owner = bevy.spawn(modal).id();
        show(bevy, root, owner).unwrap();
        frames(&mut world, 2);
        let mut focus = world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>();
        focus.set(field, bevy_input_focus::FocusCause::Navigated);
        frames(&mut world, 2);
        let (field_at, play_at) = (drawn_y(&world, field), drawn_y(&world, menu.play));
        let (root_at, menu_root_at) = (drawn_y(&world, root), drawn_y(&world, menu.root));
        let half = world.bevy_world().get::<bevy_ui::ComputedNode>(field).unwrap().size().y / 2.0;
        assert_eq!(field_at + half, 720.0, "at the bottom of the window");

        world
            .bevy_world_mut()
            .insert_resource(ScreenKeyboard { bottom: 300.0, ..ScreenKeyboard::default() });
        frames(&mut world, 1);
        let lifted = drawn_y(&world, field);
        assert_eq!(lifted + half, 720.0 - 300.0 - 12.0, "its bottom just above the keyboard");
        assert_eq!(drawn_y(&world, menu.play), play_at - (field_at - lifted), "the rest with it");
        assert_eq!(drawn_y(&world, root), root_at, "the field's root stays");
        assert_eq!(drawn_y(&world, menu.root), menu_root_at, "and the other document's");
        frames(&mut world, 2);
        assert_eq!(drawn_y(&world, field), lifted, "moved once, not again each frame");

        world
            .bevy_world_mut()
            .insert_resource(ScreenKeyboard { bottom: 0.0, ..ScreenKeyboard::default() });
        frames(&mut world, 1);
        assert_eq!(drawn_y(&world, field), field_at, "back as it closes");

        let mut focus = world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>();
        focus.set(menu.name, bevy_input_focus::FocusCause::Navigated);
        world
            .bevy_world_mut()
            .insert_resource(ScreenKeyboard { bottom: 300.0, ..ScreenKeyboard::default() });
        frames(&mut world, 1);
        assert_eq!(drawn_y(&world, menu.play), play_at, "a keyboard below the field moves nothing");
    }

    /// A phone's keyboard shows the keys a field takes: digits alone for Digits and a number none
    /// below zero, the separator with them for a decimal, digits and punctuation for a number that
    /// takes a minus, which a pad of digits has none of; a phone's, an email address's and a web
    /// address's for those; letters for Text; a password's letters for a password field, its digits
    /// for a PIN; and none for what is no field.
    #[test]
    fn each_field_asks_for_the_keys_it_takes() {
        use crate::ui::keyboard::{Keys, keys_for};

        let mut world = World::new();
        let text = |content| UiTextField { content, ..UiTextField::default() };
        let secret = |content| UiTextField { content, password: true, ..UiTextField::default() };
        let number = |content, min| UiNumberField { content, min, ..UiNumberField::default() };
        let fields = [
            (world.spawn(text(UiTextContent::Text)).id(), Some(Keys::Text)),
            (world.spawn(text(UiTextContent::Digits)).id(), Some(Keys::Digits)),
            (world.spawn(text(UiTextContent::Phone)).id(), Some(Keys::Phone)),
            (world.spawn(text(UiTextContent::Email)).id(), Some(Keys::Email)),
            (world.spawn(text(UiTextContent::Url)).id(), Some(Keys::Url)),
            (world.spawn(secret(UiTextContent::Text)).id(), Some(Keys::Password)),
            (world.spawn(secret(UiTextContent::Email)).id(), Some(Keys::Password)),
            (world.spawn(secret(UiTextContent::Digits)).id(), Some(Keys::Pin)),
            (world.spawn(number(UiNumberContent::Integer, Some(0.0))).id(), Some(Keys::Digits)),
            (world.spawn(number(UiNumberContent::Decimal, Some(0.0))).id(), Some(Keys::Decimal)),
            (world.spawn(number(UiNumberContent::Integer, Some(-5.0))).id(), Some(Keys::Signed)),
            (world.spawn(number(UiNumberContent::Decimal, None)).id(), Some(Keys::Signed)),
            (world.spawn(Node::default()).id(), None),
        ];
        for (field, keys) in fields {
            assert_eq!(keys_for(&world, field), keys);
        }
    }

    /// A keyboard the engine does not show itself is told the field that has focus, the keys it
    /// takes and where it is drawn, in the window's pixels, and a number that changes as focus
    /// comes to a field and as the field that has it is pressed again: once for a press that
    /// brings it focus, and not again each frame it keeps it. Nothing once focus leaves for what
    /// is no field; no place for a field on a panel in the world, drawn on a texture.
    #[test]
    fn another_keyboard_is_told_the_field_and_each_ask() {
        use bevy_input_focus::{FocusCause, InputFocus};

        use crate::ui::keyboard::{Keys, typing};

        let (mut world, menu) = menu(false, false);
        assert_eq!(typing(world.bevy_world()), None, "no field has focus");
        let email = UiTextField { content: UiTextContent::Email, ..UiTextField::default() };
        let field = focused_field(&mut world, email);
        let first = typing(world.bevy_world()).expect("the field has focus");
        assert_eq!((first.field, first.keys), (field, Keys::Email));
        // 200 by 30 in the document's units, which the reference resolution scales by 2/3 here.
        assert_eq!(first.rect, [0.0, 0.0, 133.0, 20.0], "at its document's top-left, as drawn");

        let focus = |world: &mut AbyssWorld, on: Entity| {
            world.bevy_world_mut().resource_mut::<InputFocus>().set(on, FocusCause::Navigated);
            frames(world, 1);
        };
        focus(&mut world, menu.play);
        assert_eq!(typing(world.bevy_world()), None, "a button has focus");
        focus(&mut world, field);
        let back = typing(world.bevy_world()).unwrap().asked;
        assert_eq!(back, first.asked.wrapping_add(1), "focus come back asks again");
        frames(&mut world, 2);
        assert_eq!(typing(world.bevy_world()).unwrap().asked, back, "not each frame it keeps it");

        press_on(&mut world, field);
        let pressed = typing(world.bevy_world()).unwrap().asked;
        assert_eq!(pressed, back.wrapping_add(1), "pressed again, a closed keyboard asked back");
        focus(&mut world, menu.play);
        press_on(&mut world, field);
        assert_eq!(typing(world.bevy_world()).map(|typing| typing.field), Some(field));
        let brought = typing(world.bevy_world()).unwrap().asked;
        assert_eq!(brought, pressed.wrapping_add(1), "a press bringing focus is one ask");

        let bevy = world.bevy_world_mut();
        let panel = bevy.spawn(crate::ui::panel::UiPanel::default()).id();
        let root = bevy.spawn(Node::default()).id();
        let on_panel = bevy.spawn((sized_node(200.0, 30.0), UiTextField::default(), ChildOf(root)));
        let on_panel = on_panel.id();
        show(bevy, root, panel).unwrap();
        frames(&mut world, 2);
        focus(&mut world, on_panel);
        let told = typing(world.bevy_world()).unwrap();
        assert_eq!((told.field, told.keys, told.rect), (on_panel, Keys::Text, [0.0; 4]));
    }

    /// What a browser's page dresses its keyboard's field by: each kind of keys its own name, which
    /// `abyss-web.js` reads; a field's place on the page in the page's pixels, from its middle and
    /// size in the window's; and a caret given and read in the UTF-16 units a page counts.
    #[test]
    fn a_pages_keyboard_is_told_the_field_as_the_page_counts() {
        use bevy_math::Vec2;

        use crate::ui::keyboard::{Keys, bytes_at, page_rect, units_at};

        let names = [
            Keys::Text,
            Keys::Digits,
            Keys::Decimal,
            Keys::Signed,
            Keys::Phone,
            Keys::Email,
            Keys::Url,
            Keys::Password,
            Keys::Pin,
        ]
        .map(Keys::page_name);
        assert_eq!(
            names,
            ["text", "digits", "decimal", "signed", "phone", "email", "url", "password", "pin"]
        );
        let page = include_str!("../../../../../dotnet/build/player-web/page/abyss-web.js");
        for name in names {
            assert!(
                page.contains(&format!("  {name}: {{ type:")),
                "abyss-web.js has no keys {name}"
            );
        }

        assert_eq!(
            page_rect(Vec2::new(300.0, 100.0), Vec2::new(200.0, 40.0), 2.0),
            [100.0, 40.0, 100.0, 20.0]
        );

        // An emoji is two UTF-16 units and four bytes.
        let text = "a😀b";
        assert_eq!((units_at(text, 1), units_at(text, 5), units_at(text, 6)), (1, 3, 4));
        assert_eq!((bytes_at(text, 1), bytes_at(text, 3), bytes_at(text, 9)), (1, 5, 6));
    }

    /// A phone keyboard's return key, and Done, are Enter with no key under it, told from a
    /// hardware keyboard's Enter, which the UI map's Submit is, and from a line break typed.
    #[test]
    fn the_screen_keyboards_return_is_enter_with_no_key_under_it() {
        use bevy_input::ButtonState;
        use bevy_input::keyboard::{Key, KeyCode, KeyboardInput, NativeKeyCode};

        use crate::ui::keyboard::is_screen_return;

        let input = |key_code, logical_key| KeyboardInput {
            key_code,
            logical_key,
            state: ButtonState::Pressed,
            text: None,
            repeat: false,
            window: Entity::PLACEHOLDER,
        };
        let unidentified = KeyCode::Unidentified(NativeKeyCode::Unidentified);
        assert!(is_screen_return(&input(unidentified, Key::Enter)));
        assert!(!is_screen_return(&input(KeyCode::Enter, Key::Enter)), "a hardware keyboard's");
        assert!(!is_screen_return(&input(unidentified, Key::Character("\n".into()))));
    }

    /// While a phone's keyboard slides in or out, the documents go from where they were as it
    /// began to where its end needs them, as far along as it is: all the way through its slide, and
    /// not only while its edge passes the field.
    #[test]
    fn documents_slide_with_the_keyboard() {
        let (mut world, _) = menu(false, false);
        let bevy = world.bevy_world_mut();
        let root = bevy
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                flex_direction: FlexDirection::Column,
                justify_content: bevy_ui::JustifyContent::FlexEnd,
                ..Node::default()
            })
            .id();
        let field =
            bevy.spawn((sized_node(200.0, 30.0), UiTextField::default(), ChildOf(root))).id();
        let modal = UiDocument { document: [3, 3], modal: true, ..UiDocument::default() };
        let owner = bevy.spawn(modal).id();
        show(bevy, root, owner).unwrap();
        frames(&mut world, 2);
        let mut focus = world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocus>();
        focus.set(field, bevy_input_focus::FocusCause::Navigated);
        frames(&mut world, 2);
        let at_rest = drawn_y(&world, field);
        let keyboard = |world: &mut AbyssWorld, bottom: f32, to: f32, progress: f32| {
            world.bevy_world_mut().insert_resource(ScreenKeyboard { bottom, to, progress });
            frames(world, 1);
            at_rest - drawn_y(world, field)
        };
        let full = keyboard(&mut world, 300.0, 300.0, 1.0);
        assert!(full > 0.0, "a keyboard 300 high covers the field");
        keyboard(&mut world, 0.0, 0.0, 1.0);

        // Its edge is far below the field halfway up, and the documents are halfway up anyway.
        assert_eq!(keyboard(&mut world, 0.0, 300.0, 0.0), 0.0);
        assert_eq!(keyboard(&mut world, 150.0, 300.0, 0.5), full / 2.0);
        assert_eq!(keyboard(&mut world, 300.0, 300.0, 1.0), full);
        // And back down, from where they were as it began to slide.
        assert_eq!(keyboard(&mut world, 300.0, 0.0, 0.0), full);
        assert_eq!(keyboard(&mut world, 280.0, 0.0, 0.25), full * 0.75);
        assert_eq!(keyboard(&mut world, 0.0, 0.0, 1.0), 0.0);
    }
}

/// A document being edited: its elements a draft nothing queries, drawn on the canvas as a copy
/// made again as the draft changes, laid out for the canvas's screen, styled as a game shows it,
/// and found by a point on it.
mod canvas {
    use bevy_asset::{Assets, Handle};
    use bevy_camera::Camera;
    use bevy_camera::visibility::Visibility;
    use bevy_ecs::prelude::*;
    use bevy_image::Image;
    use bevy_math::Vec2;
    use bevy_render::render_resource::TextureFormat;
    use bevy_ui::{ComputedNode, Node, UiScale, UiTargetCamera, Val};

    use crate::scene::{InScene, move_to};
    use crate::ui::canvas::{
        Canvas, CanvasPart, Laid, UiDraft, corners, held, held_states, hide, hold, laid, pick,
        set_draft, show_in, styled,
    };
    use crate::ui::rules::{self, Ruled};
    use crate::ui::{DocumentPart, UiClasses, UiStyleSheets};
    use crate::world::{AbyssWorld, WorldSetup};

    /// A world reading from a folder of the project's with the files given; and the folder.
    fn project(name: &str, files: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
        let root =
            std::env::temp_dir().join(format!("abyss-ui-canvas-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        for (path, text) in files {
            let file = root.join(path);
            std::fs::create_dir_all(file.parent().unwrap()).unwrap();
            std::fs::write(file, text).unwrap();
        }
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
        // What sizes a camera to what it draws into, which a world with no renderer is not given.
        world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
        world.update_bevy().unwrap();
        (world, root)
    }

    /// A picture `width` by `height` pixels to draw into.
    fn picture(world: &mut World, width: u32, height: u32) -> Handle<Image> {
        let image = Image::new_target_texture(width, height, TextureFormat::Rgba8UnormSrgb, None);
        world.resource_mut::<Assets<Image>>().add(image)
    }

    /// A draft scene holding a screen with a box 200 by 100 pixels in it, 300 from its left and 40
    /// from its top; and the scene, the screen and the box.
    fn document(world: &mut World) -> (Entity, Entity, Entity) {
        let scene = crate::scene::create(world, "menu", "ui/menu.ui");
        set_draft(world, scene, true).unwrap();
        let screen = world
            .spawn(Node {
                width: Val::Percent(100.0),
                height: Val::Percent(100.0),
                ..Node::default()
            })
            .id();
        move_to(world, screen, Some(scene)).unwrap();
        let block = world
            .spawn((
                Node {
                    position_type: bevy_ui::PositionType::Absolute,
                    left: Val::Px(300.0),
                    top: Val::Px(40.0),
                    width: Val::Px(200.0),
                    height: Val::Px(100.0),
                    ..Node::default()
                },
                UiClasses("wide".into()),
                ChildOf(screen),
            ))
            .id();
        world.flush();
        (scene, screen, block)
    }

    /// A frame, the canvas's camera sized to its picture first as Bevy's renderer sizes it
    /// (bevy_render 0.20.1, `src/camera.rs:390-395`), which a world without one does not.
    fn frame(world: &mut AbyssWorld) {
        let bevy = world.bevy_world_mut();
        if let Some(camera) = bevy.get_resource::<Canvas>().map(Canvas::camera)
            && let Some(bevy_camera::RenderTarget::Image(target)) =
                bevy.get::<bevy_camera::RenderTarget>(camera).cloned()
            && let Some(size) =
                bevy.resource::<Assets<Image>>().get(&target.handle).map(Image::size)
        {
            bevy.get_mut::<Camera>(camera).unwrap().computed.target_info =
                Some(bevy_camera::RenderTargetInfo {
                    physical_size: size,
                    scale_factor: target.scale_factor,
                });
        }
        world.update_bevy().unwrap();
    }

    /// Frames until `done`, or panics.
    fn until(world: &mut AbyssWorld, done: impl Fn(&World) -> bool) {
        for _ in 0..500 {
            frame(world);
            if done(world.bevy_world()) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    }

    /// The copy drawn for `draft`, once it is laid out.
    fn drawn(world: &World, draft: Entity) -> Option<Entity> {
        let drawn = world.get_resource::<Canvas>()?.drawn_for(draft)?;
        (world.get::<ComputedNode>(drawn)?.size() != Vec2::ZERO).then_some(drawn)
    }

    /// The width of the copy drawn for `draft`, once it is laid out.
    fn width(world: &World, draft: Entity) -> Option<f32> {
        drawn(world, draft).map(|copy| world.get::<ComputedNode>(copy).unwrap().size().x)
    }

    /// A dropdown held open on the canvas shows its list where it opens, under it, focus left where
    /// it was; the document's top held as on a phone has the class `touch`, and the dropdown open
    /// again in the middle of the screen over its backdrop; let go, each is as it was.
    #[test]
    fn a_dropdown_is_held_open_and_a_document_as_on_a_phone() {
        use crate::ui::dropdown::{UiDropdown, UiDropdownList, UiDropdownOption, is_open};
        use bevy_flair::style::components::ClassList;

        let (mut world, folder) = project("dropdown", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(block).insert(UiDropdown::default());
        let list = bevy
            .spawn((
                Node { position_type: bevy_ui::PositionType::Absolute, ..Node::default() },
                UiDropdownList,
                ChildOf(block),
            ))
            .id();
        for words in ["A", "B"] {
            bevy.spawn((
                Node { width: Val::Px(100.0), height: Val::Px(30.0), ..Node::default() },
                bevy_ui::widget::Text::new(words),
                UiDropdownOption,
                ChildOf(list),
            ));
        }
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some());
        world.bevy_world_mut().resource_mut::<bevy_input_focus::InputFocusVisible>().0 = true;

        hold(world.bevy_world_mut(), block, held::OPEN);
        until(&mut world, |bevy| {
            drawn(bevy, block).is_some_and(|copy| is_open(bevy, copy).unwrap())
        });
        let copy_of =
            |bevy: &World, draft: Entity| bevy.resource::<Canvas>().drawn_for(draft).unwrap();
        let class = |bevy: &World, entity: Entity, name: &'static str| {
            bevy.get::<ClassList>(entity).is_some_and(|list| list.contains(name))
        };
        let bevy = world.bevy_world();
        assert!(class(bevy, copy_of(bevy, list), "under"));
        assert_eq!(
            bevy.resource::<bevy_input_focus::InputFocus>().get(),
            None,
            "focus left where it was"
        );
        assert!(
            bevy.resource::<bevy_input_focus::InputFocusVisible>().0,
            "its ring left as it was"
        );
        for _ in 0..5 {
            frame(&mut world);
        }
        let bevy = world.bevy_world();
        assert!(is_open(bevy, copy_of(bevy, block)).unwrap(), "kept open with nothing focused");

        hold(world.bevy_world_mut(), screen, held::PHONE);
        until(&mut world, |bevy| class(bevy, copy_of(bevy, list), "centered"));
        let bevy = world.bevy_world();
        assert!(class(bevy, copy_of(bevy, screen), "touch"));
        // Kept open as it is, not made again each frame: the same backdrop frame after frame.
        let backdrop = |world: &mut crate::world::AbyssWorld| {
            let mut backdrops = world
                .bevy_world_mut()
                .query_filtered::<Entity, With<crate::ui::dropdown::DropdownBackdrop>>();
            backdrops.single(world.bevy_world()).unwrap()
        };
        let behind = backdrop(&mut world);
        for _ in 0..3 {
            frame(&mut world);
        }
        assert_eq!(backdrop(&mut world), behind);

        hold(world.bevy_world_mut(), screen, 0);
        hold(world.bevy_world_mut(), block, 0);
        until(&mut world, |bevy| !is_open(bevy, copy_of(bevy, block)).unwrap());
        until(&mut world, |bevy| !class(bevy, copy_of(bevy, screen), "touch"));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// Everything in a draft scene is left out of every query - so nothing lays it out - and so is
    /// what is put in it after, or under what is in it; a scene that is not a draft any more has
    /// none.
    #[test]
    fn a_draft_is_left_out_of_every_query() {
        let (mut world, folder) = project("queries", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        let later = bevy.spawn((Node::default(), ChildOf(block))).id();
        bevy.flush();
        world.update_bevy().unwrap();
        world.update_bevy().unwrap();

        let bevy = world.bevy_world_mut();
        for element in [screen, block, later] {
            assert!(bevy.get::<UiDraft>(element).is_some());
            assert_eq!(bevy.get::<InScene>(element).map(InScene::scene), Some(scene));
            assert_eq!(
                bevy.get::<ComputedNode>(element).unwrap().size(),
                Vec2::ZERO,
                "never laid out"
            );
        }
        let queried: Vec<Entity> = bevy.query_filtered::<Entity, With<Node>>().iter(bevy).collect();
        assert!(![screen, block, later].iter().any(|element| queried.contains(element)));

        set_draft(bevy, scene, false).unwrap();
        assert!(bevy.get::<UiDraft>(block).is_none());
        let _ = std::fs::remove_dir_all(folder);
    }

    /// The draft is drawn on the canvas by a copy of it, laid out as the canvas's screen and drawn
    /// at the picture's size; the draft itself is never laid out, and the canvas's camera draws it.
    #[test]
    fn a_draft_is_drawn_on_the_canvas_as_a_copy() {
        let (mut world, folder) = project("copy", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        let image = picture(bevy, 960, 540);
        show_in(bevy, scene, image, Vec2::new(960.0, 540.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some());
        let first = drawn(world.bevy_world(), block).unwrap();
        assert_eq!(
            world.bevy_world().get::<ComputedNode>(first).unwrap().size(),
            Vec2::new(100.0, 50.0),
            "laid out at the picture's scale from the first frame it is drawn"
        );

        let bevy = world.bevy_world();
        let canvas = bevy.resource::<Canvas>();
        let copy = canvas.drawn_for(block).unwrap();
        let top = canvas.drawn_for(screen).unwrap();
        assert_eq!(canvas.drawn(), &[top]);
        assert_eq!(bevy.get::<CanvasPart>(copy), Some(&CanvasPart { draft: block }));
        assert_eq!(bevy.get::<DocumentPart>(copy), Some(&DocumentPart { root: top }));
        assert_eq!(bevy.get::<ChildOf>(copy).map(ChildOf::parent), Some(top));
        assert_eq!(bevy.get::<UiTargetCamera>(top).map(|target| target.0), Some(canvas.camera()));
        assert!(bevy.get::<UiDraft>(copy).is_none() && bevy.get::<InScene>(copy).is_none());
        // Half the screen's size in the picture, so half the box's.
        assert_eq!(bevy.get::<ComputedNode>(copy).unwrap().size(), Vec2::new(100.0, 50.0));
        assert_eq!(bevy.get::<ComputedNode>(block).unwrap().size(), Vec2::ZERO);

        // As shares of the picture, 960 by 540.
        let at = corners(bevy, block).unwrap().map(|corner| corner * Vec2::new(960.0, 540.0));
        let wanted = [
            Vec2::new(150.0, 20.0),
            Vec2::new(250.0, 20.0),
            Vec2::new(250.0, 70.0),
            Vec2::new(150.0, 70.0),
        ];
        for (corner, wanted) in at.iter().zip(wanted) {
            assert!(corner.distance(wanted) < 1e-3, "{at:?}");
        }
        assert!(corners(bevy, scene).is_none(), "the scene is not drawn");
        let _ = std::fs::remove_dir_all(folder);
    }

    /// An element's preview classes are given its copy on the canvas beside its own, so a panel its
    /// sheet hides until the game opens it is seen as it is edited; the draft, which is saved, keeps
    /// its own classes as they are. An element of a template placed in the document - marked as the
    /// C# scene builder marks what a prefab supplied - is not given its own preview classes.
    #[test]
    fn preview_classes_are_given_the_copy_on_the_canvas_alone() {
        use crate::component::ComponentSpec;
        use crate::ui::UiPreviewClasses;

        let (mut world, folder) = project("preview", &[]);
        let placed = world.register_component(&ComponentSpec::new("PrefabPart", 16, 8)).unwrap();
        let bevy = world.bevy_world_mut();
        let (scene, _, block) = document(bevy);
        bevy.entity_mut(block).insert(UiPreviewClasses("open shown".into()));
        let card = bevy
            .spawn((
                Node::default(),
                UiClasses("card".into()),
                UiPreviewClasses("lifted".into()),
                ChildOf(block),
            ))
            .id();
        bevy.flush();
        world.add_component(card.to_bits(), placed).unwrap();

        let bevy = world.bevy_world_mut();
        let image = picture(bevy, 960, 540);
        show_in(bevy, scene, image, Vec2::new(960.0, 540.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, card).is_some());

        let bevy = world.bevy_world();
        let classes =
            |entity: Entity| bevy.get::<UiClasses>(entity).map(|classes| classes.0.clone());
        let canvas = bevy.resource::<Canvas>();
        assert_eq!(classes(canvas.drawn_for(block).unwrap()).as_deref(), Some("wide open shown"));
        assert_eq!(classes(block).as_deref(), Some("wide"), "the draft as it is saved");
        assert_eq!(
            classes(canvas.drawn_for(card).unwrap()).as_deref(),
            Some("card"),
            "a placed template's"
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// The Animation window's playhead held on the canvas: a clip held on the copy the canvas draws
    /// for the draft's animator writes its curves into the copy alone, never the draft, and let go
    /// of, what it wrote goes back. What a curve would start from is read off the copy, as its sheets
    /// style it: a length in its own unit, and a width the layout works out as wide as it was laid
    /// out; nothing for what an element does not carry.
    #[test]
    fn a_clip_held_on_the_canvas_writes_the_copy_alone() {
        use crate::animation::Animator;
        use crate::model::animation::LengthUnit;
        use bevy_color::{Color, Srgba};
        use bevy_ecs::name::Name;
        use bevy_ui::BackgroundColor;

        let fade = r#"{"abyssClip": 1, "curves": [
            {"path": "Block", "field": "BackgroundColor.a", "keys": [{ "time": 0, "value": 0 }, { "time": 1, "value": 1 }]}
        ]}"#;
        let (mut world, folder) = project("pose", &[("ui/fade.anim", fade)]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(block)
            .insert((Name::new("Block"), BackgroundColor(Color::srgb(1.0, 0.0, 0.0))));
        let bar = bevy
            .spawn((
                Name::new("Bar"),
                Node { min_width: Val::Px(80.0), ..Node::default() },
                ChildOf(block),
            ))
            .id();
        bevy.entity_mut(screen).insert(Animator::default());
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, bar).is_some());
        let clip = world.load_clip("ui/fade.anim").unwrap();

        let shown = |world: &AbyssWorld, entity: Entity, field: &str| {
            world.curve_value(entity.to_bits(), field).unwrap()
        };
        assert_eq!(shown(&world, block, "BackgroundColor.a"), Some((1.0, LengthUnit::Px)));
        assert_eq!(shown(&world, block, "Node.left"), Some((300.0, LengthUnit::Px)));
        assert_eq!(shown(&world, screen, "Node.width"), Some((100.0, LengthUnit::Percent)));
        assert_eq!(shown(&world, bar, "Node.width"), Some((80.0, LengthUnit::Px)), "laid out");
        assert_eq!(shown(&world, bar, "Node.top"), Some((0.0, LengthUnit::Px)));
        assert_eq!(shown(&world, scene, "BackgroundColor.a"), None, "carries none");
        assert!(world.curve_value(block.to_bits(), "Node.display").is_err());

        let alpha = |world: &World, entity: Entity| {
            Srgba::from(world.get::<BackgroundColor>(entity).unwrap().0).alpha
        };
        assert!(world.pose_canvas(screen.to_bits(), clip, 0.5).unwrap());
        until(&mut world, |bevy| {
            drawn(bevy, block).is_some_and(|copy| (alpha(bevy, copy) - 0.5).abs() < 1e-4)
        });
        assert_eq!(alpha(world.bevy_world(), block), 1.0, "the draft is left as it is");
        assert_eq!(
            shown(&world, block, "BackgroundColor.a"),
            Some((0.5, LengthUnit::Px)),
            "what is shown, the copy's"
        );

        assert!(world.end_canvas_pose(screen.to_bits()).unwrap());
        until(&mut world, |bevy| drawn(bevy, block).is_some_and(|copy| alpha(bevy, copy) == 1.0));
        assert!(!world.pose_canvas(block.to_bits(), clip, 0.5).unwrap(), "no animator on its copy");
        assert!(!world.end_canvas_pose(block.to_bits()).unwrap());
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A copy is not shown before it is laid out at its camera's scale: while the camera knows
    /// nothing of what it draws into, the copy waits, and the canvas shows nothing over it.
    #[test]
    fn a_copy_waits_to_be_laid_out_at_its_cameras_scale() {
        let (mut world, folder) = project("waits", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, _, block) = document(bevy);
        let image = picture(bevy, 960, 540);
        show_in(bevy, scene, image, Vec2::new(960.0, 540.0), Vec2::new(1920.0, 1080.0)).unwrap();
        for _ in 0..5 {
            world.update_bevy().unwrap();
        }
        let canvas = world.bevy_world().resource::<Canvas>();
        assert!(canvas.drawn().is_empty(), "nothing shown before it is laid out");
        assert!(canvas.is_styling(), "a copy made, waiting");

        until(&mut world, |bevy| drawn(bevy, block).is_some());
        let copy = drawn(world.bevy_world(), block).unwrap();
        assert_eq!(
            world.bevy_world().get::<ComputedNode>(copy).unwrap().size(),
            Vec2::new(100.0, 50.0)
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A point on the canvas finds what is drawn there, the one on top first; a point on nothing
    /// finds nothing.
    #[test]
    fn a_point_on_the_canvas_finds_what_is_drawn_there() {
        let (mut world, folder) = project("pick", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, screen).is_some());

        // As shares of the picture, 1920 by 1080.
        let bevy = world.bevy_world_mut();
        let share = |x: f32, y: f32| Vec2::new(x / 1920.0, y / 1080.0);
        assert_eq!(pick(bevy, share(400.0, 90.0)), vec![block, screen]);
        assert_eq!(pick(bevy, share(10.0, 10.0)), vec![screen]);
        assert!(pick(bevy, share(5000.0, 10.0)).is_empty());
        let _ = std::fs::remove_dir_all(folder);
    }

    /// How an element is laid out is told in the document's pixels, whatever the picture's and the
    /// reference resolution's scale: an absolute element's place from the inside of its parent's
    /// border, and its shares of that; one in the flow's shares of its parent's content; a top
    /// element's of the screen.
    #[test]
    fn how_an_element_is_laid_out_is_told_in_the_documents_pixels() {
        let (mut world, folder) = project("laid", &[]);
        let bevy = world.bevy_world_mut();
        bevy.insert_resource(crate::ui::pointer::UiReference::default());
        let (scene, screen, block) = document(bevy);
        {
            let mut node = bevy.get_mut::<Node>(screen).unwrap();
            node.border = bevy_ui::UiRect::all(Val::Px(10.0));
            node.padding = bevy_ui::UiRect::all(Val::Px(20.0));
        }
        let flowing = bevy
            .spawn((
                Node { width: Val::Px(50.0), height: Val::Px(30.0), ..Node::default() },
                ChildOf(screen),
            ))
            .id();
        bevy.flush();
        // A screen twice the reference resolution, drawn at a quarter of its pixels: the document's
        // pixels are two of the screen's, and two of them one of the picture's.
        let image = picture(bevy, 960, 540);
        show_in(bevy, scene, image, Vec2::new(960.0, 540.0), Vec2::new(3840.0, 2160.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some() && drawn(bevy, flowing).is_some());

        let bevy = world.bevy_world();
        let canvas = bevy.resource::<Canvas>();
        assert_eq!(
            laid(bevy, block),
            Some(Laid {
                drawn: canvas.drawn_for(block).unwrap(),
                size: Vec2::new(200.0, 100.0),
                offset: Vec2::new(300.0, 40.0),
                within: Vec2::new(1900.0, 1060.0),
                scale: 2.0,
            })
        );
        let flowed = laid(bevy, flowing).unwrap();
        assert_eq!(
            (flowed.size, flowed.offset, flowed.within),
            (Vec2::new(50.0, 30.0), Vec2::new(20.0, 20.0), Vec2::new(1860.0, 1020.0))
        );
        let top = laid(bevy, screen).unwrap();
        assert_eq!(
            (top.drawn, top.size, top.offset, top.within),
            (
                canvas.drawn_for(screen).unwrap(),
                Vec2::new(1920.0, 1080.0),
                Vec2::ZERO,
                Vec2::new(1920.0, 1080.0)
            )
        );
        assert!(laid(bevy, scene).is_none(), "the scene is not drawn");
        assert_eq!(
            laid(bevy, block).unwrap().numbers(),
            [200.0, 100.0, 300.0, 40.0, 1900.0, 1060.0, 2.0],
            "in the order the editor reads them"
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A sheet's blocks are counted as flair counts them: a rule's declarations a block, a rule
    /// nested in it a block of its own with its selector made whole, the rules in `@media` in their
    /// place, and none for a rule flair refuses, one that declares nothing it knows, `@import` or
    /// `@font-face`; each with the line its rule begins on.
    #[test]
    fn a_sheet_is_counted_as_flair_counts_its_blocks() {
        let text = "@import \"base.css\";\n\
                    .a { Width: 1px; }\n\
                    .b { &:hover { color: red; } }\n\
                    @media (min-width: 10px) {\n  .c { height: 2px; }\n}\n\
                    .d { colr: red; }\n\
                    ..bad { width: 3px; }\n\
                    .e { --x: 1px; &.f { color: blue; } }\n\
                    @font-face { font-family: x; }\n\
                    .g { .h { color: red; } }\n\
                    .i { @media (min-width: 1px) { width: 1px; } }\n";
        let known = |name: &str, _: &str| {
            name.starts_with("--") || ["width", "color", "height"].contains(&name)
        };
        let blocks: Vec<(String, u32, Vec<String>)> = rules::scan(text, &known)
            .into_iter()
            .map(|block| (block.selector, block.line, block.declared))
            .collect();
        let own = |selector: &str, line: u32, declared: &[&str]| {
            (selector.to_owned(), line, declared.iter().map(|&name| name.to_owned()).collect())
        };
        assert_eq!(
            blocks,
            vec![
                own(".a", 2, &["width"]),
                own(".b:hover", 3, &["color"]),
                own(".c", 5, &["height"]),
                own(".e", 9, &["--x"]),
                own(".e.f", 9, &["color"]),
                own(".g .h", 11, &["color"]),
                own(".i", 12, &["width"]),
            ]
        );
    }

    /// What a sheet's rule sets on an element drawn on the canvas is found with the rule - its sheet,
    /// its selector as written, the line it begins on - and the value as CSS writes it, a rule
    /// nested in another and the declarations after it as much as the first; what the element holds
    /// itself is no rule's. Held hovered, its `:hover` rule sets what it says, on each copy made of
    /// it after too, and let go no longer; a toggle on stays checked as it is let go, and one
    /// selected as much.
    #[test]
    fn what_a_rule_sets_is_found_with_the_rule() {
        let sheet = "/* The menu. */\n\
                     .wide {\n  width: 50px;\n  &:hover { background-color: #FF0000; }\n  height: 30px;\n}\n\
                     .wide:checked { min-width: 5px; padding: 4px; }\n\
                     .screen { --gap: 7px; }\n\
                     .wide { margin-left: var(--gap); align-items: flex-start; }\n";
        let (mut world, folder) = project("rules", &[("ui/menu.css", sheet)]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen).insert((
            UiStyleSheets { sheets: vec!["ui/menu.css".into()] },
            UiClasses("screen".into()),
        ));
        bevy.entity_mut(block).insert(bevy_ui::Checked);
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| width(bevy, block) == Some(50.0));

        let root = folder.clone();
        let read = move |sheet: &str| std::fs::read_to_string(root.join(sheet)).ok();
        let set = |bevy: &World, css: &str| {
            drawn(bevy, block).and_then(|copy| {
                rules::of(bevy, copy, &read).into_iter().find(|rule| rule.css == css)
            })
        };
        let bevy = world.bevy_world();
        let node = bevy.components().component_id::<Node>().unwrap();
        assert_eq!(
            set(bevy, "width"),
            Some(Ruled {
                component: node,
                name: "Node".into(),
                path: "width".into(),
                css: "width".into(),
                value: "50px".into(),
                sheet: "ui/menu.css".into(),
                selector: Some(".wide".into()),
                line: 2,
                overridden: false,
            })
        );
        let height = set(bevy, "height").unwrap();
        assert_eq!(
            (height.selector.as_deref(), height.line, height.value.as_str()),
            (Some(".wide"), 2, "30px")
        );
        let checked = set(bevy, "min-width").unwrap();
        assert_eq!((checked.selector.as_deref(), checked.line), (Some(".wide:checked"), 7));
        let shorthand = set(bevy, "padding-left").unwrap();
        assert_eq!((shorthand.selector.as_deref(), shorthand.line), (Some(".wide:checked"), 7));
        let spaced = set(bevy, "margin-left").unwrap();
        assert_eq!(
            (spaced.selector.as_deref(), spaced.line, spaced.value.as_str()),
            (Some(".wide"), 9, "7px"),
            "a variable the screen gives it"
        );
        assert_eq!(set(bevy, "align-items").unwrap().value, "flex-start");
        assert!(set(bevy, "left").is_none(), "the element's own left is no rule's");
        assert!(set(bevy, "background-color").is_none(), "nothing is over it");
        assert_eq!(held_states(bevy, block), 0);

        hold(world.bevy_world_mut(), block, held::HOVER);
        assert_eq!(held_states(world.bevy_world(), block), held::HOVER);
        until(&mut world, |bevy| set(bevy, "background-color").is_some());
        let color = set(world.bevy_world(), "background-color").unwrap();
        let background = world.bevy_world().components().component_id::<bevy_ui::BackgroundColor>();
        assert_eq!(
            (Some(color.component), color.path.as_str(), color.value.as_str()),
            (background, "0", "#ff0000")
        );
        assert_eq!((color.selector.as_deref(), color.line), (Some(".wide:hover"), 4));

        // A copy made of it as it changes is held as it is made.
        let first = drawn(world.bevy_world(), block).unwrap();
        world.bevy_world_mut().get_mut::<Node>(block).unwrap().top = Val::Px(41.0);
        until(&mut world, |bevy| drawn(bevy, block).is_some_and(|copy| copy != first));
        assert!(set(world.bevy_world(), "background-color").is_some());

        hold(world.bevy_world_mut(), block, 0);
        until(&mut world, |bevy| set(bevy, "background-color").is_none());
        assert!(set(world.bevy_world(), "min-width").is_some(), "on, as its own Checked says");

        world
            .bevy_world_mut()
            .entity_mut(block)
            .remove::<bevy_ui::Checked>()
            .insert(bevy_ui::Selected);
        hold(world.bevy_world_mut(), block, held::HOVER);
        until(&mut world, |bevy| set(bevy, "background-color").is_some());
        hold(world.bevy_world_mut(), block, 0);
        until(&mut world, |bevy| set(bevy, "background-color").is_none());
        assert!(set(world.bevy_world(), "min-width").is_some(), "on, as its own Selected says");

        // What the element sets over its sheet, as the editor's inspector sets it, the copy drawn
        // sets over the rule too: the rule still named, and the element's own width drawn.
        assert!(!set(world.bevy_world(), "width").unwrap().overridden);
        world.bevy_world_mut().entity_mut(block).insert(crate::ui::UiInline("width".into()));
        until(&mut world, |bevy| set(bevy, "width").is_some_and(|rule| rule.overridden));
        assert_eq!(set(world.bevy_world(), "width").unwrap().value, "50px");
        assert_ne!(width(world.bevy_world(), block), Some(50.0));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A rule after one flair took out - every value of it one flair does not read, or a variable
    /// given a fallback - is found with the rule, its sheet's text counted as flair counts it.
    #[test]
    fn a_rule_after_one_flair_took_out_is_found_with_the_rule() {
        let sheet =
            ".odd { width: banana; }\n.fall { color: var(--x, red); }\n.wide { height: 30px; }\n";
        let (mut world, folder) = project("rules-otherwise", &[("ui/menu.css", sheet)]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen).insert(UiStyleSheets { sheets: vec!["ui/menu.css".into()] });
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| {
            drawn(bevy, block)
                .is_some_and(|copy| bevy.get::<ComputedNode>(copy).unwrap().size().y == 30.0)
        });

        let root = folder.clone();
        let read = move |sheet: &str| std::fs::read_to_string(root.join(sheet)).ok();
        let bevy = world.bevy_world();
        let height = rules::of(bevy, drawn(bevy, block).unwrap(), &read)
            .into_iter()
            .find(|rule| rule.css == "height")
            .unwrap();
        assert_eq!(
            (height.sheet.as_str(), height.selector.as_deref(), height.line, height.value.as_str()),
            ("ui/menu.css", Some(".wide"), 3, "30px")
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// The rules applying to the elements drawn on the canvas are found as flair applies them, each
    /// by its sheet and its line with the elements of the draft it applies to: a rule nested in
    /// another and the declarations after it as the rule's own, one of variables alone, a state's
    /// rule once it is held and not before, and none for a rule that sets nothing. What a selector
    /// can name an element by is its name and its classes.
    #[test]
    fn the_rules_applying_on_the_canvas_are_found_with_their_elements() {
        let sheet = ".wide {\n  width: 50px;\n  &:hover { height: 9px; }\n  height: 30px;\n}\n\
                     .empty { }\n\
                     .screen { --gap: 7px; }\n\
                     .wide:checked { min-width: 5px; }\n";
        let (mut world, folder) = project("matched", &[("ui/menu.css", sheet)]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen).insert((
            UiStyleSheets { sheets: vec!["ui/menu.css".into()] },
            UiClasses("screen".into()),
        ));
        bevy.entity_mut(block).insert(Name::new("Wide"));
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| width(bevy, block) == Some(50.0));

        let root = folder.clone();
        let read = move |sheet: &str| std::fs::read_to_string(root.join(sheet)).ok();
        let found = |bevy: &World| rules::matched(bevy, &bevy.resource::<Canvas>().drafts(), &read);
        let lines = |bevy: &World| {
            found(bevy).into_iter().map(|each| (each.line, each.elements)).collect::<Vec<_>>()
        };
        assert_eq!(lines(world.bevy_world()), vec![(1, vec![block]), (7, vec![screen])]);
        assert!(found(world.bevy_world()).iter().all(|each| each.sheet == "ui/menu.css"));
        let json = rules::matched_json(&found(world.bevy_world()));
        assert!(json.contains(&format!("\"elements\":[{}]", block.to_bits())), "{json}");

        hold(world.bevy_world_mut(), block, held::HOVER);
        until(&mut world, |bevy| found(bevy).iter().any(|each| each.line == 3));
        assert_eq!(
            lines(world.bevy_world()),
            vec![(1, vec![block]), (3, vec![block]), (7, vec![screen])]
        );

        let named = rules::named(world.bevy_world(), drawn(world.bevy_world(), block).unwrap());
        let named = named.unwrap();
        assert_eq!(
            (named.name.as_deref(), named.classes.as_slice()),
            (Some("Wide"), &["wide".to_owned()][..])
        );
        assert!(rules::named_json(Some(&named)).contains("\"classes\":[\"wide\"]"));
        assert_eq!(rules::named_json(None), "null");
        assert!(rules::named(world.bevy_world(), scene).is_none(), "what flair does not style");

        // As the editor asks, by the draft's elements.
        let told = world.ui_canvas_matched().unwrap();
        assert_eq!(told.iter().map(|each| each.line).collect::<Vec<_>>(), [1, 3, 7]);
        assert_eq!(world.ui_canvas_named(block.to_bits()).unwrap(), Some(named));
        assert_eq!(world.ui_canvas_named(scene.to_bits()).unwrap(), None, "not drawn");
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A package's sheet's rules applying on the canvas are found as the game's are, the sheet named
    /// by its path in its package and its text read from there: each rule's selector and line, a
    /// logical side the physical one it is.
    #[test]
    fn a_packages_rules_are_found_on_the_canvas() {
        let (mut world, folder) = project("package-matched", &[("ui/own.css", "")]);
        let package = folder.join("acme.demo");
        std::fs::create_dir_all(package.join("assets").join("ui")).unwrap();
        std::fs::write(
            package.join("assets").join("ui").join("menu.css"),
            ".wide {\n  width: 50px;\n  margin-inline-start: 5px;\n}\n",
        )
        .unwrap();
        world.put_package("acme.demo", &package).unwrap();
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen)
            .insert(UiStyleSheets { sheets: vec!["acme.demo://ui/menu.css".into()] });
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| width(bevy, block) == Some(50.0));
        let copy = drawn(world.bevy_world(), block).unwrap();
        assert_eq!(world.bevy_world().get::<Node>(copy).unwrap().margin.left, Val::Px(5.0));

        let matched = world.ui_canvas_matched().unwrap();
        assert_eq!(
            matched.iter().map(|each| (each.sheet.as_str(), each.line)).collect::<Vec<_>>(),
            [("acme.demo://ui/menu.css", 1)]
        );
        let ruled = world.ui_canvas_rules(block.to_bits()).unwrap();
        let width = ruled.iter().find(|each| each.css == "width").expect("the width's rule");
        assert_eq!(
            (width.sheet.as_str(), width.selector.as_deref(), width.line),
            ("acme.demo://ui/menu.css", Some(".wide"), 1)
        );
        let margin =
            ruled.iter().find(|each| each.css == "margin-left").expect("the margin's rule");
        assert_eq!((margin.selector.as_deref(), margin.line), (Some(".wide"), 1));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A change to the draft - a value written, an element added, one taken away - is drawn by a
    /// new copy in place of the last, which goes.
    #[test]
    fn a_change_to_the_draft_is_drawn() {
        let (mut world, folder) = project("change", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some());
        let first = world.bevy_world().resource::<Canvas>().drawn()[0];

        world.bevy_world_mut().get_mut::<Node>(block).unwrap().width = Val::Px(400.0);
        until(&mut world, |bevy| width(bevy, block) == Some(400.0));
        assert!(world.bevy_world().get_entity(first).is_err(), "the last copy goes");

        let bevy = world.bevy_world_mut();
        let added = bevy
            .spawn((
                Node { width: Val::Px(10.0), height: Val::Px(10.0), ..Node::default() },
                ChildOf(screen),
            ))
            .id();
        bevy.flush();
        until(&mut world, |bevy| drawn(bevy, added).is_some());

        world.bevy_world_mut().entity_mut(block).despawn();
        until(&mut world, |bevy| bevy.resource::<Canvas>().drawn_for(block).is_none());
        assert!(drawn(world.bevy_world(), added).is_some());

        // A component taken away, which changes nothing that is kept but where the element is kept.
        world.bevy_world_mut().entity_mut(added).insert(bevy_ui::GlobalZIndex(5));
        until(&mut world, |bevy| {
            drawn(bevy, added).is_some_and(|copy| bevy.get::<bevy_ui::GlobalZIndex>(copy).is_some())
        });
        world.bevy_world_mut().entity_mut(added).remove::<bevy_ui::GlobalZIndex>();
        until(&mut world, |bevy| {
            drawn(bevy, added).is_some_and(|copy| bevy.get::<bevy_ui::GlobalZIndex>(copy).is_none())
        });
        let _ = std::fs::remove_dir_all(folder);
    }

    /// The copy is styled by the document's sheets as a game shows it, while the draft keeps its own
    /// values; a copy made as the draft changes waits for its sheet while the last stays drawn, and
    /// the two are never shown together.
    #[test]
    fn a_styled_copy_takes_the_last_ones_place_once_styled() {
        let (mut world, folder) = project(
            "styled",
            &[("ui/menu.css", ".wide { width: 50px; } .label { font-size: 30px; }")],
        );
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen).insert(UiStyleSheets { sheets: vec!["ui/menu.css".into()] });
        // Text, which flair gives a type name of its own as it is made, and refuses another.
        let label = bevy
            .spawn((bevy_ui::widget::Text::new("Play"), UiClasses("label".into()), ChildOf(block)))
            .id();
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| width(bevy, block) == Some(50.0));
        assert_eq!(
            world.bevy_world().get::<Node>(block).unwrap().width,
            Val::Px(200.0),
            "its own value"
        );
        until(&mut world, |bevy| {
            drawn(bevy, label).is_some_and(|copy| {
                bevy.get::<bevy_text::TextFont>(copy)
                    .is_some_and(|font| font.font_size == bevy_text::FontSize::Px(30.0))
            })
        });

        world.bevy_world_mut().get_mut::<Node>(block).unwrap().height = Val::Px(60.0);
        let first = world.bevy_world().resource::<Canvas>().drawn()[0];
        let mut replaced = false;
        for _ in 0..500 {
            frame(&mut world);
            let bevy = world.bevy_world();
            let shown: Vec<Entity> = bevy
                .iter_entities()
                .filter(|found| {
                    found.contains::<CanvasPart>()
                        && found.get::<ChildOf>().is_none()
                        && found.get::<Visibility>() != Some(&Visibility::Hidden)
                })
                .map(|found| found.id())
                .collect();
            assert!(shown.len() <= 1, "never two copies shown: {shown:?}");
            if bevy.resource::<Canvas>().drawn() != [first] {
                replaced = true;
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        assert!(replaced);
        until(&mut world, |bevy| {
            drawn(bevy, block).is_some_and(|copy| {
                bevy.get::<ComputedNode>(copy).unwrap().size() == Vec2::new(50.0, 60.0)
            })
        });
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A template placed in the draft is drawn styled by the document's sheets and then its own, and
    /// the copy is shown once both are made.
    #[test]
    fn a_template_placed_in_the_draft_is_drawn_styled_by_its_own_sheet() {
        let (mut world, folder) = project(
            "placed",
            &[
                ("ui/menu.css", ".wide { width: 50px; } .label { font-size: 30px; }"),
                ("ui/badge.css", ".label { font-size: 12px; }"),
            ],
        );
        let bevy = world.bevy_world_mut();
        let (scene, screen, block) = document(bevy);
        bevy.entity_mut(screen).insert(UiStyleSheets { sheets: vec!["ui/menu.css".into()] });
        let label = bevy
            .spawn((bevy_ui::widget::Text::new("Play"), UiClasses("label".into()), ChildOf(block)))
            .id();
        let badge = bevy
            .spawn((
                Node::default(),
                UiStyleSheets { sheets: vec!["ui/badge.css".into()] },
                ChildOf(block),
            ))
            .id();
        let inside = bevy
            .spawn((bevy_ui::widget::Text::new("New"), UiClasses("label".into()), ChildOf(badge)))
            .id();
        bevy.flush();
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| !bevy.resource::<Canvas>().drawn().is_empty());
        let bevy = world.bevy_world();
        let copy = bevy.resource::<Canvas>().drawn_for(badge).unwrap();
        assert_ne!(
            bevy.get::<Visibility>(copy),
            Some(&Visibility::Hidden),
            "shown once its sheet is made"
        );

        let font = |bevy: &World, element: Entity, size: f32| {
            drawn(bevy, element).is_some_and(|copy| {
                bevy.get::<bevy_text::TextFont>(copy)
                    .is_some_and(|font| font.font_size == bevy_text::FontSize::Px(size))
            })
        };
        until(&mut world, |bevy| {
            width(bevy, block) == Some(50.0) && font(bevy, label, 30.0) && font(bevy, inside, 12.0)
        });
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A copy is styled once its own sheet is made, or it had none, and every template placed in it
    /// is styled too; not while one waits for its sheet.
    #[test]
    fn a_copy_is_styled_once_every_template_placed_in_it_is() {
        let (mut world, folder) =
            project("styled-within", &[("ui/badge.css", ".label { font-size: 12px; }")]);
        let bevy = world.bevy_world_mut();
        let root = bevy.spawn(Node::default()).id();
        bevy.spawn((
            Node::default(),
            UiStyleSheets { sheets: vec!["ui/badge.css".into()] },
            ChildOf(root),
        ));
        bevy.flush();
        let parts = crate::ui::document::tree(bevy, root);
        crate::ui::style::prepare(bevy, root, &parts, None);
        crate::ui::style::prepare_within(bevy, root, &parts);
        assert_ne!(bevy.get::<Visibility>(root), Some(&Visibility::Hidden), "it has no sheet");
        assert!(!styled(bevy, root, None), "its template's sheet is not made yet");

        until(&mut world, |bevy| styled(bevy, root, None));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// The canvas is laid out as its screen whatever scale the world's interface is drawn at for the
    /// game's own documents.
    #[test]
    fn a_canvas_is_laid_out_for_its_screen_whatever_the_worlds_scale() {
        let (mut world, folder) = project("scale", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, _, block) = document(bevy);
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some());

        // As a game's document drawn on a screen twice the reference's would have it.
        let bevy = world.bevy_world_mut();
        bevy.resource_mut::<UiScale>().0 = 2.0;
        bevy.run_system_cached(crate::ui::canvas::follow).unwrap();
        let camera = bevy.resource::<Canvas>().camera();
        let Some(bevy_camera::RenderTarget::Image(image)) =
            bevy.get::<bevy_camera::RenderTarget>(camera)
        else {
            panic!("drawn into a picture");
        };
        assert_eq!(image.scale_factor, 0.5, "the world's doubling undone");
        let _ = std::fs::remove_dir_all(folder);
    }

    /// Hidden, the canvas takes its copy away and its camera stops drawing; and it draws nothing
    /// but a draft scene.
    #[test]
    fn a_canvas_hidden_takes_its_copy_away() {
        let (mut world, folder) = project("hide", &[]);
        let bevy = world.bevy_world_mut();
        let (scene, _, block) = document(bevy);
        let image = picture(bevy, 1920, 1080);
        show_in(bevy, scene, image, Vec2::new(1920.0, 1080.0), Vec2::new(1920.0, 1080.0)).unwrap();
        until(&mut world, |bevy| drawn(bevy, block).is_some());
        let copy = drawn(world.bevy_world(), block).unwrap();

        let bevy = world.bevy_world_mut();
        hold(bevy, block, held::FOCUS);
        assert_eq!(held_states(bevy, block), held::FOCUS);
        hide(bevy);
        assert_eq!(held_states(bevy, block), 0, "let go as the canvas is hidden");
        let camera = bevy.resource::<Canvas>().camera();
        assert!(bevy.get_entity(copy).is_err());
        assert!(!bevy.get::<Camera>(camera).unwrap().is_active);
        assert!(
            show_in(bevy, block, Handle::default(), Vec2::ONE, Vec2::ONE).is_err(),
            "not a draft scene"
        );
        let _ = std::fs::remove_dir_all(folder);
    }
}

mod templates {
    use bevy_color::Color;
    use bevy_ecs::prelude::*;
    use bevy_text::TextColor;
    use bevy_ui::widget::Text;
    use bevy_ui::{Node, Val};

    use crate::AbyssError;
    use crate::ui::{
        DocumentPart, TemplateRoot, UiClasses, UiDocument, UiEvents, UiStyleSheets, show, template,
        ui_event_kind,
    };
    use crate::world::{AbyssWorld, WorldSetup};

    const RED: Color = Color::srgb(1.0, 0.0, 0.0);
    const BLUE: Color = Color::srgb(0.0, 0.0, 1.0);

    /// A folder of the project's named `name` with the files given, and a world reading from it.
    fn project(name: &str, files: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
        let root =
            std::env::temp_dir().join(format!("abyss-ui-templates-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        for (path, text) in files {
            let file = root.join(path);
            std::fs::create_dir_all(file.parent().unwrap()).unwrap();
            std::fs::write(file, text).unwrap();
        }
        let mut world =
            AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
        world.update_bevy().unwrap();
        (world, root)
    }

    /// Frames until `done`, or panics.
    fn until(world: &mut AbyssWorld, done: impl Fn(&World) -> bool) {
        for _ in 0..500 {
            world.update_bevy().unwrap();
            if done(world.bevy_world()) {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("it never happened");
    }

    /// A card as a template's instance is built: its top under `under`, a label and a button in it,
    /// styled by `sheets`.
    fn card(bevy: &mut World, under: Entity, sheets: &[&str]) -> (Entity, Entity, Entity) {
        let sheets = sheets.iter().map(|path| (*path).to_owned()).collect();
        let top = bevy
            .spawn((
                Node::default(),
                UiClasses("card".into()),
                UiStyleSheets { sheets },
                ChildOf(under),
            ))
            .id();
        let label = bevy.spawn((Text::new("Sword"), UiClasses("label".into()), ChildOf(top))).id();
        let buy = bevy.spawn((Node::default(), bevy_ui_widgets::Button, ChildOf(top))).id();
        (top, label, buy)
    }

    /// A template's instance made under an element of a document shown is part of that document:
    /// each of its entities a part of it, what it does heard, its top saying so; styled by the
    /// document's sheets - which say where it goes - and then its own, which reach nothing outside
    /// it. Taken in once; refused under no element of a document shown.
    #[test]
    fn an_instance_is_part_of_the_document_it_is_made_in() {
        let (mut world, folder) = project(
            "part",
            &[
                ("ui/menu.css", ".cards > .card { width: 120px; } .label { color: red; }"),
                ("ui/card.css", ".label { color: blue; } .cards { height: 77px; }"),
            ],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy
            .spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] }))
            .id();
        let cards = bevy
            .spawn((
                Node { height: Val::Px(40.0), ..Node::default() },
                UiClasses("cards".into()),
                ChildOf(root),
            ))
            .id();
        let title =
            bevy.spawn((Text::new("Inventory"), UiClasses("label".into()), ChildOf(root))).id();
        let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        let (top, label, buy) = card(bevy, cards, &["ui/card.css"]);

        assert_eq!(template::show(bevy, top).unwrap(), root);
        assert_eq!(template::show(bevy, top).unwrap(), root, "once");
        assert_eq!(
            crate::ui::parts(bevy, top),
            [top, label, buy],
            "its parts, as the game's code finds them"
        );
        assert!(
            bevy.entity(buy).contains::<bevy_input_focus::tab_navigation::TabIndex>(),
            "in the Tab order"
        );
        assert!(
            bevy.entity(buy)
                .contains::<bevy_ui::auto_directional_navigation::AutoDirectionalNavigation>(),
            "reached by directions"
        );
        assert_eq!(bevy.get::<TemplateRoot>(top), Some(&TemplateRoot { host: root }));
        for part in [top, label, buy] {
            assert_eq!(bevy.get::<DocumentPart>(part), Some(&DocumentPart { root }));
        }
        assert_eq!(
            bevy.get::<bevy_ecs::hierarchy::ChildOf>(top).map(ChildOf::parent),
            Some(cards),
            "left where it was made"
        );

        until(&mut world, |bevy| {
            bevy.get::<Node>(top).unwrap().width == Val::Px(120.0)
                && bevy.get::<TextColor>(label).unwrap().0 == BLUE
                && bevy.get::<TextColor>(title).unwrap().0 == RED
        });
        let bevy = world.bevy_world();
        assert_eq!(
            bevy.get::<Node>(cards).unwrap().height,
            Val::Px(40.0),
            "its rules reach nothing outside it"
        );

        // One with no sheets of its own, made in a document styled already, is hidden until its
        // sheet is made, then shown as the document's rule places it.
        let bevy = world.bevy_world_mut();
        let (bare, _, _) = card(bevy, cards, &[]);
        template::show(bevy, bare).unwrap();
        assert_eq!(
            bevy.get::<bevy_camera::visibility::Visibility>(bare),
            Some(&bevy_camera::visibility::Visibility::Hidden)
        );
        until(&mut world, |bevy| bevy.get::<Node>(bare).unwrap().width == Val::Px(120.0));

        let bevy = world.bevy_world_mut();
        bevy.trigger(bevy_ui_widgets::Activate { entity: buy });
        let heard: Vec<_> = bevy
            .resource_mut::<UiEvents>()
            .take()
            .iter()
            .map(|event| (event.entity, event.kind))
            .collect();
        assert_eq!(heard, [(buy.to_bits(), ui_event_kind::CLICKED)]);

        // Under nothing shown, and under nothing at all.
        let loose = bevy.spawn(Node::default()).id();
        let (stray, _, _) = card(bevy, loose, &[]);
        assert!(matches!(template::show(bevy, stray), Err(AbyssError::InvalidPlacement(_))));
        let alone = bevy.spawn(Node::default()).id();
        assert!(matches!(template::show(bevy, alone), Err(AbyssError::InvalidPlacement(_))));
        let gone = bevy.spawn_empty().id();
        bevy.despawn(gone);
        assert!(matches!(template::show(bevy, gone), Err(AbyssError::EntityNotFound(_))));
        let _ = std::fs::remove_dir_all(folder);
    }

    /// An instance made in another is styled after that one: by the document's sheets, the outer
    /// card's, then its own; and one in a modal document is its own, reachable by the pointer.
    #[test]
    fn an_instance_in_an_instance_is_styled_after_it_and_a_modal_holds_neither() {
        let (mut world, folder) = project(
            "nested",
            &[
                ("ui/menu.css", ".card { width: 90px; }"),
                ("ui/card.css", ".card .card { height: 33px; }"),
                ("ui/badge.css", ".label { color: red; }"),
            ],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy
            .spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] }))
            .id();
        let owner =
            bevy.spawn(UiDocument { document: [1, 1], modal: true, ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        let (outer, _, _) = card(bevy, root, &["ui/card.css"]);
        template::show(bevy, outer).unwrap();
        let (inner, label, buy) = card(bevy, outer, &["ui/badge.css"]);
        assert_eq!(template::show(bevy, inner).unwrap(), root);

        until(&mut world, |bevy| {
            bevy.get::<Node>(inner).unwrap().width == Val::Px(90.0)
                && bevy.get::<Node>(inner).unwrap().height == Val::Px(33.0)
                && bevy.get::<TextColor>(label).unwrap().0 == RED
        });
        assert_eq!(
            world.bevy_world().get::<Node>(outer).unwrap().height,
            Val::Auto,
            "the inner card's rule is no outer card's"
        );
        for _ in 0..3 {
            world.update_bevy().unwrap();
        }
        assert_ne!(
            world.bevy_world().get::<bevy_picking::Pickable>(buy),
            Some(&bevy_picking::Pickable::IGNORE),
            "a modal document holds its own instances in"
        );
        let _ = std::fs::remove_dir_all(folder);
    }

    /// A template placed in a document's file is shown with it: styled by the document's sheets and
    /// then its own, hidden until they are made, and its rules reach nothing outside it; one naming
    /// no sheets is styled as the document's own elements are. Shown again, it is ready already.
    #[test]
    fn a_template_placed_in_a_documents_file_is_styled_after_it() {
        let (mut world, folder) = project(
            "placed",
            &[
                ("ui/menu.css", ".cards > .card { width: 120px; } .label { color: red; }"),
                ("ui/card.css", ".label { color: blue; } .cards { height: 77px; }"),
            ],
        );
        let bevy = world.bevy_world_mut();
        let root = bevy
            .spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] }))
            .id();
        let cards = bevy
            .spawn((
                Node { height: Val::Px(40.0), ..Node::default() },
                UiClasses("cards".into()),
                ChildOf(root),
            ))
            .id();
        let (top, label, _) = card(bevy, cards, &["ui/card.css"]);
        let (bare, bare_label, _) = card(bevy, cards, &[]);
        let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
        show(bevy, root, owner).unwrap();
        assert_eq!(
            bevy.get::<bevy_camera::visibility::Visibility>(top),
            Some(&bevy_camera::visibility::Visibility::Hidden),
            "hidden until its sheet is made"
        );
        assert!(crate::ui::style::waiting_within(bevy, root));
        assert_eq!(bevy.get::<DocumentPart>(label), Some(&DocumentPart { root }));

        until(&mut world, |bevy| {
            bevy.get::<Node>(top).unwrap().width == Val::Px(120.0)
                && bevy.get::<Node>(bare).unwrap().width == Val::Px(120.0)
                && bevy.get::<TextColor>(label).unwrap().0 == BLUE
                && bevy.get::<TextColor>(bare_label).unwrap().0 == RED
        });
        let bevy = world.bevy_world_mut();
        assert!(!crate::ui::style::waiting_within(bevy, root));
        assert_eq!(
            bevy.get::<Node>(cards).unwrap().height,
            Val::Px(40.0),
            "its rules reach nothing outside it"
        );

        show(bevy, root, owner).unwrap();
        assert_ne!(
            bevy.get::<bevy_camera::visibility::Visibility>(top),
            Some(&bevy_camera::visibility::Visibility::Hidden),
            "ready already"
        );

        // One placed in a template's instance made from code, as its file has it: styled after it.
        let (made, _, _) = card(bevy, cards, &[]);
        let (inner, inner_label, _) = card(bevy, made, &["ui/card.css"]);
        template::show(bevy, made).unwrap();
        until(&mut world, |bevy| bevy.get::<TextColor>(inner_label).unwrap().0 == BLUE);
        assert!(world.bevy_world().get::<TemplateRoot>(inner).is_none(), "part of the instance");
        let _ = std::fs::remove_dir_all(folder);
    }
}
