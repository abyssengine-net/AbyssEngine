//! An image's slices: read as its sidecar keeps them, refused saying why, fitted to its import,
//! shown by a sprite by their identity and followed as they change, and found automatically.

use bevy_app::App;
use bevy_asset::Assets;
use bevy_ecs::prelude::*;
use bevy_image::{Image, TextureAtlasLayout};
use bevy_math::{URect, UVec2, Vec2};
use bevy_sprite::{Anchor, Sprite, SpriteImageMode, TextureSlicer};

use super::{Sheet, SpriteSheets, id_text, islands_of, parse_id, show, use_sheet};
use crate::AbyssError;

/// A slice as a test writes one: its identity, name, rectangle, pivot and border.
type Written<'a> = (u64, &'a str, [u32; 4], [f32; 2], [f32; 4]);

/// A sheet of a 192 by 64 image, as the editor writes one.
fn sheet_json(slices: &[Written<'_>]) -> String {
    let slices: Vec<_> = slices
        .iter()
        .map(|(id, name, rect, pivot, border)| {
            serde_json::json!({ "id": id_text(*id), "name": name, "rect": rect, "pivot": pivot, "border": border })
        })
        .collect();
    serde_json::json!({ "size": [192, 64], "slices": slices }).to_string()
}

const COIN: u64 = 0x0123_4567_89ab_cdef;
const SLIME: u64 = 0x0fed_cba9_8765_4321;

fn two() -> String {
    sheet_json(&[
        (COIN, "coins_0", [0, 0, 32, 32], [0.0, 0.0], [0.0; 4]),
        (SLIME, "slime_0", [32, 32, 32, 32], [0.0, -0.5], [4.0, 6.0, 8.0, 2.0]),
    ])
}

/// A sheet is read as its sidecar keeps it, its slices in order, a slice found by its identity, and
/// an identity written as sixteen hexadecimal digits and read back.
#[test]
fn a_sheet_is_read_as_its_sidecar_keeps_it() {
    let sheet = Sheet::parse(&two()).unwrap();
    assert_eq!(sheet.size, UVec2::new(192, 64));
    assert_eq!(sheet.slices.len(), 2);
    let slime = &sheet.slices[1];
    assert_eq!((slime.id, slime.name.as_str()), (SLIME, "slime_0"));
    assert_eq!(slime.rect, URect::new(32, 32, 64, 64));
    assert_eq!(slime.pivot, Vec2::new(0.0, -0.5));
    assert_eq!(slime.border, [4.0, 6.0, 8.0, 2.0]);
    assert_eq!(
        (sheet.index_of(SLIME), sheet.index_of(COIN), sheet.index_of(7)),
        (Some(1), Some(0), None)
    );

    assert_eq!(id_text(COIN), "0123456789abcdef");
    assert_eq!(parse_id("0123456789abcdef"), Some(COIN));
    assert_eq!(parse_id("0123456789ABCDEF"), Some(COIN));
    for bad in ["123", "0000000000000000", "0123456789abcdeg", "00123456789abcdef"] {
        assert_eq!(parse_id(bad), None, "{bad}");
    }

    // Pivot and border default to nothing said.
    let bare = Sheet::parse(
        r#"{"size":[8,8],"slices":[{"id":"0000000000000001","name":"a","rect":[0,0,8,8]}]}"#,
    )
    .unwrap();
    assert_eq!((bare.slices[0].pivot, bare.slices[0].border), (Vec2::ZERO, [0.0; 4]));
    assert!(Sheet::parse(r#"{"size":[8,8]}"#).unwrap().slices.is_empty());
}

/// What is not a sheet is refused, saying why.
#[test]
fn what_is_not_a_sheet_is_refused_saying_why() {
    let slice = |id: &str, rect: [u32; 4], border: [f32; 4]| {
        format!(
            r#"{{"size":[192,64],"slices":[{{"id":"{id}","name":"x","rect":{rect:?},"border":{border:?}}}]}}"#
        )
    };
    let cases = [
        ("not json".to_owned(), "cannot be read"),
        (r#"{"size":[0,64]}"#.to_owned(), "no size"),
        (r#"{"size":[8,8],"extra":1}"#.to_owned(), "cannot be read"),
        (slice("0000000000000001", [0, 0, 0, 8], [0.0; 4]), "is nothing or reaches past"),
        (slice("0000000000000001", [180, 0, 32, 8], [0.0; 4]), "is nothing or reaches past"),
        (slice("0000000000000001", [185, 0, 8, 8], [0.0; 4]), "is nothing or reaches past"),
        (slice("0000000000000001", [0, 60, 8, 8], [0.0; 4]), "is nothing or reaches past"),
        (slice("0000000000000000", [0, 0, 8, 8], [0.0; 4]), "sixteen hexadecimal digits"),
        (slice("01", [0, 0, 8, 8], [0.0; 4]), "sixteen hexadecimal digits"),
        (slice("0000000000000001", [0, 0, 8, 8], [5.0, 0.0, 4.0, 0.0]), "wider than it is"),
        (slice("0000000000000001", [0, 0, 8, 8], [0.0, 5.0, 0.0, 4.0]), "wider than it is"),
        (slice("0000000000000001", [0, 0, 8, 8], [-1.0, 0.0, 0.0, 0.0]), "below zero"),
        (
            format!(
                r#"{{"size":[8,8],"slices":[{0},{0}]}}"#,
                r#"{"id":"0000000000000001","name":"x","rect":[0,0,8,8]}"#
            ),
            "two slices have the identity",
        ),
    ];

    for (json, why) in cases {
        match Sheet::parse(&json) {
            Err(AbyssError::InvalidSpriteSheet(said)) => {
                assert!(said.contains(why), "{json}: {said}")
            }
            other => panic!("{json} was {other:?}"),
        }
    }
    assert_eq!(AbyssError::InvalidSpriteSheet(String::new()).code(), -75);
}

/// A layout is made in the import's pixels: each rectangle scaled by as much as the image is from
/// its source, rounded, and never past its edge.
#[test]
fn a_layout_is_fitted_to_its_import() {
    let sheet = Sheet::parse(&two()).unwrap();
    let whole = sheet.layout(sheet.size);
    assert_eq!(whole.size, UVec2::new(192, 64));
    assert_eq!(whole.textures, [URect::new(0, 0, 32, 32), URect::new(32, 32, 64, 64)]);

    let half = sheet.layout(UVec2::new(96, 32));
    assert_eq!(half.size, UVec2::new(96, 32));
    assert_eq!(half.textures, [URect::new(0, 0, 16, 16), URect::new(16, 16, 32, 32)]);
    assert_eq!(sheet.scale(UVec2::new(96, 32)), Vec2::splat(0.5));

    // A compressed import grown to a multiple of four: scaled each way by its own.
    let odd = Sheet::parse(
        r#"{"size":[30,10],"slices":[{"id":"0000000000000001","name":"a","rect":[15,0,15,10]}]}"#,
    )
    .unwrap();
    assert_eq!(odd.layout(UVec2::new(32, 12)).textures, [URect::new(16, 0, 32, 12)]);
}

/// A world with sprites and their sheets, and an image of `size` in it.
fn app_with_image(size: UVec2) -> (App, bevy_asset::Handle<Image>) {
    let mut app = App::new();
    crate::render::enable_assets(&mut app, None);
    crate::sprite::install(&mut app);
    let image = Image::new_fill(
        bevy_render::render_resource::Extent3d {
            width: size.x,
            height: size.y,
            depth_or_array_layers: 1,
        },
        bevy_render::render_resource::TextureDimension::D2,
        &[255, 255, 255, 255],
        bevy_render::render_resource::TextureFormat::Rgba8Unorm,
        bevy_asset::RenderAssetUsages::default(),
    );
    let handle = app.world_mut().resource_mut::<Assets<Image>>().add(image);
    crate::sprite::a_unit_a_pixel(app.world_mut(), &handle);
    (app, handle)
}

/// A sprite shows a slice by its identity: its atlas the sheet's layout at the slice's place, its
/// pivot and a Sliced border the slice's; another of the image's slices, and none, the whole image.
#[test]
fn a_sprite_shows_a_slice_by_its_identity() {
    let (mut app, image) = app_with_image(UVec2::new(192, 64));
    let world = app.world_mut();
    use_sheet(world, "sprites/sheet.png", Some(&two())).unwrap();
    let sprite = world.spawn(Sprite::from_image(image.clone())).id();

    show(world, sprite, "sprites/sheet.png", Some(SLIME));
    let atlas = world.get::<Sprite>(sprite).unwrap().texture_atlas.clone().unwrap();
    assert_eq!(atlas.index, 1);
    let sheets = world.resource::<SpriteSheets>();
    assert_eq!(sheets.path_of(&atlas.layout), Some("sprites/sheet.png"));
    assert_eq!(sheets.slice_of(&atlas).map(|(_, slice)| slice.id), Some(SLIME));
    assert_eq!(world.get::<Anchor>(sprite).unwrap().as_vec(), Vec2::new(0.0, -0.5));
    assert_eq!(crate::sprite::natural_size(world, sprite), Some(Vec2::splat(32.0)));
    assert_ne!(
        crate::handle::placements(world, &[sprite])[0].sprite & crate::handle::SPRITE_SLICE,
        0,
        "its pivot is the slice's"
    );

    // Drawn Sliced, by the slice's border.
    world.get_mut::<Sprite>(sprite).unwrap().image_mode =
        SpriteImageMode::Sliced(TextureSlicer::default());
    app.update();
    let world = app.world_mut();
    let SpriteImageMode::Sliced(slicer) = &world.get::<Sprite>(sprite).unwrap().image_mode else {
        panic!("not Sliced");
    };
    assert_eq!(
        (slicer.border.min_inset, slicer.border.max_inset),
        (Vec2::new(4.0, 6.0), Vec2::new(8.0, 2.0))
    );

    // Its pivot moved by hand is the slice's again as the sprite changes.
    *world.get_mut::<Anchor>(sprite).unwrap() = Anchor::TOP_LEFT;
    world.get_mut::<Sprite>(sprite).unwrap().flip_x = true;
    app.update();
    let world = app.world_mut();
    assert_eq!(world.get::<Anchor>(sprite).unwrap().as_vec(), Vec2::new(0.0, -0.5));

    show(world, sprite, "sprites/sheet.png", Some(COIN));
    assert_eq!(
        world.get::<Sprite>(sprite).unwrap().texture_atlas.as_ref().map(|atlas| atlas.index),
        Some(0)
    );
    assert_eq!(world.get::<Anchor>(sprite).unwrap().as_vec(), Vec2::ZERO);

    show(world, sprite, "sprites/sheet.png", None);
    assert!(world.get::<Sprite>(sprite).unwrap().texture_atlas.is_none(), "the whole image");
    assert_eq!(
        crate::handle::placements(world, &[sprite])[0].sprite & crate::handle::SPRITE_SLICE,
        0
    );

    // A slice the image does not have: the whole image.
    show(world, sprite, "sprites/sheet.png", Some(7));
    assert!(world.get::<Sprite>(sprite).unwrap().texture_atlas.is_none());

    // An atlas of a game's own is left as it is when no slice is asked for.
    let own = world
        .resource_mut::<Assets<TextureAtlasLayout>>()
        .add(TextureAtlasLayout::new_empty(UVec2::ONE));
    world.get_mut::<Sprite>(sprite).unwrap().texture_atlas =
        Some(bevy_image::TextureAtlas { layout: own.clone(), index: 0 });
    show(world, sprite, "sprites/sheet.png", None);
    assert_eq!(
        world.get::<Sprite>(sprite).unwrap().texture_atlas.as_ref().map(|atlas| atlas.layout.id()),
        Some(own.id())
    );
}

/// As the slices change, every sprite showing one stays on it: moved to where it now is in the list,
/// the whole image where it is gone, and where the sheet is taken away; a sprite waiting for an
/// image's slices is given its own as they come.
#[test]
fn a_sprite_stays_on_its_slice_as_the_slices_change() {
    let (mut app, image) = app_with_image(UVec2::new(192, 64));
    let world = app.world_mut();
    use_sheet(world, "sprites/sheet.png", Some(&two())).unwrap();
    let on_slime = world.spawn(Sprite::from_image(image.clone())).id();
    let on_coin = world.spawn(Sprite::from_image(image.clone())).id();
    show(world, on_slime, "sprites/sheet.png", Some(SLIME));
    show(world, on_coin, "sprites/sheet.png", Some(COIN));
    let layout = world.get::<Sprite>(on_slime).unwrap().texture_atlas.as_ref().unwrap().layout.id();

    // The other way round, and the slime moved: the same layout, each on its slice, placed by its
    // new pivot.
    let swapped = sheet_json(&[
        (SLIME, "slime_0", [64, 32, 32, 32], [0.5, 0.5], [0.0; 4]),
        (COIN, "coins_0", [0, 0, 32, 32], [0.0, 0.0], [0.0; 4]),
    ]);
    use_sheet(world, "sprites/sheet.png", Some(&swapped)).unwrap();
    let index = |world: &World, entity| {
        world.get::<Sprite>(entity).unwrap().texture_atlas.as_ref().map(|atlas| atlas.index)
    };
    assert_eq!((index(world, on_slime), index(world, on_coin)), (Some(0), Some(1)));
    assert_eq!(
        world.get::<Sprite>(on_slime).unwrap().texture_atlas.as_ref().unwrap().layout.id(),
        layout
    );
    assert_eq!(world.get::<Anchor>(on_slime).unwrap().as_vec(), Vec2::new(0.5, 0.5));
    assert_eq!(
        world.resource::<Assets<TextureAtlasLayout>>().get(layout).unwrap().textures[0],
        URect::new(64, 32, 96, 64)
    );

    // The coin taken out: its sprite draws the whole image.
    let only_slime = sheet_json(&[(SLIME, "slime_0", [64, 32, 32, 32], [0.5, 0.5], [0.0; 4])]);
    use_sheet(world, "sprites/sheet.png", Some(&only_slime)).unwrap();
    assert_eq!((index(world, on_slime), index(world, on_coin)), (Some(0), None));

    // Refused: what it had is kept.
    assert!(use_sheet(world, "sprites/sheet.png", Some(r#"{"pixelsPerUnit": 0}"#)).is_err());
    assert_eq!(index(world, on_slime), Some(0));

    // Taken away: the whole image.
    use_sheet(world, "sprites/sheet.png", None).unwrap();
    assert_eq!(index(world, on_slime), None);
    assert!(world.resource::<SpriteSheets>().sheet("sprites/sheet.png").is_none());
    use_sheet(world, "sprites/sheet.png", None).unwrap();

    // Waiting for slices not given yet, and given them.
    show(world, on_coin, "sprites/later.png", Some(COIN));
    assert_eq!(
        world.resource::<SpriteSheets>().waiting_for(on_coin),
        Some(("sprites/later.png", COIN))
    );
    assert_eq!(index(world, on_coin), None);
    use_sheet(world, "sprites/later.png", Some(&two())).unwrap();
    assert_eq!(index(world, on_coin), Some(0));
    assert_eq!(world.resource::<SpriteSheets>().waiting_for(on_coin), None);

    // Asked for none while waiting: it waits no longer.
    show(world, on_slime, "sprites/never.png", Some(COIN));
    show(world, on_slime, "sprites/never.png", None);
    assert_eq!(world.resource::<SpriteSheets>().waiting_for(on_slime), None);

    let mut bare = World::new();
    assert!(matches!(
        use_sheet(&mut bare, "a.png", Some(&two())),
        Err(AbyssError::AssetsNotEnabled)
    ));
}

/// A layout is fitted to its image as it is loaded — imported at half its size — its rectangles and
/// a Sliced border scaled with it, and fitted again as the image is imported again whole.
#[test]
fn a_layout_follows_its_image_as_it_is_imported() {
    let (mut app, image) = app_with_image(UVec2::new(96, 32));
    let world = app.world_mut();
    use_sheet(world, "sprites/sheet.png", Some(&two())).unwrap();
    let sprite = world.spawn(Sprite::from_image(image.clone())).id();
    world.get_mut::<Sprite>(sprite).unwrap().image_mode =
        SpriteImageMode::Sliced(TextureSlicer::default());
    show(world, sprite, "sprites/sheet.png", Some(SLIME));

    let layout =
        world.get::<Sprite>(sprite).unwrap().texture_atlas.as_ref().unwrap().layout.clone();
    let rect = |app: &App| {
        app.world().resource::<Assets<TextureAtlasLayout>>().get(&layout).unwrap().textures[1]
    };
    assert_eq!(rect(&app), URect::new(16, 16, 32, 32), "fitted as it was shown");
    app.update();
    let SpriteImageMode::Sliced(slicer) = &app.world().get::<Sprite>(sprite).unwrap().image_mode
    else {
        panic!("not Sliced");
    };
    assert_eq!(slicer.border.min_inset, Vec2::new(2.0, 3.0));

    // Imported again at its whole size.
    let whole = Image::new_fill(
        bevy_render::render_resource::Extent3d { width: 192, height: 64, depth_or_array_layers: 1 },
        bevy_render::render_resource::TextureDimension::D2,
        &[255, 255, 255, 255],
        bevy_render::render_resource::TextureFormat::Rgba8Unorm,
        bevy_asset::RenderAssetUsages::default(),
    );
    let _ = app.world_mut().resource_mut::<Assets<Image>>().insert(&image, whole);
    app.update();
    app.update();
    assert_eq!(rect(&app), URect::new(32, 32, 64, 64));
    let SpriteImageMode::Sliced(slicer) = &app.world().get::<Sprite>(sprite).unwrap().image_mode
    else {
        panic!("not Sliced");
    };
    assert_eq!(slicer.border.min_inset, Vec2::new(4.0, 6.0));
}

/// Through the world, as a scene keeps it: a sprite's image choice names its slice by its identity,
/// a slice waited for too, and one named by what is not an identity refused; two sprites on two
/// slices of one image do not draw the same.
#[test]
fn a_sprites_slice_is_part_of_its_image_choice() {
    use crate::world::{AbyssWorld, WorldSetup};

    let root = std::env::temp_dir().join(format!("abyss-sprite-slice-{}", std::process::id()));
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    std::fs::write(
        root.join("sprites").join("sheet.png"),
        include_bytes!("../../../../../../assets/textures/checker.png"),
    )
    .unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let (sprite, ..) = world.component_lookup("Sprite").unwrap();
    let bits = world.bevy_world_mut().spawn(Sprite::default()).id().to_bits();
    let image = |world: &AbyssWorld| {
        let read = world.read_choices(bits, sprite).unwrap();
        let json =
            read.iter().find(|(path, _)| path == "image").map(|(_, json)| json.clone()).unwrap();
        serde_json::from_str::<serde_json::Value>(&json).unwrap()
    };

    // Waited for, before the slices are given: written down as asked.
    let asked = format!(r#"{{"image":"sprites/sheet.png","slice":"{}"}}"#, id_text(SLIME));
    world.write_choice(bits, sprite, "image", &asked).unwrap();
    assert_eq!(image(&world)["slice"], id_text(SLIME));

    world.use_sprite_sheet("sprites/sheet.png", Some(&two())).unwrap();
    let entity = bevy_ecs::entity::Entity::from_bits(bits);
    assert_eq!(
        world
            .bevy_world()
            .get::<Sprite>(entity)
            .unwrap()
            .texture_atlas
            .as_ref()
            .map(|atlas| atlas.index),
        Some(1)
    );
    assert_eq!(
        image(&world),
        serde_json::json!({ "image": "sprites/sheet.png", "slice": id_text(SLIME) })
    );

    // Another sprite on the other slice draws something else; on the same slice, the same.
    let other = world.bevy_world_mut().spawn(Sprite::default()).id();
    let coin = format!(r#"{{"image":"sprites/sheet.png","slice":"{}"}}"#, id_text(COIN));
    world.write_choice(other.to_bits(), sprite, "image", &coin).unwrap();
    assert!(!crate::sprite::same_image(world.bevy_world(), entity, other));
    world.write_choice(other.to_bits(), sprite, "image", &asked).unwrap();
    assert!(crate::sprite::same_image(world.bevy_world(), entity, other));

    // The whole image again.
    world.write_choice(bits, sprite, "image", r#"{"image":"sprites/sheet.png"}"#).unwrap();
    assert!(world.bevy_world().get::<Sprite>(entity).unwrap().texture_atlas.is_none());
    assert!(image(&world).get("slice").is_none());

    for refused in [
        r#"{"image":"sprites/sheet.png","slice":"7"}"#,
        r#"{"image":"sprites/sheet.png","slice":7}"#,
    ] {
        assert!(
            matches!(
                world.write_choice(bits, sprite, "image", refused),
                Err(AbyssError::InvalidChoice(_))
            ),
            "{refused}"
        );
    }

    assert!(matches!(
        world.use_sprite_sheet("../out.png", None),
        Err(AbyssError::InvalidAssetPath(_))
    ));
    let _ = std::fs::remove_dir_all(&root);
}

/// A game's code has a sprite draw a slice by its name: given a sprite where it has none, refused
/// saying which slices there are for a name the image does not have, and for an image not cut.
#[test]
fn a_slice_is_drawn_by_its_name() {
    use crate::world::{AbyssWorld, WorldSetup};

    let root = std::env::temp_dir().join(format!("abyss-sprite-named-{}", std::process::id()));
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    let checker = include_bytes!("../../../../../../assets/textures/checker.png");
    std::fs::write(root.join("sprites").join("sheet.png"), checker).unwrap();
    std::fs::write(root.join("sprites").join("whole.png"), checker).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.use_sprite_sheet("sprites/sheet.png", Some(&two())).unwrap();
    let sheet = world.load_image("sprites/sheet.png").unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id();

    assert_eq!(world.set_sprite_slice(entity.to_bits(), sheet, "slime_0"), Ok(true));
    let sprite = world.bevy_world().get::<Sprite>(entity).expect("given a sprite");
    assert_eq!(sprite.texture_atlas.as_ref().map(|atlas| atlas.index), Some(1));
    assert_eq!(world.sprite_image(entity.to_bits()), Some(sheet));
    assert_eq!(world.set_sprite_slice(entity.to_bits(), sheet, "coins_0"), Ok(true));
    let sprite = world.bevy_world().get::<Sprite>(entity).unwrap();
    assert_eq!(sprite.texture_atlas.as_ref().map(|atlas| atlas.index), Some(0));

    let refused = |world: &mut AbyssWorld, image: u64, name: &str| match world.set_sprite_slice(
        entity.to_bits(),
        image,
        name,
    ) {
        Err(AbyssError::InvalidSpriteSheet(why)) => why,
        other => panic!("{name}: {other:?}"),
    };
    assert_eq!(
        refused(&mut world, sheet, "coins_9"),
        "sprites/sheet.png has no slice called `coins_9`; it has coins_0, slime_0"
    );
    let whole = world.load_image("sprites/whole.png").unwrap();
    assert!(refused(&mut world, whole, "coins_0").contains("whole.png is not cut into slices"));
    let made =
        world.create_image(1, 1, &[255, 255, 255, 255], crate::asset::ImageColor::Srgb).unwrap();
    assert!(refused(&mut world, made, "coins_0").contains("is no file's"));
    let sprite = world.bevy_world().get::<Sprite>(entity).unwrap();
    assert_eq!(sprite.texture_atlas.as_ref().map(|atlas| atlas.index), Some(0), "as it was");

    world.bevy_world_mut().despawn(entity);
    assert_eq!(world.set_sprite_slice(entity.to_bits(), sheet, "coins_0"), Ok(false));
    let _ = std::fs::remove_dir_all(&root);
}

/// A game's code gives a sprite an image by its id: the sprite is drawn at its file's Pixels Per
/// Unit, as one a scene gives the image is, not at a hundred pixels a unit.
#[test]
fn an_image_given_by_code_is_drawn_at_its_files_size() {
    use crate::world::{AbyssWorld, WorldSetup};

    let root = std::env::temp_dir().join(format!("abyss-sprite-given-{}", std::process::id()));
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    let checker = include_bytes!("../../../../../../assets/textures/checker.png");
    std::fs::write(root.join("sprites").join("top.png"), checker).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    let one =
        serde_json::json!({ "size": [192, 64], "slices": [], "pixelsPerUnit": 1.0 }).to_string();
    world.use_sprite_sheet("sprites/top.png", Some(&one)).unwrap();
    let top = world.load_image("sprites/top.png").unwrap();
    let entity = world.bevy_world_mut().spawn(Sprite::default()).id();

    assert_eq!(world.set_sprite_image(entity.to_bits(), top), Ok(true));
    let image = world.bevy_world().get::<Sprite>(entity).unwrap().image.id();
    let sheets = world.bevy_world().resource::<SpriteSheets>();
    assert_eq!(sheets.path_of_image(image), Some("sprites/top.png"));
    assert_eq!(
        sheets.units_per_pixel(image, Vec2::new(192.0, 64.0)),
        Vec2::ONE,
        "a pixel a unit, as its file says"
    );
    let _ = std::fs::remove_dir_all(&root);
}

/// The islands of what is not clear: eight-way neighbors one, overlapping ones one, a speck left
/// out, in rows from the top each from the left, though their tops differ.
#[test]
fn islands_are_found_in_rows() {
    let (width, height) = (24u32, 12u32);
    let mut solid = vec![false; (width * height) as usize];
    let mut fill = |x0: u32, y0: u32, x1: u32, y1: u32| {
        for y in y0..y1 {
            for x in x0..x1 {
                solid[(y * width + x) as usize] = true;
            }
        }
    };

    // The second row's first island is lower than its second's.
    fill(1, 7, 4, 11);
    fill(8, 6, 11, 10);
    // Two touching only at a corner are one island.
    fill(13, 1, 15, 3);
    fill(15, 3, 17, 5);
    // A figure with a hat apart from it, inside its rectangle once merged.
    fill(2, 1, 6, 5);
    fill(3, 0, 5, 1);
    fill(6, 5, 7, 6);
    // A V, its right arm reached only by going up from where it bends.
    fill(18, 6, 19, 7);
    fill(19, 7, 20, 8);
    fill(20, 6, 21, 7);
    // A speck.
    fill(22, 10, 23, 11);

    let found = islands_of(&solid, width, height, 2);
    assert_eq!(
        found,
        [
            URect::new(2, 0, 7, 6),
            URect::new(13, 1, 17, 5),
            URect::new(1, 7, 4, 11),
            URect::new(8, 6, 11, 10),
            URect::new(18, 6, 21, 8),
        ]
    );
    assert_eq!(islands_of(&solid, width, height, 1).len(), 6, "the speck kept");
    assert!(islands_of(&[false; 16], 4, 4, 1).is_empty());
}

/// Islands and a picture from an image file: its size, its pixels as they are, made smaller to fit;
/// and a file that is not an image refused.
#[test]
fn an_image_file_is_read_for_its_islands_and_its_picture() {
    let root = std::env::temp_dir().join(format!("abyss-islands-{}", std::process::id()));
    std::fs::create_dir_all(&root).unwrap();
    let path = root.join("two.png");
    let mut picture = image::RgbaImage::new(16, 8);
    for (x, y, pixel) in picture.enumerate_pixels_mut() {
        let inside = (1..4).contains(&x) && (1..4).contains(&y)
            || (9..15).contains(&x) && (2..7).contains(&y);
        *pixel = if inside { image::Rgba([200, 100, 50, 255]) } else { image::Rgba([0, 0, 0, 0]) };
    }
    picture.save(&path).unwrap();

    let (found, size) = super::islands(&path, 2).unwrap();
    assert_eq!(size, UVec2::new(16, 8));
    assert_eq!(found, [URect::new(1, 1, 4, 4), URect::new(9, 2, 15, 7)]);

    let whole = crate::texture::source(&path, 64).unwrap();
    assert_eq!(
        (whole.width, whole.height, whole.source_width, whole.source_height),
        (16, 8, 16, 8)
    );
    assert_eq!(&whole.pixels[(17 * 4)..(17 * 4 + 4)], [200, 100, 50, 255]);
    assert_eq!(&whole.pixels[..4], [0, 0, 0, 0], "clear, its alpha its own");

    let small = crate::texture::source(&path, 8).unwrap();
    assert_eq!((small.width, small.height, small.source_width), (8, 4, 16));
    assert_eq!(small.pixels.len(), 8 * 4 * 4);
    assert!(crate::texture::source(&path, 0).is_err());

    let text = root.join("not.png");
    std::fs::write(&text, b"not an image").unwrap();
    assert!(matches!(super::islands(&text, 1), Err(AbyssError::InvalidImage(_))));
    assert!(matches!(crate::texture::source(&text, 8), Err(AbyssError::InvalidImage(_))));
    let _ = std::fs::remove_dir_all(&root);
}
