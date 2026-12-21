use std::path::PathBuf;

use bevy_ecs::system::RunSystemOnce;
use bevy_math::Vec3;
use bevy_mesh::VertexAttributeValues;

use super::*;
use crate::sprite::sheet::id_text;
use crate::world::{AbyssWorld, WorldSetup};

const GRASS: u64 = 0x0123_4567_89ab_cdef;
const DIRT: u64 = 0x0fed_cba9_8765_4321;
const STONE: u64 = 0x1111_2222_3333_4444;

/// A cell `x` along and `y` up.
fn cell(x: i32, y: i32) -> IVec2 {
    IVec2::new(x, y)
}

/// Every cell holding a tile, and its tile, in order.
fn every(tiles: &Tiles) -> Vec<(IVec2, Tile)> {
    let mut all: Vec<_> = tiles.iter().collect();
    all.sort_by_key(|(cell, _)| (cell.y, cell.x));
    all
}

/// A Tilemap's tiles are kept as text and read back as they were - flipped or not, on either side
/// of its origin, in squares of their own - the slices named only those a cell still holds, a
/// square holding none not written, and no tiles nothing at all.
#[test]
fn its_tiles_are_kept_as_text_and_read_back() {
    let mut tiles = Tiles::default();
    assert_eq!(tiles.write(), "");
    assert!(tiles.is_empty());

    let flipped = Tile { slice: DIRT, flip_x: true, flip_y: false };
    let upside = Tile { slice: GRASS, flip_x: false, flip_y: true };
    assert_eq!(tiles.set(cell(0, 0), Some(Tile::of(GRASS))), Some((0, 0)));
    assert_eq!(tiles.set(cell(15, 15), Some(flipped)), Some((0, 0)));
    assert_eq!(tiles.set(cell(16, 0), Some(upside)), Some((1, 0)));
    assert_eq!(tiles.set(cell(-1, -17), Some(Tile::of(STONE))), Some((-1, -2)));
    assert_eq!(tiles.set(cell(0, 0), Some(Tile::of(GRASS))), None, "it held it already");
    assert_eq!(tiles.set(cell(40, 40), None), None, "nothing there to take away");

    let text = tiles.write();
    // Named in the order first held, the squares from the lowest.
    assert!(text.starts_with(&format!(
        "1|{},{},{}|",
        id_text(STONE),
        id_text(GRASS),
        id_text(DIRT)
    )));
    let read = Tiles::parse(&text).unwrap();
    assert_eq!(every(&read), every(&tiles));
    assert_eq!(read.get(cell(15, 15)), Some(flipped));
    assert_eq!(read.get(cell(16, 0)), Some(upside));
    assert_eq!(read.get(cell(-1, -17)), Some(Tile::of(STONE)));
    assert_eq!(read.get(cell(1, 0)), None);
    assert_eq!(read.write(), text, "written again, the same");

    // The slice no cell holds is not named, the square holding none not written.
    tiles.set(cell(0, 0), None);
    tiles.set(cell(16, 0), None);
    let text = tiles.write();
    assert!(text.starts_with(&format!("1|{},{}|", id_text(STONE), id_text(DIRT))), "{text}");
    assert_eq!(text.matches('|').count(), 3, "two squares: {text}");
    assert_eq!(every(&Tiles::parse(&text).unwrap()), every(&tiles));

    tiles.set(cell(15, 15), None);
    tiles.set(cell(-1, -17), None);
    assert!(tiles.is_empty());
    assert_eq!(tiles.write(), "");
    assert_eq!(Tiles::parse("").unwrap(), Tiles::default());
}

/// A cell is in the square it is in on either side of the origin, and its place in it is counted
/// row by row from the square's bottom left.
#[test]
fn a_cell_is_in_its_square() {
    assert_eq!(split(cell(0, 0)), ((0, 0), 0));
    assert_eq!(split(cell(15, 0)), ((0, 0), 15));
    assert_eq!(split(cell(0, 1)), ((0, 0), 16));
    assert_eq!(split(cell(16, 16)), ((1, 1), 0));
    assert_eq!(split(cell(-1, -1)), ((-1, -1), 255));
    assert_eq!(split(cell(-16, -17)), ((-1, -2), 15 * 16));
}

/// Text that does not say a Tilemap's tiles is refused, saying why: another version, a slice named
/// by no identity, a square at no place, not base64, too few cells, and a cell holding a slice the
/// text does not name.
#[test]
fn text_that_says_no_tiles_is_refused() {
    let mut tiles = Tiles::default();
    tiles.set(cell(0, 0), Some(Tile::of(GRASS)));
    let good = tiles.write();
    let square = good.rsplit_once(':').unwrap().1.to_owned();
    let short = base64_encode(&[1, 0, 0, 0]);
    // A cell holding the second slice of a text naming one.
    let mut far = vec![0u8; CELLS * 2];
    far[0] = 2;
    let far = base64_encode(&far);

    for bad in [
        format!("2|{}|0,0:{square}", id_text(GRASS)),
        format!("1|grass|0,0:{square}"),
        format!("1|{}|0:{square}", id_text(GRASS)),
        format!("1|{}|x,0:{square}", id_text(GRASS)),
        format!("1|{}|0,0:not base64!", id_text(GRASS)),
        format!("1|{}|0,0:{short}", id_text(GRASS)),
        format!("1|{}|0,0:{far}", id_text(GRASS)),
        "1".to_owned(),
    ] {
        assert!(matches!(Tiles::parse(&bad), Err(AbyssError::InvalidTiles(_))), "{bad}");
    }
    assert!(Tiles::parse(&good).is_ok());
}

/// Bytes written as base64 are read back, however many there are.
#[test]
fn base64_reads_back_what_it_wrote() {
    for length in 0..12 {
        let bytes: Vec<u8> = (0..length).map(|at| (at * 37 + 11) as u8).collect();
        let text = base64_encode(&bytes);
        assert_eq!(text.len() % 4, 0);
        assert_eq!(base64_decode(&text).as_deref(), Some(bytes.as_slice()), "{text}");
    }
    assert_eq!(base64_encode(b"Man"), "TWFu");
    assert_eq!(base64_encode(b"Ma"), "TWE=");
    assert_eq!(base64_decode("TQ=="), Some(b"M".to_vec()));
    assert_eq!(base64_decode("TQ="), None);
    assert_eq!(base64_decode("T==="), None);
}

/// A square's mesh is a quad a tile, a tile across, each its slice of the source flipped as it says,
/// its corners carrying the slice's rectangle for the shader to keep it to; and none for a square
/// holding no tile of a slice there is.
#[test]
fn a_squares_mesh_is_a_quad_a_tile_on_its_slice() {
    let mut tiles = Tiles::default();
    tiles.set(cell(17, 2), Some(Tile::of(GRASS)));
    tiles.set(cell(18, 2), Some(Tile { slice: GRASS, flip_x: true, flip_y: true }));
    tiles.set(cell(19, 2), Some(Tile::of(STONE)));
    let slices = [(GRASS, URect::new(32, 0, 64, 32))];
    let mesh =
        square_mesh(&tiles, (1, 0), Vec2::new(0.5, 2.0), UVec2::new(64, 64), &slices).unwrap();
    assert_eq!(mesh.count_vertices(), 8, "the stone's slice is not there");

    let Some(VertexAttributeValues::Float32x3(positions)) =
        mesh.attribute(Mesh::ATTRIBUTE_POSITION)
    else {
        panic!("positions");
    };
    assert_eq!(
        &positions[..4],
        &[[8.5, 4.0, 0.0], [9.0, 4.0, 0.0], [9.0, 6.0, 0.0], [8.5, 6.0, 0.0]]
    );

    let Some(VertexAttributeValues::Float32x2(uvs)) = mesh.attribute(Mesh::ATTRIBUTE_UV_0) else {
        panic!("uvs");
    };
    let (left, right, top, bottom) = (0.5, 1.0, 0.0, 0.5);
    assert_eq!(&uvs[..4], &[[left, bottom], [right, bottom], [right, top], [left, top]]);
    // Flipped both ways: its bottom left corner is the slice's top right.
    assert_eq!(&uvs[4..], &[[right, top], [left, top], [left, bottom], [right, bottom]]);

    // Each corner carries the slice's least corner and its greatest, flipped or not.
    let Some(VertexAttributeValues::Float32x4(rectangles)) = mesh.attribute(Mesh::ATTRIBUTE_COLOR)
    else {
        panic!("rectangles");
    };
    assert_eq!(rectangles, &vec![[0.5, 0.0, 1.0, 0.5]; 8]);

    assert!(square_mesh(&tiles, (0, 0), Vec2::ONE, UVec2::new(64, 64), &slices).is_none());
    assert!(square_mesh(&tiles, (1, 0), Vec2::ONE, UVec2::new(64, 64), &[]).is_none());
}

/// A project of a 64-pixel image cut into four 32-pixel slices, in a world that draws Tilemaps
/// with none of the renderer: the assets drawing makes.
fn project(name: &str) -> (AbyssWorld, PathBuf) {
    use bevy_asset::AssetApp;

    let root = std::env::temp_dir().join(format!("abyss-tilemap-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("sprites")).unwrap();
    let checker = include_bytes!("../../../../../assets/textures/checker.png");
    std::fs::write(root.join("sprites/tiles.png"), checker).unwrap();

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    {
        let app = world.app_mut().unwrap();
        if !app.world().contains_resource::<Assets<Mesh>>() {
            app.init_asset::<Mesh>();
        }
        app.init_asset::<TileMaterial>();
        if !app.is_plugin_added::<bevy_camera::visibility::VisibilityPlugin>() {
            app.add_plugins(bevy_camera::visibility::VisibilityPlugin);
        }
        drawing(app);
    }
    world.use_sprite_sheet("sprites/tiles.png", Some(&slices(&[0, 32]))).unwrap();
    (world, root)
}

/// The tile set's slices, as the editor writes them: grass at the top left, dirt beside it, stone
/// under it, each `side` pixels across from the left of each of `columns`.
fn slices(columns: &[u32]) -> String {
    serde_json::json!({
        "size": [64, 64],
        "pixelsPerUnit": 32.0,
        "slices": [
            { "id": id_text(GRASS), "name": "grass", "rect": [columns[0], 0, 32, 32] },
            { "id": id_text(DIRT), "name": "dirt", "rect": [columns[1], 0, 32, 32] },
            { "id": id_text(STONE), "name": "stone", "rect": [0, 32, 32, 32] },
        ],
    })
    .to_string()
}

/// A Tilemap whose tile set is the project's image.
fn tilemap(world: &mut AbyssWorld) -> Entity {
    let entity = world.bevy_world_mut().spawn(Tilemap::default()).id();
    let image = world.load_image("sprites/tiles.png").unwrap();
    world.set_tileset(entity.to_bits(), image).unwrap();
    entity
}

/// Each square drawn: where it is, its Tilemap, how many tiles its mesh holds, where its entity
/// is, whether it is seen, and its layer and order.
fn drawn(world: &mut AbyssWorld) -> Vec<(IVec2, Entity, usize, Vec3, Visibility, SortingOrder)> {
    let bevy = world.bevy_world_mut();
    let mut found: Vec<_> = bevy
        .query::<(&TileChunk, &Mesh2d, &GlobalTransform, &Visibility, &SortingOrder)>()
        .iter(bevy)
        .map(|(chunk, mesh, global, visibility, sorting)| {
            let quads = bevy.resource::<Assets<Mesh>>().get(&mesh.0).unwrap().count_vertices() / 4;
            (chunk.place, chunk.tilemap, quads, global.translation(), *visibility, *sorting)
        })
        .collect();
    found.sort_by_key(|(place, ..)| (place.y, place.x));
    found
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// A Tilemap's squares holding tiles are each a mesh of a quad a tile, drawn where it is, seen as
/// it is and at its layer and order, one of the engine's that the hierarchy does not list; a square
/// emptied goes, and every one goes with its Tilemap, taken off or gone.
#[test]
fn each_square_of_tiles_is_a_mesh_where_its_tilemap_is() {
    let (mut world, root) = project("squares");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    let cells = [
        TileCell::of(cell(0, 0), Some(Tile::of(GRASS))),
        TileCell::of(cell(1, 0), Some(Tile::of(DIRT))),
        TileCell::of(cell(-1, 0), Some(Tile::of(STONE))),
    ];
    world.set_tiles(bits, &cells).unwrap();
    frame(&mut world);

    let default = SortingOrder { layer: crate::sprite::DEFAULT_LAYER, order: 0 };
    assert_eq!(
        drawn(&mut world),
        vec![
            (cell(-1, 0), entity, 1, Vec3::ZERO, Visibility::Inherited, default),
            (cell(0, 0), entity, 2, Vec3::ZERO, Visibility::Inherited, default),
        ]
    );
    let chunks: Vec<Entity> = {
        let bevy = world.bevy_world_mut();
        bevy.query_filtered::<Entity, With<TileChunk>>().iter(bevy).collect()
    };
    // Drawn, the Tilemap carries nothing more than one never drawn: what the engine keeps of it is
    // beside it.
    let undrawn = world.bevy_world_mut().spawn(Tilemap::default()).id();
    assert_eq!(
        world.bevy_world().entity(entity).archetype().id(),
        world.bevy_world().entity(undrawn).archetype().id()
    );
    world.bevy_world_mut().despawn(undrawn);

    for chunk in &chunks {
        let found = world.bevy_world().entity(*chunk);
        assert!(crate::inspect::is_engine(&found), "the engine's, not the scene's");
        assert!(found.get::<bevy_ecs::hierarchy::ChildOf>().is_none());
        assert!(found.get::<bevy_camera::primitives::Aabb>().is_some(), "bounds to cull it by");
    }

    // Drawn with the tile set, tinted as its color says in linear light.
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().color = Color::srgb(1.0, 0.5, 0.0);
    frame(&mut world);
    let material = {
        let bevy = world.bevy_world_mut();
        let handle =
            bevy.query::<&MeshMaterial2d<TileMaterial>>().iter(bevy).next().unwrap().0.clone();
        bevy.resource::<Assets<TileMaterial>>().get(&handle).unwrap().clone()
    };
    let tileset = world.bevy_world().get::<Tilemap>(entity).unwrap().tileset.clone();
    assert_eq!(material.tileset, tileset);
    assert_eq!(material.tint, Color::srgb(1.0, 0.5, 0.0).to_linear().to_vec4());

    // Moved, hidden, put in another order: its squares follow.
    {
        let bevy = world.bevy_world_mut();
        let mut found = bevy.entity_mut(entity);
        found.insert((Transform::from_xyz(3.0, 4.0, 0.0), Visibility::Hidden));
        found.get_mut::<Tilemap>().unwrap().order_in_layer = 5;
    }
    frame(&mut world);
    frame(&mut world);
    let moved = SortingOrder { order: 5, ..default };
    for (_, _, _, at, visibility, sorting) in drawn(&mut world) {
        assert_eq!(
            (at, visibility, sorting),
            (Vec3::new(3.0, 4.0, 0.0), Visibility::Hidden, moved)
        );
    }

    // A square emptied goes; one changed is made again on its own entity.
    world
        .set_tiles(
            bits,
            &[TileCell::of(cell(-1, 0), None), TileCell::of(cell(2, 0), Some(Tile::of(GRASS)))],
        )
        .unwrap();
    frame(&mut world);
    let now = drawn(&mut world);
    assert_eq!(now.len(), 1);
    assert_eq!((now[0].0, now[0].2), (cell(0, 0), 3));
    frame(&mut world);
    let bevy = world.bevy_world_mut();
    assert_eq!(
        bevy.query::<&TileChunk>().iter(bevy).count(),
        1,
        "the emptied square's entity gone"
    );

    // Taken off, its squares go; given again, they come back; gone, they go.
    world.bevy_world_mut().entity_mut(entity).remove::<Tilemap>();
    frame(&mut world);
    assert!(drawn(&mut world).is_empty());
    assert!(!world.bevy_world().resource::<DrawnTilemaps>().0.contains_key(&entity), "let go of");

    let again = tilemap(&mut world);
    world.set_tiles(again.to_bits(), &cells).unwrap();
    frame(&mut world);
    assert_eq!(drawn(&mut world).len(), 2);
    world.bevy_world_mut().despawn(again);
    frame(&mut world);
    assert!(drawn(&mut world).is_empty());
    let _ = std::fs::remove_dir_all(root);
}

/// Bevy sees a square the frame it is made or shown, and not one hidden, that same frame, so none
/// is culled for a frame as hidden: as each is made, and as the Tilemap's parent is hidden and
/// shown again.
#[test]
fn squares_are_seen_the_frame_they_are_shown() {
    use bevy_camera::visibility::InheritedVisibility;

    let (mut world, root) = project("seen");
    let entity = tilemap(&mut world);
    let parent = world.bevy_world_mut().spawn((Transform::default(), Visibility::default())).id();
    world.bevy_world_mut().entity_mut(entity).insert(ChildOf(parent));

    // How many squares the frame shows, each one shown seen and each one hidden not.
    let shown = |world: &mut AbyssWorld| {
        frame(world);
        let bevy = world.bevy_world_mut();
        let mut shown = 0;
        for (chunk, visibility, inherited) in
            bevy.query::<(&TileChunk, &Visibility, &InheritedVisibility)>().iter(bevy)
        {
            let showing = *visibility != Visibility::Hidden;
            assert_eq!(inherited.get(), showing, "{:?} shown {showing}", chunk.place);
            shown += usize::from(showing);
        }
        shown
    };
    let bits = entity.to_bits();
    world.set_tiles(bits, &[TileCell::of(cell(0, 0), Some(Tile::of(GRASS)))]).unwrap();
    assert_eq!(shown(&mut world), 1);
    world.set_tiles(bits, &[TileCell::of(cell(-1, 0), Some(Tile::of(STONE)))]).unwrap();
    assert_eq!(shown(&mut world), 2);
    world.bevy_world_mut().entity_mut(parent).insert(Visibility::Hidden);
    assert_eq!(shown(&mut world), 0);
    world.bevy_world_mut().entity_mut(parent).insert(Visibility::Inherited);
    assert_eq!(shown(&mut world), 2);
    let _ = std::fs::remove_dir_all(root);
}

/// A Tilemap whose tile set's slices the world has not been given waits for them, and its squares
/// are made again as its image is cut again: each tile on its slice, wherever that now is.
#[test]
fn it_waits_for_its_slices_and_follows_them() {
    let (mut world, root) = project("slices");
    world.use_sprite_sheet("sprites/tiles.png", None).unwrap();
    let entity = tilemap(&mut world);
    world.set_tiles(entity.to_bits(), &[TileCell::of(cell(0, 0), Some(Tile::of(DIRT)))]).unwrap();
    frame(&mut world);
    assert!(drawn(&mut world).is_empty(), "no slices yet");

    let left = |world: &mut AbyssWorld| {
        let bevy = world.bevy_world_mut();
        let mesh = bevy.query::<&Mesh2d>().iter(bevy).next().unwrap().0.clone();
        let meshes = bevy.resource::<Assets<Mesh>>();
        let Some(VertexAttributeValues::Float32x2(uvs)) =
            meshes.get(&mesh).unwrap().attribute(Mesh::ATTRIBUTE_UV_0)
        else {
            panic!("uvs");
        };
        uvs[0][0]
    };
    world.use_sprite_sheet("sprites/tiles.png", Some(&slices(&[0, 32]))).unwrap();
    frame(&mut world);
    assert_eq!(drawn(&mut world).len(), 1);
    assert!((left(&mut world) - 0.5).abs() < 0.001);

    // Cut again, dirt moved to the left: its tile follows it.
    world.use_sprite_sheet("sprites/tiles.png", Some(&slices(&[32, 0]))).unwrap();
    frame(&mut world);
    assert!(left(&mut world).abs() < 0.001);
    let _ = std::fs::remove_dir_all(root);
}

/// A Tilemap's tile set is among its choices, as a sprite's image is: none, or the file it was read
/// from by its path; two the same or not as their tile sets are.
#[test]
fn its_tile_set_is_among_its_choices() {
    let (mut world, root) = project("choices");
    let (component, ..) = world.component_lookup("Tilemap").unwrap();
    let plain = world.bevy_world_mut().spawn(Tilemap::default()).id();
    let entity = world.bevy_world_mut().spawn(Tilemap::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld| {
        let read = world.read_choices(bits, component).unwrap();
        read.into_iter().find(|(path, _)| path == TILESET_CHOICE).map(|(_, json)| json)
    };
    assert_eq!(read(&world).as_deref(), Some("null"));

    world
        .write_choice(bits, component, TILESET_CHOICE, r#"{"image":"sprites/tiles.png"}"#)
        .unwrap();
    let written: serde_json::Value = serde_json::from_str(&read(&world).unwrap()).unwrap();
    assert_eq!(written["image"], "sprites/tiles.png");
    assert!(!same_tileset(world.bevy_world(), entity, plain));
    assert_ne!(world.tileset_of(bits).unwrap(), crate::asset::NO_ASSET);
    assert!(world.write_choice(bits, component, TILESET_CHOICE, "{}").is_err(), "names no file");

    world.write_choice(bits, component, TILESET_CHOICE, "null").unwrap();
    assert!(same_tileset(world.bevy_world(), entity, plain));
    assert_eq!(world.tileset_of(bits).unwrap(), crate::asset::NO_ASSET);
    let _ = std::fs::remove_dir_all(root);
}

/// A game's code sets and reads a Tilemap's tiles by where they are, and every one, finds a slice by
/// its name, takes every tile off, and finds the cell a point of the world is over; an entity with no
/// Tilemap, one gone and bits packing none are refused, as are tiles no size across.
#[test]
fn code_sets_and_reads_its_tiles() {
    let (mut world, root) = project("code");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    let grass = world.tileset_slice_named(bits, "grass").unwrap();
    assert_eq!(grass, GRASS);
    assert!(matches!(
        world.tileset_slice_named(bits, "lava"),
        Err(AbyssError::InvalidSpriteSheet(why)) if why.contains("grass, dirt, stone")
    ));

    let flipped = TileCell {
        flags: TileCell::FLIP_X | TileCell::FLIP_Y,
        ..TileCell::of(cell(-3, 7), Some(Tile::of(DIRT)))
    };
    world.set_tiles(bits, &[TileCell::of(cell(2, 1), Some(Tile::of(grass))), flipped]).unwrap();
    assert_eq!(world.tile_at(bits, 2, 1).unwrap(), TileCell::of(cell(2, 1), Some(Tile::of(GRASS))));
    assert_eq!(world.tile_at(bits, -3, 7).unwrap(), flipped);
    assert_eq!(world.tile_at(bits, 0, 0).unwrap().slice, 0, "none");
    let mut all = world.tiles(bits).unwrap();
    all.sort_by_key(|each| (each.x, each.y));
    assert_eq!(all, [flipped, TileCell::of(cell(2, 1), Some(Tile::of(GRASS)))], "every tile");

    // Read through what drawing it read, and through its text alone, the same.
    frame(&mut world);
    assert_eq!(world.tile_at(bits, -3, 7).unwrap(), flipped);
    assert_eq!(world.tiles(bits).unwrap().len(), 2);
    world.set_tiles(bits, &[TileCell::of(cell(-3, 7), None)]).unwrap();
    assert_eq!(world.tiles(bits).unwrap(), [TileCell::of(cell(2, 1), Some(Tile::of(GRASS)))]);
    assert_eq!(world.tile_at(bits, -3, 7).unwrap().slice, 0);
    let text = world.bevy_world().get::<Tilemap>(entity).unwrap().tiles.clone();
    assert_eq!(Tiles::parse(&text).unwrap().get(cell(2, 1)), Some(Tile::of(GRASS)));

    world.clear_tiles(bits).unwrap();
    assert!(world.bevy_world().get::<Tilemap>(entity).unwrap().tiles.is_empty());
    assert!(world.tiles(bits).unwrap().is_empty());
    frame(&mut world);
    assert!(drawn(&mut world).is_empty());

    // The cell under a point: its entity moved, a tile half a unit across, then its tile set's own.
    {
        let bevy = world.bevy_world_mut();
        bevy.entity_mut(entity).insert(GlobalTransform::from_xyz(10.0, 0.0, 0.0));
        bevy.get_mut::<Tilemap>(entity).unwrap().tile_size = Vec2::splat(0.5);
    }
    assert_eq!(world.tilemap_cell_at(bits, [10.75, 1.2, 0.0]).unwrap(), [1, 2]);
    assert_eq!(world.tilemap_cell_at(bits, [9.9, -0.1, 3.0]).unwrap(), [-1, -1]);
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tile_size = Vec2::ZERO;
    assert_eq!(
        world.tilemap_cell_at(bits, [10.75, 1.2, 0.0]).unwrap(),
        [0, 1],
        "its tile set's own, a unit"
    );

    let bare = world.bevy_world_mut().spawn_empty().id().to_bits();
    assert!(matches!(world.set_tiles(bare, &[]), Err(AbyssError::ComponentNotPresent { .. })));
    assert!(matches!(world.tile_at(bare, 0, 0), Err(AbyssError::ComponentNotPresent { .. })));
    assert!(matches!(world.clear_tiles(bare), Err(AbyssError::ComponentNotPresent { .. })));
    assert!(matches!(world.tileset_of(bare), Err(AbyssError::ComponentNotPresent { .. })));
    assert!(matches!(world.tile_at(0, 0, 0), Err(AbyssError::MalformedEntityId(0))));

    // Tiles that cannot be read are said, and kept as they are.
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tiles = "9|".to_owned();
    assert!(matches!(world.tile_at(bits, 0, 0), Err(AbyssError::InvalidTiles(_))));
    assert!(matches!(
        world.set_tiles(bits, &[TileCell::of(cell(0, 0), Some(Tile::of(GRASS)))]),
        Err(AbyssError::InvalidTiles(_))
    ));
    assert_eq!(world.bevy_world().get::<Tilemap>(entity).unwrap().tiles, "9|");
    let _ = std::fs::remove_dir_all(root);
}

/// A game's Rust systems set and read tiles through `GameTilemaps`, many written at once.
#[test]
fn a_games_systems_set_tiles() {
    let (mut world, root) = project("systems");
    let entity = tilemap(&mut world);
    frame(&mut world);
    let bevy = world.bevy_world_mut();
    let row: Vec<(IVec2, Option<Tile>)> =
        (0..40).map(|x| (cell(x, 0), Some(Tile::of(STONE)))).collect();
    bevy.run_system_once(move |mut tilemaps: GameTilemaps| {
        tilemaps.set_tiles(entity, &row);
        tilemaps.set_tile(entity, cell(5, 0), None);
        assert_eq!(tilemaps.tile(entity, cell(39, 0)), Some(Tile::of(STONE)));
        assert_eq!(tilemaps.tile(entity, cell(5, 0)), None);
    })
    .unwrap();
    frame(&mut world);
    let squares: Vec<_> =
        drawn(&mut world).into_iter().map(|(place, _, quads, ..)| (place, quads)).collect();
    assert_eq!(squares, vec![(cell(0, 0), 15), (cell(1, 0), 16), (cell(2, 0), 8)]);
    let _ = std::fs::remove_dir_all(root);
}

/// A fill takes the cells joined by their sides holding what the one filled holds - a room's floor
/// inside its walls and not past them - and empty ones no further than the rectangle round the
/// tiles and the cell; a fill with what is there changes nothing, and one with nothing empties.
#[test]
fn a_fill_takes_what_is_joined_and_no_more() {
    let (mut world, root) = project("fill");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    let stone = |x, y| TileCell::of(cell(x, y), Some(Tile::of(STONE)));
    // A ring of stone round a room four wide and three high.
    let mut walls: Vec<TileCell> = (0..6).flat_map(|x| [stone(x, 0), stone(x, 4)]).collect();
    walls.extend((1..4).flat_map(|y| [stone(0, y), stone(5, y)]));
    world.set_tiles(bits, &walls).unwrap();

    let grass = |x, y| TileCell::of(cell(x, y), Some(Tile::of(GRASS)));
    assert_eq!(world.fill_tiles(bits, grass(2, 2)).unwrap(), 12, "the room's floor");
    assert_eq!(world.tile_at(bits, 1, 3).unwrap(), grass(1, 3));
    assert_eq!(world.tile_at(bits, 0, 2).unwrap(), stone(0, 2), "the wall stays");
    assert_eq!(world.tile_at(bits, 6, 2).unwrap().slice, 0, "nothing past it");
    assert_eq!(world.fill_tiles(bits, grass(4, 1)).unwrap(), 0, "grass already");

    // Outside, the empty cells as far as the rectangle round the tiles and the cell: two columns.
    let dirt = TileCell::of(cell(7, 2), Some(Tile::of(DIRT)));
    assert_eq!(world.fill_tiles(bits, dirt).unwrap(), 10);
    assert_eq!(world.tile_at(bits, 6, 0).unwrap().slice, DIRT);
    assert_eq!(world.tile_at(bits, 8, 2).unwrap().slice, 0);

    // The ring emptied, every stone of it joined to the one filled.
    assert_eq!(world.fill_tiles(bits, TileCell::of(cell(0, 0), None)).unwrap(), 18);
    assert_eq!(world.tile_at(bits, 5, 4).unwrap().slice, 0);
    let _ = std::fs::remove_dir_all(root);
}

/// A change of a few cells writes only their squares of the text, and the text is always what
/// writing the tiles whole writes: squares changed, emptied and filled for the first time, on both
/// sides of the origin. A slice first held, or one no longer held, has the whole written again.
#[test]
fn a_change_writes_its_squares_and_the_text_is_the_whole_texts() {
    // A fixed run of changes, each a few cells in the twelve squares round the origin.
    let mut seed: u32 = 0x9e37_79b9;
    let mut next = |below: u32| {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        seed % below
    };
    let slices = [GRASS, DIRT, STONE];
    let mut tiles = Tiles::default();
    let mut text = String::new();
    let mut written = None;
    let (mut squares, mut wholes) = (0, 0);
    for _ in 0..2000 {
        let mut changed = BTreeSet::new();
        for _ in 0..=next(3) {
            let at = cell(next(64) as i32 - 32, next(48) as i32 - 24);
            let tile = (next(4) > 0).then(|| Tile {
                slice: slices[next(3) as usize],
                flip_x: next(2) == 0,
                flip_y: false,
            });
            changed.extend(tiles.set(at, tile));
        }
        if changed.is_empty() {
            continue;
        }
        let rewrite = tiles.rewrite(&text, &mut written, &changed);
        match rewrite {
            Rewrite::Whole(_) => wholes += 1,
            Rewrite::Squares(_) => squares += 1,
        }
        rewrite.apply(&mut text);
        assert_eq!(text, tiles.write());
        assert_eq!(written, Some(Written::of(&tiles)));
    }
    assert!(squares > wholes * 20, "{squares} written by their squares, {wholes} whole");

    // A square emptied is taken out of the text, and one filled for the first time put in.
    let mut write = |tiles: &Tiles, changed: BTreeSet<(i32, i32)>| {
        let rewrite = tiles.rewrite(&text, &mut written, &changed);
        rewrite.apply(&mut text);
        assert_eq!(text, tiles.write());
        matches!(rewrite, Rewrite::Squares(_))
    };
    for x in 0..CHUNK {
        for y in 0..CHUNK {
            tiles.set(cell(x, y), None);
        }
    }
    assert!(write(&tiles, [(0, 0)].into()), "the square emptied alone");
    let far = tiles.set(cell(100, -100), Some(Tile::of(GRASS))).unwrap();
    assert!(write(&tiles, [far].into()), "the square filled alone");
    let new = tiles.set(cell(101, -100), Some(Tile::of(0x42))).unwrap();
    assert!(!write(&tiles, [new].into()), "a slice first held: the whole");
}

/// What the engine keeps of a Tilemap's tiles follows whatever else changes it: its text written
/// over at the same tick a tile was set, as an undo puts it back, is read again at the next ask,
/// and the next tile set is set on it; a change to another of its fields keeps the tiles read and
/// the outline made of them; and text the drawing could not read is refused, as before it drew.
#[test]
fn the_kept_tiles_follow_a_tilemap_changed_elsewhere() {
    let (mut world, root) = project("followed");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    let mut undone = Tiles::default();
    undone.set(cell(0, 0), Some(Tile::of(DIRT)));
    let undone = undone.write();

    world.set_tiles(bits, &[TileCell::of(cell(0, 0), Some(Tile::of(GRASS)))]).unwrap();
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tiles.clone_from(&undone);
    assert_eq!(world.tile_at(bits, 0, 0).unwrap().slice, DIRT, "read again at the same tick");

    world.set_tiles(bits, &[TileCell::of(cell(20, 0), Some(Tile::of(STONE)))]).unwrap();
    let text = world.bevy_world().get::<Tilemap>(entity).unwrap().tiles.clone();
    let read = Tiles::parse(&text).unwrap();
    assert_eq!(read.get(cell(0, 0)), Some(Tile::of(DIRT)), "set on what was put back");
    assert_eq!(read.get(cell(20, 0)), Some(Tile::of(STONE)));
    assert_eq!(text, read.write());

    let (version, _) = world.tilemap_outlines(bits).unwrap();
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().color = Color::BLACK;
    assert_eq!(world.tilemap_outline_version(bits).unwrap(), version, "its tiles not read again");

    frame(&mut world);
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tiles.clear();
    frame(&mut world);
    assert_eq!(world.tile_at(bits, 0, 0).unwrap().slice, 0);
    assert!(drawn(&mut world).is_empty());

    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tiles = "9|".to_owned();
    frame(&mut world);
    assert!(matches!(world.tile_at(bits, 0, 0), Err(AbyssError::InvalidTiles(_))));
    let _ = std::fs::remove_dir_all(root);
}

/// A world that draws nothing, given no Tilemaps by an install at all, keeps a Tilemap's tiles as a
/// drawn one does: read once, not again at every ask.
#[test]
fn a_world_that_draws_nothing_keeps_the_tiles_too() {
    let mut world = AbyssWorld::new();
    let entity = world.bevy_world_mut().spawn(Tilemap::default()).id();
    let bits = entity.to_bits();
    world.set_tiles(bits, &[TileCell::of(cell(3, 4), Some(Tile::of(GRASS)))]).unwrap();
    let kept =
        |world: &AbyssWorld| world.bevy_world().resource::<DrawnTilemaps>().0[&entity].generation;
    let first = kept(&world);

    assert_eq!(world.tile_at(bits, 3, 4).unwrap().slice, GRASS);
    assert_eq!(world.tiles(bits).unwrap().len(), 1);
    assert_eq!(kept(&world), first, "not read again");
}

/// Tiles of the slices `solid` holds at each cell `cells` names, in rows from the top.
fn laid(rows: &[&str]) -> Tiles {
    let mut tiles = Tiles::default();
    let top = rows.len() as i32 - 1;
    for (row, line) in rows.iter().enumerate() {
        for (column, mark) in line.chars().enumerate() {
            let slice = match mark {
                '#' => GRASS,
                '=' => DIRT,
                '.' => STONE,
                _ => continue,
            };
            tiles.set(cell(column as i32, top - row as i32), Some(Tile::of(slice)));
        }
    }
    tiles
}

/// Grass is solid, dirt one-way and stone met by nothing.
fn kinds(slice: u64) -> TileCollision {
    match slice {
        GRASS => TileCollision::Solid,
        DIRT => TileCollision::OneWay,
        _ => TileCollision::None,
    }
}

/// A loop's corners as whole cells.
fn corners(outline: &TileOutline) -> Vec<(i32, i32)> {
    outline.points.iter().map(|point| (point.x.round() as i32, point.y.round() as i32)).collect()
}

/// A block of solid tiles is one loop round it, anticlockwise from its lowest left corner, each
/// side one straight piece whatever its length, scaled by the tile size; tiles met by nothing are
/// left out.
#[test]
fn a_block_is_one_loop_of_its_corners() {
    let tiles = laid(&["###.", "###."]);
    let outlines = outline_of(&tiles, kinds, Vec2::ONE);
    assert_eq!(outlines.len(), 1);
    assert!(outlines[0].closed && !outlines[0].one_way);
    assert_eq!(corners(&outlines[0]), [(0, 0), (3, 0), (3, 2), (0, 2)]);

    let halved = outline_of(&tiles, kinds, Vec2::new(0.5, 2.0));
    assert_eq!(
        halved[0].points,
        [Vec2::ZERO, Vec2::new(1.5, 0.0), Vec2::new(1.5, 4.0), Vec2::new(0.0, 4.0)]
    );
    assert!(outline_of(&laid(&["...."]), kinds, Vec2::ONE).is_empty());
}

/// A ring is a loop round it, anticlockwise, and a loop round its hole, clockwise, the solid on the
/// left of each; an L is one loop of six corners; and two blocks touching only at a corner are two
/// loops, each round its own.
#[test]
fn rings_holes_and_corners_are_kept_apart() {
    let ring = outline_of(&laid(&["###", "# #", "###"]), kinds, Vec2::ONE);
    assert_eq!(ring.len(), 2);
    assert_eq!(corners(&ring[0]), [(0, 0), (3, 0), (3, 3), (0, 3)]);
    assert_eq!(corners(&ring[1]), [(1, 1), (1, 2), (2, 2), (2, 1)], "round the hole the other way");

    let l = outline_of(&laid(&["#  ", "#  ", "###"]), kinds, Vec2::ONE);
    assert_eq!(corners(&l[0]), [(0, 0), (3, 0), (3, 1), (1, 1), (1, 3), (0, 3)]);

    let touching = outline_of(&laid(&[" #", "# "]), kinds, Vec2::ONE);
    assert_eq!(touching.len(), 2);
    assert_eq!(corners(&touching[0]), [(0, 0), (1, 0), (1, 1), (0, 1)]);
    assert_eq!(corners(&touching[1]), [(1, 1), (2, 1), (2, 2), (1, 2)]);
}

/// A row of one-way tiles is a line along its top, going left, one a run; one under another, or
/// under a solid tile, is none, and one beside a solid tile ends at it.
#[test]
fn one_way_tiles_are_met_along_their_tops() {
    let outlines =
        outline_of(&laid(&["  =  ", "  =  ", "==#==", "     ", "=== ="]), kinds, Vec2::ONE);
    let lines: Vec<_> = outlines.iter().filter(|outline| outline.one_way).map(corners).collect();
    assert!(outlines.iter().filter(|outline| outline.one_way).all(|outline| !outline.closed));
    assert_eq!(
        lines,
        [
            vec![(3, 1), (0, 1)],
            vec![(5, 1), (4, 1)],
            vec![(2, 3), (0, 3)],
            vec![(5, 3), (3, 3)],
            vec![(3, 5), (2, 5)],
        ]
    );
    assert_eq!(outlines.iter().filter(|outline| outline.closed).count(), 1, "the grass tile");
}

/// A Tilemap's outline is kept: asked again unchanged, it is the same version; its tiles, its tile
/// set's collisions and its tile size each make it again. A tile of a slice the tile set has not is
/// met by nothing, and while the world knows none of its slices, every tile is solid.
#[test]
fn an_outline_is_kept_until_what_it_is_made_of_changes() {
    let (mut world, root) = project("outline");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    world
        .set_tiles(
            bits,
            &[
                TileCell::of(cell(0, 0), Some(Tile::of(GRASS))),
                TileCell::of(cell(1, 0), Some(Tile::of(DIRT))),
            ],
        )
        .unwrap();
    let (first, outlines) = world.tilemap_outlines(bits).unwrap();
    assert_eq!(outlines.len(), 1);
    assert_eq!(
        corners(&outlines[0]),
        [(0, 0), (2, 0), (2, 1), (0, 1)],
        "every slice solid as the sheet says none"
    );
    assert_eq!(world.tilemap_outline_version(bits).unwrap(), first);

    world.set_tiles(bits, &[TileCell::of(cell(5, 0), Some(Tile::of(GRASS)))]).unwrap();
    let second = world.tilemap_outline_version(bits).unwrap();
    assert!(second > first);
    assert_eq!(world.tilemap_outlines(bits).unwrap().1.len(), 2);

    // Dirt one-way, stone met by nothing.
    let sheet = serde_json::json!({
        "size": [64, 64],
        "pixelsPerUnit": 32.0,
        "slices": [
            { "id": id_text(GRASS), "name": "grass", "rect": [0, 0, 32, 32] },
            { "id": id_text(DIRT), "name": "dirt", "rect": [32, 0, 32, 32], "collision": "oneWay" },
            { "id": id_text(STONE), "name": "stone", "rect": [0, 32, 32, 32], "collision": "none" },
        ],
    })
    .to_string();
    world.use_sprite_sheet("sprites/tiles.png", Some(&sheet)).unwrap();
    world
        .set_tiles(
            bits,
            &[
                TileCell::of(cell(9, 9), Some(Tile::of(STONE))),
                TileCell::of(cell(7, 7), Some(Tile::of(0x77))),
            ],
        )
        .unwrap();
    let (third, outlines) = world.tilemap_outlines(bits).unwrap();
    assert!(third > second);
    assert_eq!(outlines.iter().filter(|outline| outline.closed).count(), 2, "the two grass tiles");
    assert_eq!(
        outlines.iter().filter(|outline| outline.one_way).map(corners).collect::<Vec<_>>(),
        [vec![(2, 1), (1, 1)]]
    );

    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tile_size = Vec2::splat(0.5);
    let (fourth, outlines) = world.tilemap_outlines(bits).unwrap();
    assert!(fourth > third);
    assert_eq!(outlines[0].points[1], Vec2::new(0.5, 0.0));

    let bare = world.bevy_world_mut().spawn_empty().id().to_bits();
    assert!(matches!(
        world.tilemap_outline_version(bare),
        Err(AbyssError::ComponentNotPresent { .. })
    ));
    let _ = std::fs::remove_dir_all(root);
}

/// A loop's corners in a cell's thirty-seconds.
fn in_pixels(outline: &TileOutline) -> Vec<(i32, i32)> {
    outline
        .points
        .iter()
        .map(|point| ((point.x * 32.0).round() as i32, (point.y * 32.0).round() as i32))
        .collect()
}

/// A slice whose art shows only a strip down its right is traced round the strip, and a column of
/// its tiles is one tall loop round them, with no seam between two; one flipped across is its own
/// strip, down the left of its cell.
#[test]
fn a_thin_wall_traced_is_met_where_it_is_drawn() {
    let wall = SliceShape::traced(|column, _| column >= 25, UVec2::splat(32), DEFAULT_SMOOTHING);
    assert_eq!(
        wall.loops,
        [vec![
            Vec2::new(25.0, 0.0),
            Vec2::new(32.0, 0.0),
            Vec2::new(32.0, 32.0),
            Vec2::new(25.0, 32.0)
        ]]
    );

    let column = laid(&["#", "#", "#"]);
    let met = |_| (TileCollision::Solid, Some(&wall));
    let outlines = shaped_outline_of(&column, met, Vec2::ONE);
    assert_eq!(outlines.len(), 1, "one loop up the column");
    assert_eq!(in_pixels(&outlines[0]), [(25, 0), (32, 0), (32, 96), (25, 96)]);

    let mut flipped = column.clone();
    flipped.set(cell(0, 1), Some(Tile { slice: GRASS, flip_x: true, flip_y: false }));
    let outlines = shaped_outline_of(&flipped, met, Vec2::ONE);
    assert_eq!(outlines.len(), 3);
    assert_eq!(
        in_pixels(&outlines[1]),
        [(0, 32), (7, 32), (7, 64), (0, 64)],
        "anticlockwise still"
    );
}

/// Shapes drawn on a slice are filled whichever way round they were drawn, from its top left down;
/// a half tile beside a whole one is one loop round both, and a slope flipped across rises the
/// other way. A shape of two corners is none, and a corner past the slice is at its side.
#[test]
fn drawn_shapes_join_their_neighbors_and_mirror() {
    let half = SliceShape::drawn(
        &[vec![
            Vec2::new(0.0, 32.0),
            Vec2::new(32.0, 32.0),
            Vec2::new(32.0, 16.0),
            Vec2::new(0.0, 16.0),
        ]],
        UVec2::splat(32),
    );
    assert_eq!(
        half.loops,
        [vec![
            Vec2::new(0.0, 0.0),
            Vec2::new(32.0, 0.0),
            Vec2::new(32.0, 16.0),
            Vec2::new(0.0, 16.0)
        ]],
        "anticlockwise"
    );

    let row = laid(&["#="]);
    let outlines = shaped_outline_of(
        &row,
        |slice| (TileCollision::Solid, (slice == DIRT).then_some(&half)),
        Vec2::ONE,
    );
    assert_eq!(outlines.len(), 1);
    assert_eq!(in_pixels(&outlines[0]), [(0, 0), (64, 0), (64, 16), (32, 16), (32, 32), (0, 32)]);

    let slope = SliceShape::drawn(
        &[vec![Vec2::new(0.0, 32.0), Vec2::new(32.0, 32.0), Vec2::new(32.0, 0.0)]],
        UVec2::splat(32),
    );
    let mut tiles = Tiles::default();
    tiles.set(cell(0, 0), Some(Tile { slice: GRASS, flip_x: true, flip_y: false }));
    let outlines = shaped_outline_of(&tiles, |_| (TileCollision::Solid, Some(&slope)), Vec2::ONE);
    assert_eq!(in_pixels(&outlines[0]), [(0, 0), (32, 0), (0, 32)], "rising to the left");

    assert!(SliceShape::drawn(&[vec![Vec2::ZERO, Vec2::ONE]], UVec2::splat(32)).loops.is_empty());
    let past = SliceShape::drawn(
        &[vec![Vec2::new(-5.0, 40.0), Vec2::new(40.0, 40.0), Vec2::new(40.0, 0.0)]],
        UVec2::splat(32),
    );
    assert_eq!(past.loops[0], [Vec2::new(0.0, 0.0), Vec2::new(32.0, 0.0), Vec2::new(32.0, 32.0)]);
}

/// What shows of a ring is a loop round it, anticlockwise, and one round its hole, clockwise.
#[test]
fn a_traced_ring_keeps_its_hole() {
    let inside = |at: u32, from: u32, to: u32| (from..to).contains(&at);
    let ring = SliceShape::traced(
        |column, row| {
            inside(column, 1, 7)
                && inside(row, 1, 7)
                && !(inside(column, 3, 5) && inside(row, 3, 5))
        },
        UVec2::splat(8),
        0.0,
    );
    assert_eq!(ring.loops.len(), 2);
    let area = |corners: &Vec<Vec2>| {
        (0..corners.len())
            .map(|at| corners[at].perp_dot(corners[(at + 1) % corners.len()]))
            .sum::<f32>()
            / 2.0
    };
    assert_eq!(area(&ring.loops[0]), 36.0);
    assert_eq!(area(&ring.loops[1]), -4.0);
}

/// Steps of a pixel are straightened into a slope by a smoothing of a pixel and kept by none; where
/// the outline meets the slice's sides stays. Traced from a picture, the corners are from its top
/// left down.
#[test]
fn stair_steps_are_straightened_by_the_smoothing() {
    // Each column shows from the bottom as far up as it is along: steps up to the right.
    let steps = |column: u32, row: u32| 7 - row <= column;
    let exact = SliceShape::traced(steps, UVec2::splat(8), 0.0);
    assert_eq!(exact.loops[0].len(), 4 + 14);
    let smooth = SliceShape::traced(steps, UVec2::splat(8), 1.0);
    assert_eq!(
        smooth.loops[0],
        [
            Vec2::new(0.0, 0.0),
            Vec2::new(8.0, 0.0),
            Vec2::new(8.0, 8.0),
            Vec2::new(7.0, 8.0),
            Vec2::new(0.0, 1.0)
        ]
    );

    let picture: Vec<u8> = (0..8 * 8)
        .flat_map(|at: u32| [255, 255, 255, if steps(at % 8, at / 8) { 255 } else { 0 }])
        .collect();
    let (sizes, whole) = ([8, 8, 8, 8], [0, 0, 8, 8]);
    let traced = trace_picture(&picture, sizes, whole, 1.0).unwrap();
    assert_eq!(
        traced[0],
        [
            Vec2::new(0.0, 8.0),
            Vec2::new(8.0, 8.0),
            Vec2::new(8.0, 0.0),
            Vec2::new(7.0, 0.0),
            Vec2::new(0.0, 7.0)
        ],
        "from the top left down"
    );
    assert!(trace_picture(&picture, sizes, [0, 0, 9, 8], 1.0).is_err());
    assert!(trace_picture(&picture, sizes, whole, -1.0).is_err());
    assert!(trace_picture(&picture[..10], sizes, whole, 1.0).is_err());

    // A picture half its source's size: each of its pixels two of the source's each way.
    let halved: Vec<u8> =
        (0..4 * 4).flat_map(|at: u32| [255, 255, 255, if at % 4 >= 2 { 255 } else { 0 }]).collect();
    let traced = trace_picture(&halved, [4, 4, 8, 8], whole, 0.0).unwrap();
    assert_eq!(
        traced[0],
        [Vec2::new(4.0, 8.0), Vec2::new(8.0, 8.0), Vec2::new(8.0, 0.0), Vec2::new(4.0, 0.0)]
    );
}

/// A one-way tile is met along the top of its shape: a plank along the bottom of its cell is a line
/// at the plank's top, which a tile above that does not reach it leaves be.
#[test]
fn a_one_way_plank_is_met_along_its_top() {
    let plank = SliceShape::drawn(
        &[vec![
            Vec2::new(0.0, 24.0),
            Vec2::new(32.0, 24.0),
            Vec2::new(32.0, 32.0),
            Vec2::new(0.0, 32.0),
        ]],
        UVec2::splat(32),
    );
    let outlines = shaped_outline_of(
        &laid(&["#", "==", "#"]),
        |slice| match slice {
            DIRT => (TileCollision::OneWay, Some(&plank)),
            _ => (TileCollision::Solid, None),
        },
        Vec2::ONE,
    );
    let lines: Vec<_> = outlines.iter().filter(|outline| outline.one_way).map(in_pixels).collect();
    assert_eq!(lines, [vec![(64, 40), (0, 40)]]);
    assert_eq!(outlines.iter().filter(|outline| outline.closed).count(), 2);
}

/// A slice's shape is read from its sidecar: traced smoothed a pixel where it says nothing, drawn
/// with a corner past the slice taken to its side; a smoothing below zero, a shape of two corners
/// or a shape of no kind is refused.
#[test]
fn a_slices_shape_is_read_from_its_sidecar() {
    let sheet = |shape: serde_json::Value| {
        Sheet::parse(
            &serde_json::json!({
                "size": [64, 64],
                "pixelsPerUnit": 32.0,
                "slices": [{ "id": id_text(GRASS), "name": "grass", "rect": [0, 0, 32, 32], "shape": shape }],
            })
            .to_string(),
        )
    };
    assert_eq!(sheet(serde_json::json!("full")).unwrap().slices[0].shape, TileShape::Full);
    assert_eq!(
        sheet(serde_json::json!({ "traced": {} })).unwrap().slices[0].shape,
        TileShape::Traced { smoothing: 1.0 }
    );
    assert_eq!(
        sheet(serde_json::json!({ "traced": { "smoothing": 0 } })).unwrap().slices[0].shape,
        TileShape::Traced { smoothing: 0.0 }
    );
    assert_eq!(
        sheet(serde_json::json!({ "drawn": [[[25, 0], [40, 0], [40, 32], [25, 32]]] }))
            .unwrap()
            .slices[0]
            .shape,
        TileShape::Drawn(vec![vec![
            Vec2::new(25.0, 0.0),
            Vec2::new(32.0, 0.0),
            Vec2::new(32.0, 32.0),
            Vec2::new(25.0, 32.0)
        ]])
    );
    assert!(sheet(serde_json::json!({ "traced": { "smoothing": -1 } })).is_err());
    assert!(sheet(serde_json::json!({ "drawn": [[[0, 0], [1, 1]]] })).is_err());
    assert!(sheet(serde_json::json!("round")).is_err());
}

/// A Tilemap's outline follows its slices' shapes: one drawn makes it again, and one traced
/// follows the image as it changes.
#[test]
fn an_outline_follows_its_slices_shapes_and_their_art() {
    let (mut world, root) = project("shapes");
    let entity = tilemap(&mut world);
    let bits = entity.to_bits();
    world.set_tiles(bits, &[TileCell::of(cell(0, 0), Some(Tile::of(GRASS)))]).unwrap();
    let tileset = world.bevy_world().get::<Tilemap>(entity).unwrap().tileset.clone();
    for _ in 0..200 {
        if world.bevy_world().resource::<Assets<Image>>().get(&tileset).is_some() {
            break;
        }
        frame(&mut world);
    }
    let (whole, outlines) = world.tilemap_outlines(bits).unwrap();
    assert_eq!(in_pixels(&outlines[0]), [(0, 0), (32, 0), (32, 32), (0, 32)]);

    let shaped = |shape: serde_json::Value| {
        serde_json::json!({
            "size": [64, 64],
            "pixelsPerUnit": 32.0,
            "slices": [{ "id": id_text(GRASS), "name": "grass", "rect": [0, 0, 32, 32], "shape": shape }],
        })
        .to_string()
    };
    let wall = serde_json::json!({ "drawn": [[[25, 0], [32, 0], [32, 32], [25, 32]]] });
    world.use_sprite_sheet("sprites/tiles.png", Some(&shaped(wall))).unwrap();
    let (drawn, outlines) = world.tilemap_outlines(bits).unwrap();
    assert!(drawn > whole);
    assert_eq!(in_pixels(&outlines[0]), [(25, 0), (32, 0), (32, 32), (25, 32)]);

    // Each texel shows from the column `from` on.
    let clear_left_of = |world: &mut AbyssWorld, from: usize| {
        let bevy = world.bevy_world_mut();
        let mut images = bevy.resource_mut::<Assets<Image>>();
        let mut image = images.get_mut(&tileset).unwrap();
        let width = image.width() as usize;
        for (at, texel) in
            image.data.as_mut().unwrap().as_chunks_mut::<4>().0.iter_mut().enumerate()
        {
            texel[3] = if at % width < from { 0 } else { 255 };
        }
    };
    clear_left_of(&mut world, 24);
    frame(&mut world);
    let traced = serde_json::json!({ "traced": {} });
    world.use_sprite_sheet("sprites/tiles.png", Some(&shaped(traced))).unwrap();
    let (traced, outlines) = world.tilemap_outlines(bits).unwrap();
    assert!(traced > drawn);
    assert_eq!(in_pixels(&outlines[0]), [(24, 0), (32, 0), (32, 32), (24, 32)]);
    assert_eq!(world.tilemap_outline_version(bits).unwrap(), traced, "kept while nothing changes");

    clear_left_of(&mut world, 16);
    frame(&mut world);
    let (again, outlines) = world.tilemap_outlines(bits).unwrap();
    assert!(again > traced, "the image redrawn");
    assert_eq!(in_pixels(&outlines[0]), [(16, 0), (32, 0), (32, 32), (16, 32)]);
    let _ = std::fs::remove_dir_all(root);
}

/// A tile is its tile set's own size where its Tile Size says zero, as a sprite of one of its slices
/// would be drawn - the size most of them are over its Pixels Per Unit - and its Tile Size each way
/// that says one; a unit while the tile set is not known. The cell a point is over follows it.
#[test]
fn a_tile_is_its_tile_sets_own_size_unless_set() {
    let sheet = |ppu: f32, sizes: &[u32]| {
        let slices: Vec<_> = sizes
            .iter()
            .enumerate()
            .map(|(at, side)| {
                serde_json::json!({ "id": id_text(at as u64 + 1), "name": format!("s{at}"), "rect": [0, 0, side, side] })
            })
            .collect();
        Sheet::parse(
            &serde_json::json!({ "size": [64, 64], "pixelsPerUnit": ppu, "slices": slices })
                .to_string(),
        )
        .unwrap()
    };
    let castle = sheet(32.0, &[16, 16, 16, 32]);
    assert_eq!(
        cell_size(Vec2::ZERO, Some(&castle)),
        Vec2::splat(0.5),
        "sixteen pixels at thirty-two a unit"
    );
    assert_eq!(cell_size(Vec2::ZERO, Some(&sheet(32.0, &[32, 32]))), Vec2::ONE);
    assert_eq!(
        cell_size(Vec2::ZERO, Some(&sheet(32.0, &[32, 16]))),
        Vec2::splat(0.5),
        "the smaller of as many"
    );
    assert_eq!(
        cell_size(Vec2::new(2.0, 0.0), Some(&castle)),
        Vec2::new(2.0, 0.5),
        "each way it is set"
    );
    assert_eq!(cell_size(Vec2::ZERO, None), Vec2::ONE);
    assert_eq!(Tilemap::default().tile_size, Vec2::ZERO);

    let (mut world, root) = project("own-size");
    let entity = tilemap(&mut world);
    world.bevy_world_mut().get_mut::<Tilemap>(entity).unwrap().tile_size = Vec2::ZERO;
    let half = serde_json::json!({
        "size": [64, 64],
        "pixelsPerUnit": 64.0,
        "slices": [{ "id": id_text(GRASS), "name": "grass", "rect": [0, 0, 32, 32] }],
    })
    .to_string();
    world.use_sprite_sheet("sprites/tiles.png", Some(&half)).unwrap();
    assert_eq!(tile_size_of(world.bevy_world(), entity).unwrap(), Vec2::splat(0.5));
    assert_eq!(
        cell_at(world.bevy_world(), entity, bevy_math::Vec3::new(0.75, 0.25, 0.0)).unwrap(),
        cell(1, 0)
    );
    world.set_tiles(entity.to_bits(), &[TileCell::of(cell(1, 0), Some(Tile::of(GRASS)))]).unwrap();
    let (_, outlines) = world.tilemap_outlines(entity.to_bits()).unwrap();
    assert_eq!(outlines[0].points[0], Vec2::new(0.5, 0.0));
    let _ = std::fs::remove_dir_all(root);
}
