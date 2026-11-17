//! The point a UI element is scaled and turned around.

use bevy_camera::{Camera, Camera2d, RenderTargetInfo};
use bevy_flair::parser::cssparser::ParserInput;
use bevy_math::{Rot2, UVec2, Vec2};
use bevy_ui::{ComputedNode, Node, UiGlobalTransform, UiPosition, UiTransform, Val};

use super::*;
use crate::ui::{UiClasses, UiDocument, UiStyleSheets, show};
use crate::world::{AbyssWorld, WorldSetup};

/// The point a `transform-origin` names, or none where the engine cannot read it.
fn parsed(text: &str) -> Option<UiPosition> {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    match parse_origin(&mut parser) {
        Ok(PropertyValue::Value(value)) => value.downcast_value::<UiPosition>().ok(),
        _ => None,
    }
}

/// A `transform-origin` is one or two words or lengths: a word of either axis in either order, the
/// middle of the other axis where it names one, a length from the left, then from the top.
#[test]
fn a_transform_origin_names_a_point_of_the_box() {
    assert_eq!(parsed("top"), Some(UiPosition::TOP));
    assert_eq!(parsed("left"), Some(UiPosition::LEFT));
    assert_eq!(parsed("center"), Some(UiPosition::CENTER));
    assert_eq!(parsed("top right"), Some(UiPosition::TOP_RIGHT));
    assert_eq!(parsed("right top"), Some(UiPosition::TOP_RIGHT));
    assert_eq!(parsed("bottom left"), Some(UiPosition::BOTTOM_LEFT));
    assert_eq!(parsed("center right"), Some(UiPosition::RIGHT));
    assert_eq!(parsed("BOTTOM"), Some(UiPosition::BOTTOM));
    assert_eq!(
        parsed("12px 50%"),
        Some(UiPosition::new(Vec2::new(-0.5, -0.5), Val::Px(12.0), Val::Percent(50.0)))
    );
    assert_eq!(
        parsed("25% bottom"),
        Some(UiPosition::new(Vec2::new(-0.5, 0.5), Val::Percent(25.0), Val::ZERO))
    );
    assert_eq!(parsed("0"), Some(UiPosition::new(Vec2::new(-0.5, 0.0), Val::Px(0.0), Val::ZERO)));
    assert_eq!(
        parsed("10vw 2vh").map(|origin| (origin.x, origin.y)),
        Some((Val::Vw(10.0), Val::Vh(2.0)))
    );
    assert_eq!(parsed("left right"), None);
    assert_eq!(parsed("top bottom"), None);
    assert_eq!(parsed("middle"), None);
    assert_eq!(parsed("3em"), None);
    assert_eq!(parsed(""), None);

    // Written as a sheet writes it, for the Style Sheets panel and the Inspector, and read back.
    let written = |origin: UiPosition| crate::ui::rules::written_reflect(&origin);
    assert_eq!(written(UiPosition::CENTER), "center");
    assert_eq!(written(UiPosition::TOP_RIGHT), "right top");
    for text in
        ["top", "left", "top right", "bottom left", "12px 50%", "25% bottom", "0", "10vw 2vh"]
    {
        let origin = parsed(text).unwrap();
        assert_eq!(parsed(&written(origin)), Some(origin), "{text} as {}", written(origin));
    }
}

/// A camera 800 by 600 and a document: its top 400 by 200 at the screen's top left, and in it an
/// element 100 by 50 with one 20 by 20 inside it, both at their parents' top left.
fn stage() -> (AbyssWorld, Entity, Entity) {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = world.bevy_world_mut();
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(RenderTargetInfo { physical_size: UVec2::new(800, 600), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));
    let root =
        bevy.spawn(Node { width: Val::Px(400.0), height: Val::Px(200.0), ..Node::default() }).id();
    let element = bevy
        .spawn((
            Node { width: Val::Px(100.0), height: Val::Px(50.0), ..Node::default() },
            ChildOf(root),
        ))
        .id();
    let inside = bevy
        .spawn((
            Node { width: Val::Px(20.0), height: Val::Px(20.0), ..Node::default() },
            ChildOf(element),
        ))
        .id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    frames(&mut world, 3);
    (world, element, inside)
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        world.update_bevy().unwrap();
    }
}

fn middle(world: &AbyssWorld, entity: Entity) -> Vec2 {
    world.bevy_world().get::<UiGlobalTransform>(entity).unwrap().translation
}

/// Scaled around its top, an element and what is in it are drawn as far up as its top stays where
/// it was; turned and scaled around its top left, as far as that corner stays. Frame after frame it
/// stays there, and around its middle again it is where Bevy puts it. Its size is as the document
/// is scaled to the screen, so each distance is a share of it.
#[test]
fn an_element_is_scaled_and_turned_around_its_origin() {
    let (mut world, element, inside) = stage();
    let bevy = world.bevy_world_mut();
    bevy.entity_mut(element)
        .insert(UiTransform { scale: Vec2::new(1.0, 0.5), ..UiTransform::IDENTITY });
    frames(&mut world, 2);
    let size = world.bevy_world().get::<ComputedNode>(element).unwrap().size();
    let (element_at, inside_at) = (middle(&world, element), middle(&world, inside));
    assert_eq!(element_at, size / 2.0, "around its middle, as Bevy puts it");
    let near = |a: Vec2, b: Vec2| (a - b).length() < 1e-3;

    world
        .bevy_world_mut()
        .entity_mut(element)
        .insert(UiTransformOrigin { origin: UiPosition::TOP });
    frames(&mut world, 5);
    // Its top half its height over its middle, and half that once it is scaled: a quarter up.
    let up = Vec2::new(0.0, -size.y / 4.0);
    assert!(near(middle(&world, element), element_at + up), "{}", middle(&world, element));
    assert!(near(middle(&world, inside), inside_at + up), "what is in it too");

    // Twice as wide, a quarter turn: the top left corner, half the width left and half the height up
    // of the middle, is taken by the scale to a whole width left, and by the turn to half the height
    // right and a width up; it is moved back by the rest.
    world.bevy_world_mut().entity_mut(element).insert((
        UiTransform {
            scale: Vec2::new(2.0, 1.0),
            rotation: Rot2::degrees(90.0),
            ..UiTransform::IDENTITY
        },
        UiTransformOrigin { origin: UiPosition::CENTER },
    ));
    frames(&mut world, 2);
    let turned_at = middle(&world, element);
    world
        .bevy_world_mut()
        .entity_mut(element)
        .insert(UiTransformOrigin { origin: UiPosition::TOP_LEFT });
    frames(&mut world, 2);
    let moved = middle(&world, element) - turned_at;
    let corner = Vec2::new(-size.x / 2.0 - size.y / 2.0, size.x - size.y / 2.0);
    assert!(near(moved, corner), "{moved} {corner}");

    world.bevy_world_mut().entity_mut(element).insert(UiTransformOrigin::default());
    frames(&mut world, 2);
    assert_eq!(middle(&world, element), turned_at);
}

/// A sheet's `transform-origin` is the element's origin.
#[test]
fn a_sheet_names_an_elements_origin() {
    let folder = std::env::temp_dir().join(format!("abyss-ui-origin-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("ui")).unwrap();
    std::fs::write(folder.join("ui/menu.css"), ".list { transform-origin: top right; }").unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.update_bevy().unwrap();
    let bevy = world.bevy_world_mut();
    let root =
        bevy.spawn((Node::default(), UiStyleSheets { sheets: vec!["ui/menu.css".into()] })).id();
    let list = bevy.spawn((Node::default(), UiClasses("list".into()), ChildOf(root))).id();
    let owner = bevy.spawn(UiDocument { document: [1, 1], ..UiDocument::default() }).id();
    show(bevy, root, owner).unwrap();
    for _ in 0..500 {
        world.update_bevy().unwrap();
        if world.bevy_world().get::<UiTransformOrigin>(list).is_some() {
            break;
        }
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert_eq!(
        world.bevy_world().get::<UiTransformOrigin>(list).map(|origin| origin.origin),
        Some(UiPosition::TOP_RIGHT)
    );
    let _ = std::fs::remove_dir_all(folder);
}

/// Under a parent scaled twice as big, an element scaled around its top moves twice as far, as
/// what it moves by is in its parent's own units.
#[test]
fn an_origin_is_moved_by_in_its_parents_units() {
    let (mut world, element, _) = stage();
    let root = world.bevy_world().get::<ChildOf>(element).unwrap().parent();
    world
        .bevy_world_mut()
        .entity_mut(root)
        .insert(UiTransform { scale: Vec2::splat(2.0), ..UiTransform::IDENTITY });
    world
        .bevy_world_mut()
        .entity_mut(element)
        .insert(UiTransform { scale: Vec2::new(1.0, 0.5), ..UiTransform::IDENTITY });
    frames(&mut world, 2);
    let size = world.bevy_world().get::<ComputedNode>(element).unwrap().size();
    let at = middle(&world, element);

    world
        .bevy_world_mut()
        .entity_mut(element)
        .insert(UiTransformOrigin { origin: UiPosition::TOP });
    frames(&mut world, 2);
    let moved = middle(&world, element) - at;
    assert!((moved - Vec2::new(0.0, -size.y / 2.0)).length() < 1e-3, "{moved}");
}
