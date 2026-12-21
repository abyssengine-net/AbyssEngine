//! Terrains: their file written and read, their ground sampled and hit by rays, made another size
//! and a layer taken away; their levels of detail; their layers kept as a choice; and, with 3D,
//! their textures, layer arrays and patches.

use bevy_ecs::system::RunSystemOnce;

use super::data::{FULL, MAX_LAYERS, normalized};
use super::lod::{Bounds, Ground, PATCH, Patch, levels, select};
use super::*;

/// A number from `seed` that looks random, 0 to 1.
fn noise(seed: u32) -> f32 {
    let mut x = seed.wrapping_mul(0x9E37_79B9) ^ 0x85EB_CA6B;
    x ^= x >> 15;
    x = x.wrapping_mul(0x2C1B_3C6D);
    x ^= x >> 12;
    (x & 0xFFFF) as f32 / 65535.0
}

/// A terrain of `resolution` samples a side whose heights roll gently and whose first two layers
/// share it, the second more toward +X; `second_map` gives layer 6 a little too.
fn rolling(resolution: u32, second_map: bool) -> TerrainData {
    let side = resolution as usize;
    let mut heights = Vec::with_capacity(side * side);
    let mut weights = Vec::with_capacity(side * side);
    for j in 0..side {
        for i in 0..side {
            let (x, z) = (i as f32 / side as f32, j as f32 / side as f32);
            let height = 0.5
                + 0.25 * (x * 6.0).sin() * (z * 4.0).cos()
                + 0.01 * noise((j * side + i) as u32);
            heights.push((height.clamp(0.0, 1.0) * 65535.0) as u16);
            let mut each = [0.0; MAX_LAYERS];
            each[0] = 1.0 - x;
            each[1] = x;
            if second_map {
                each[5] = 0.1;
            }
            weights.push(normalized(each));
        }
    }
    TerrainData::new(resolution, heights, weights).unwrap()
}

// ---- Its file -----------------------------------------------------------------------------------

/// A terrain's file reads back as the terrain it was written of, a second map of weights only
/// where layers 5 to 8 have any; what is no terrain's file, of another version or cut short is
/// refused.
#[test]
fn a_terrain_file_reads_back_as_it_was_written() {
    for second_map in [false, true] {
        let terrain = rolling(129, second_map);
        let written = terrain.written();
        assert_eq!(&written[..8], data::MAGIC);
        assert_eq!(
            u32::from_le_bytes(written[16..20].try_into().unwrap()),
            1 + u32::from(second_map)
        );
        assert_eq!(TerrainData::read(&written).unwrap(), terrain);
    }

    let written = rolling(129, false).written();
    let refused = |bytes: &[u8]| {
        assert!(matches!(TerrainData::read(bytes), Err(AbyssError::InvalidTerrain(_))));
    };
    refused(b"not a terrain at all");
    let mut other_version = written.clone();
    other_version[8] = 2;
    refused(&other_version);
    let mut other_size = written.clone();
    other_size[12..16].copy_from_slice(&100u32.to_le_bytes());
    refused(&other_size);
    refused(&written[..written.len() - 10]);
}

/// Flat ground is at its lowest everywhere and all of it its first layer; a resolution a terrain
/// may not have is refused.
#[test]
fn flat_ground_is_its_first_layer_at_its_lowest() {
    let flat = TerrainData::flat(257).unwrap();
    assert_eq!(flat.cells(), 256);
    assert!(flat.heights().iter().all(|&height| height == 0));
    assert!(
        flat.weights()
            .iter()
            .all(|weights| weights[0] == FULL && weights[1..].iter().all(|&w| w == 0))
    );
    assert!(!flat.uses_second_map());
    assert!(matches!(TerrainData::flat(100), Err(AbyssError::InvalidTerrain(_))));
    assert!(matches!(
        TerrainData::new(129, vec![0; 3], vec![[0; MAX_LAYERS]; 3]),
        Err(AbyssError::InvalidTerrain(_))
    ));
}

// ---- Sampled ------------------------------------------------------------------------------------

/// A terrain whose samples are all at its lowest but sample `(i, j)`, at its full height.
fn one_raised(resolution: u32, i: usize, j: usize) -> TerrainData {
    let side = resolution as usize;
    let mut heights = vec![0; side * side];
    heights[j * side + i] = u16::MAX;
    TerrainData::new(resolution, heights, TerrainData::flat(resolution).unwrap().weights().to_vec())
        .unwrap()
}

/// The height between samples is on the cell's two triangles, parted by the diagonal from its
/// `(i, j)` corner to its `(i + 1, j + 1)` one: a raised `(i + 1, j)` corner lifts only the
/// triangle it is a corner of. Off the grid, the edge's nearest height.
#[test]
fn the_height_between_samples_is_on_the_cells_triangles() {
    let terrain = one_raised(129, 11, 10);
    // Toward the raised corner, on its triangle: half way along X at the cell's near edge.
    assert!((terrain.height_at(Vec2::new(10.5, 10.0)) - 0.5).abs() < 1e-5);
    // On the diagonal, the raised corner is no corner of either triangle's edge there.
    assert!(terrain.height_at(Vec2::new(10.5, 10.5)).abs() < 1e-5);
    // On the other triangle, untouched.
    assert!(terrain.height_at(Vec2::new(10.2, 10.8)).abs() < 1e-5);
    // On the sample itself, and off the grid's edge as the edge.
    assert!((terrain.height_at(Vec2::new(11.0, 10.0)) - 1.0).abs() < 1e-5);
    let edge = one_raised(129, 0, 5);
    assert!((edge.height_at(Vec2::new(-30.0, 5.0)) - 1.0).abs() < 1e-5);
}

/// Up leans away from rising ground, more the higher the terrain is for its width; flat ground's
/// up is straight up.
#[test]
fn up_leans_away_from_rising_ground() {
    let size = Vec3::new(128.0, 10.0, 128.0);
    let terrain = one_raised(129, 20, 20);
    // West of the raised sample the ground rises toward +X: up leans toward -X.
    let west = terrain.sample_normal(19, 20, size);
    assert!(west.x < -0.01 && west.y > 0.0 && west.z.abs() < 1e-6, "{west}");
    let steeper = terrain.sample_normal(19, 20, size * Vec3::new(1.0, 4.0, 1.0));
    assert!(steeper.x < west.x, "{steeper} against {west}");
    let flat = TerrainData::flat(129).unwrap();
    assert_eq!(flat.normal_at(Vec2::new(40.3, 2.7), size), Vec3::Y);
}

/// Weights are blended between samples and always add up to a whole.
#[test]
fn weights_blend_between_samples() {
    let terrain = rolling(129, false);
    let at = terrain.weights_at(Vec2::new(64.5, 10.0));
    assert!((at.iter().sum::<f32>() - 1.0).abs() < 0.01);
    assert!((at[1] - 0.5).abs() < 0.02, "{at:?}");
    assert_eq!(normalized([0.0; MAX_LAYERS])[0], FULL);
    let parts = normalized([1.0, 1.0, 1.0, 0.0, 0.0, 0.0, 0.0, 0.0]);
    assert_eq!(parts.iter().map(|&w| u32::from(w)).sum::<u32>(), u32::from(FULL));
}

/// Made another size, the ground keeps its shape: its corners, and its heights where a new sample
/// falls on an old one.
#[test]
fn another_resolution_keeps_the_grounds_shape() {
    let terrain = rolling(257, false);
    let smaller = terrain.resampled(129).unwrap();
    assert_eq!(smaller.resolution(), 129);
    for (i, j) in [(0, 0), (128, 0), (0, 128), (128, 128), (64, 32)] {
        assert_eq!(smaller.height(i, j), terrain.height(i * 2, j * 2), "at {i}, {j}");
    }
    let larger = terrain.resampled(513).unwrap();
    assert_eq!(larger.height(512, 512), terrain.height(256, 256));
    assert!(matches!(terrain.resampled(300), Err(AbyssError::InvalidTerrain(_))));
}

/// A layer taken away gives its weight to the layers left in proportion, and those after it move a
/// place earlier; where only it had weight, the first layer takes it all.
#[test]
fn a_layer_taken_away_gives_its_weight_to_the_rest() {
    let side = 129 * 129;
    let mut weights = vec![[0; MAX_LAYERS]; side];
    weights[0] = normalized([0.5, 0.25, 0.25, 0.0, 0.0, 0.0, 0.0, 0.0]);
    weights[1] = normalized([0.0, 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0]);
    let terrain = TerrainData::new(129, vec![0; side], weights).unwrap();
    let without = terrain.without_layer(1);
    assert_eq!(without.weights()[0][0], 170);
    assert_eq!(without.weights()[0][1], 85);
    assert_eq!(without.weights()[1][0], FULL);
}

/// A ray meets the ground where its height is: straight down onto it, slanting across, from below
/// the ground not at all, and past it not at all.
#[test]
fn a_ray_meets_the_ground_where_it_is() {
    let size = Vec3::new(256.0, 50.0, 256.0);
    let terrain = rolling(129, false);
    let cells = |x: f32, z: f32| Vec2::new((x / size.x + 0.5) * 128.0, (z / size.z + 0.5) * 128.0);

    let down = terrain.ray_hit(Vec3::new(10.3, 100.0, -20.7), Vec3::NEG_Y, size).unwrap();
    let ground = terrain.height_at(cells(10.3, -20.7)) * size.y;
    assert!((100.0 - down - ground).abs() < 1e-3, "{down} against {ground}");

    let origin = Vec3::new(-150.0, 60.0, 5.0);
    let way = Vec3::new(1.0, -0.2, 0.1).normalize();
    let t = terrain.ray_hit(origin, way, size).expect("a slanting ray meets the rolling ground");
    let hit = origin + way * t;
    let under = terrain.height_at(cells(hit.x, hit.z)) * size.y;
    assert!((hit.y - under).abs() < 1e-2, "{hit} over {under}");

    assert!(terrain.ray_hit(Vec3::new(0.0, 100.0, 0.0), Vec3::Y, size).is_none());
    assert!(terrain.ray_hit(Vec3::new(500.0, 100.0, 0.0), Vec3::NEG_Y, size).is_none());
}

/// Heights written as a 16-bit picture or raw read back as they were; a file of another resolution
/// a terrain may have sets it, one of none is fitted to the terrain's; a picture not square, or raw
/// bytes that are no square, is refused.
#[cfg(feature = "editor")]
#[test]
fn heights_read_back_from_the_files_other_tools_make() {
    use super::data::{HeightsFormat, export_heights, import_heights};

    let terrain = rolling(129, false);
    let flat = TerrainData::flat(257).unwrap();
    for format in [HeightsFormat::Png, HeightsFormat::Raw] {
        let written = export_heights(&terrain, format).unwrap();
        let read = import_heights(&flat, &written, format).unwrap();
        assert_eq!(read.resolution(), 129, "{format:?}");
        assert_eq!(read.heights(), terrain.heights(), "{format:?}");
    }
    let raw: Vec<u8> =
        (0..100 * 100).flat_map(|n: u32| ((n % 300) as u16 * 200).to_le_bytes()).collect();
    assert_eq!(import_heights(&flat, &raw, HeightsFormat::Raw).unwrap().resolution(), 257);
    assert!(import_heights(&flat, &raw[..raw.len() - 2], HeightsFormat::Raw).is_err());
    let mut wide = Vec::new();
    image::DynamicImage::new_luma16(4, 2)
        .write_to(&mut std::io::Cursor::new(&mut wide), image::ImageFormat::Png)
        .unwrap();
    assert!(import_heights(&flat, &wide, HeightsFormat::Png).is_err());
}

// ---- Levels of detail ---------------------------------------------------------------------------

/// A terrain has levels down from one patch over it all to patches a sample a step.
#[test]
fn levels_halve_down_to_one_patch() {
    assert_eq!(levels(129), 4);
    assert_eq!(levels(513), 6);
    assert_eq!(levels(2049), 8);
    let bounds = Bounds::of(&TerrainData::flat(513).unwrap());
    assert_eq!(bounds.level_count(), 6);
}

/// A patch's tag reads back as the patch, and says which cells it covers.
#[test]
fn a_patch_tag_reads_back() {
    let patch = Patch { level: 3, x: 5, z: 1 };
    assert_eq!(Patch::of_tag(patch.tag()), patch);
    assert_eq!(patch.cells(), (5 * 128, 128, 128));
    let largest = Patch { level: 0, x: 127, z: 127 };
    assert_eq!(Patch::of_tag(largest.tag()), largest);
}

/// The bounds of a patch hold every height under it, at each level.
#[test]
fn bounds_hold_every_height_under_a_patch() {
    let terrain = rolling(257, false);
    let bounds = Bounds::of(&terrain);
    for level in 0..bounds.level_count() {
        let side = (256 / (PATCH << level)).max(1);
        for z in 0..side {
            for x in 0..side {
                let patch = Patch { level, x, z };
                let (low, high) = bounds.of_patch(patch);
                let (first_x, first_z, cells) = patch.cells();
                for j in first_z..=first_z + cells {
                    for i in first_x..=first_x + cells {
                        let height = terrain.height(i64::from(i), i64::from(j));
                        assert!((low..=high).contains(&height), "{patch:?} at {i}, {j}");
                    }
                }
            }
        }
    }
}

/// Which leaves each chosen patch covers.
fn leaves_of(patch: Patch) -> Vec<(u32, u32)> {
    let side = 1 << patch.level;
    (0..side)
        .flat_map(|dz| (0..side).map(move |dx| (patch.x * side + dx, patch.z * side + dz)))
        .collect()
}

/// The patches chosen around any places cover the terrain once, and a patch's neighbors are at
/// most a level coarser or finer, so no edge ever meets one more than a level apart; with no
/// places, the whole terrain is one patch at its coarsest.
#[test]
fn the_patches_chosen_cover_the_terrain_once_a_level_apart() {
    let terrain = rolling(513, false);
    let bounds = Bounds::of(&terrain);
    let ground = Ground { size: Vec3::new(1000.0, 60.0, 1000.0), cells: 512 };

    assert_eq!(select(ground, &bounds, &[]), vec![Patch { level: 5, x: 0, z: 0 }]);

    let places: [&[Vec3]; 4] = [
        &[Vec3::new(0.0, 40.0, 0.0)],
        &[Vec3::new(-480.0, 10.0, 470.0)],
        &[Vec3::new(100.0, 500.0, -300.0), Vec3::new(-400.0, 35.0, -400.0)],
        &[Vec3::new(2000.0, 40.0, 0.0)],
    ];
    for centers in places {
        let chosen = select(ground, &bounds, centers);
        let mut level_at = HashMap::new();
        for patch in &chosen {
            for leaf in leaves_of(*patch) {
                assert!(level_at.insert(leaf, patch.level).is_none(), "{leaf:?} covered twice");
            }
        }
        assert_eq!(level_at.len(), 32 * 32, "every leaf covered around {centers:?}");
        for (&(x, z), &level) in &level_at {
            for (nx, nz) in [(x + 1, z), (x, z + 1)] {
                if let Some(&next) = level_at.get(&(nx, nz)) {
                    assert!(level.abs_diff(next) <= 1, "{x}, {z} at {level} beside {next}");
                }
            }
        }
        if centers[0].x.abs() < 1000.0 {
            assert!(chosen.iter().any(|patch| patch.level == 0), "fine near {centers:?}");
        }
    }
}

/// The ranges double with the levels, the coarsest without end.
#[test]
fn each_level_is_drawn_twice_as_far_as_the_last() {
    let ground = Ground { size: Vec3::new(512.0, 10.0, 512.0), cells: 512 };
    let ranges = ground.ranges(6);
    assert_eq!(ranges[0], lod::RANGE * 16.0);
    assert_eq!(ranges[1], ranges[0] * 2.0);
    assert_eq!(ranges[5], f32::MAX);
}

// ---- Its world ----------------------------------------------------------------------------------

/// A world that keeps terrains and draws none.
fn headless() -> crate::AbyssWorld {
    crate::AbyssWorld::with(&crate::WorldSetup::assets(None)).expect("assets need no GPU")
}

/// One frame of `world`.
fn step(world: &mut crate::AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// A terrain naming no file is read as flat ground after a tick; one naming a file the world holds
/// is read as it; heights, which way is up and which layer is most there are read in the world,
/// where it is placed, stretched and turned.
#[test]
fn a_terrain_is_read_where_it_is_placed() {
    let mut world = headless();
    let file = [7, 9];
    let terrain = rolling(129, false);
    hold(world.bevy_world_mut(), file, &terrain.written()).unwrap();
    let place =
        Transform::from_xyz(100.0, -5.0, 30.0).with_rotation(bevy_math::Quat::from_rotation_y(0.3));
    let size = Vec3::new(256.0, 40.0, 128.0);
    let entity = world
        .bevy_world_mut()
        .spawn((
            Terrain { size, data: file, ..Terrain::default() },
            place,
            GlobalTransform::from(place),
        ))
        .id();
    let flat = world
        .bevy_world_mut()
        .spawn((Terrain::default(), Transform::default(), GlobalTransform::default()))
        .id();
    step(&mut world);

    let bevy = world.bevy_world_mut();
    assert_eq!(height_at(bevy, flat, Vec3::new(3.0, 50.0, -7.0)).unwrap(), 0.0);
    assert_eq!(normal_at(bevy, flat, Vec3::ZERO).unwrap(), Vec3::Y);

    let local = Vec3::new(20.0, 0.0, -10.0);
    let point = place.transform_point(local);
    let cells = Vec2::new((local.x / size.x + 0.5) * 128.0, (local.z / size.z + 0.5) * 128.0);
    let expected =
        place.transform_point(Vec3::new(local.x, terrain.height_at(cells) * size.y, local.z)).y;
    assert!((height_at(bevy, entity, point).unwrap() - expected).abs() < 1e-3);
    // Near the -X edge the first layer is most there, near the +X edge the second.
    assert_eq!(
        layer_at(bevy, entity, place.transform_point(Vec3::new(-120.0, 0.0, 0.0))).unwrap(),
        0
    );
    assert_eq!(
        layer_at(bevy, entity, place.transform_point(Vec3::new(120.0, 0.0, 0.0))).unwrap(),
        1
    );

    let unread = bevy
        .spawn((
            Terrain { data: [1, 2], ..Terrain::default() },
            Transform::default(),
            GlobalTransform::default(),
        ))
        .id();
    assert!(matches!(height_at(bevy, unread, Vec3::ZERO), Err(AbyssError::InvalidTerrain(_))));
    let no_terrain = bevy.spawn(Transform::default()).id();
    assert!(matches!(
        height_at(bevy, no_terrain, Vec3::ZERO),
        Err(AbyssError::ComponentNotPresent { .. })
    ));
}

/// A game's Rust reads the ground as C# does.
#[test]
fn a_games_rust_reads_the_ground() {
    let mut world = headless();
    hold(world.bevy_world_mut(), [3, 4], &one_raised(129, 64, 64).written()).unwrap();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Terrain { size: Vec3::new(128.0, 10.0, 128.0), data: [3, 4], ..Terrain::default() },
            Transform::default(),
            GlobalTransform::default(),
        ))
        .id();
    let read = world
        .bevy_world_mut()
        .run_system_once(move |terrains: GameTerrains| {
            (
                terrains.height_at(entity, Vec3::new(0.0, 99.0, 0.0)),
                terrains.layer_at(entity, Vec3::ZERO),
            )
        })
        .unwrap();
    assert_eq!(read, (Some(10.0), Some(0)));
}

/// A click on the ground picks the terrain, where it is hit; one past its edge does not.
#[test]
fn a_click_on_the_ground_picks_the_terrain() {
    let mut world = headless();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Terrain { size: Vec3::new(64.0, 10.0, 64.0), ..Terrain::default() },
            Transform::from_xyz(0.0, 2.0, 0.0),
            GlobalTransform::from_xyz(0.0, 2.0, 0.0),
        ))
        .id();
    step(&mut world);
    let bevy = world.bevy_world_mut();
    let hits = crate::pick::cast_ray(bevy, Vec3::new(5.0, 20.0, 5.0), Vec3::NEG_Y);
    let hit = hits.iter().find(|hit| hit.entity == entity.to_bits()).expect("the ground is hit");
    assert!((hit.distance - 18.0).abs() < 1e-3);
    assert!((Vec3::from(hit.point) - Vec3::new(5.0, 2.0, 5.0)).length() < 1e-3);
    assert!(crate::pick::cast_ray(bevy, Vec3::new(50.0, 20.0, 5.0), Vec3::NEG_Y).is_empty());
}

/// The layers a scene keeps read back as they were, images and numbers, and a new Terrain's as the
/// same layers; none is `null`; more than the most a terrain blends, or numbers that are not, are
/// refused; numbers out of range are kept to it.
#[test]
fn a_terrains_layers_are_kept_as_a_choice() {
    let mut world = headless();
    let entity = world.bevy_world_mut().spawn(Terrain::default()).id();
    let (component, ..) = world.component_lookup("Terrain").unwrap();
    let read = |world: &crate::AbyssWorld| {
        world
            .read_choices(entity.to_bits(), component)
            .unwrap()
            .into_iter()
            .find(|(path, _)| path == LAYERS_CHOICE)
            .map(|(_, json)| json)
            .unwrap()
    };

    let written = serde_json::json!([
        {"color": null, "normal": null, "mask": null, "tint": [0.1, 0.2, 0.3, 1.0], "tileSize": [4.0, 8.0], "metallic": 0.25, "roughness": 0.5},
        {"color": {"shape": "Circle"}, "metallic": 3.0},
    ])
    .to_string();
    world.write_choice(entity.to_bits(), component, LAYERS_CHOICE, &written).unwrap();
    let layers = world.bevy_world().get::<Terrain>(entity).unwrap().layers.clone();
    assert_eq!(layers.len(), 2);
    assert_eq!(layers[0].tile_size, Vec2::new(4.0, 8.0));
    assert_eq!(layers[0].metallic, 0.25);
    assert_ne!(layers[1].color_map, Handle::default());
    assert_eq!(layers[1].metallic, 1.0);
    assert_eq!(layers[1].roughness, TerrainLayer::default().roughness);

    let again = read(&world);
    world.write_choice(entity.to_bits(), component, LAYERS_CHOICE, &again).unwrap();
    assert_eq!(read(&world), again);

    // A new Terrain's layers, read back from what a scene keeps of them, are the same: its tint
    // sRGB, the one read back linear.
    let made = world.bevy_world_mut().spawn(Terrain::default()).id();
    let read_back =
        world.bevy_world_mut().spawn(Terrain { layers: Vec::new(), ..Terrain::default() }).id();
    let kept = world
        .read_choices(made.to_bits(), component)
        .unwrap()
        .into_iter()
        .find(|(path, _)| path == LAYERS_CHOICE)
        .unwrap()
        .1;
    world.write_choice(read_back.to_bits(), component, LAYERS_CHOICE, &kept).unwrap();
    assert!(matches!(
        world.bevy_world().get::<Terrain>(read_back).unwrap().layers[0].tint,
        Color::LinearRgba(_)
    ));
    assert!(same_layers(world.bevy_world(), made, read_back));
    assert!(!same_layers(world.bevy_world(), made, entity));

    world.write_choice(entity.to_bits(), component, LAYERS_CHOICE, "null").unwrap();
    assert!(world.bevy_world().get::<Terrain>(entity).unwrap().layers.is_empty());
    assert_eq!(read(&world), "null");

    let nine = serde_json::Value::Array(vec![serde_json::json!({}); 9]).to_string();
    for refused in [nine.as_str(), "{}", "[{\"tint\": [1, 2]}]", "[{\"roughness\": \"rough\"}]"] {
        assert!(
            matches!(
                world.write_choice(entity.to_bits(), component, LAYERS_CHOICE, refused),
                Err(AbyssError::InvalidChoice(_))
            ),
            "{refused}"
        );
    }
}

/// The editor hands the world what it wrote, which a terrain naming the file is then read as,
/// newer each time; bytes that are no terrain's file, or no file, are refused.
#[test]
fn the_editor_hands_the_world_what_it_wrote() {
    let mut world = headless();
    let bevy = world.bevy_world_mut();
    hold(bevy, [5, 5], &TerrainData::flat(129).unwrap().written()).unwrap();
    let first = bevy.resource::<TerrainFiles>().peek([5, 5]).unwrap().version;
    hold(bevy, [5, 5], &rolling(129, false).written()).unwrap();
    let held = bevy.resource::<TerrainFiles>().peek([5, 5]).unwrap().clone();
    assert!(held.version > first);
    assert_eq!(*held.data, rolling(129, false));
    assert!(matches!(hold(bevy, [5, 5], b"nope"), Err(AbyssError::InvalidTerrain(_))));
    assert!(matches!(hold(bevy, [0, 0], &held.data.written()), Err(AbyssError::InvalidTerrain(_))));
    forget(bevy, [5, 5]);
    assert!(bevy.resource::<TerrainFiles>().peek([5, 5]).is_none());
}

#[cfg(feature = "3d")]
mod drawn {
    use bevy_asset::{AssetApp, Assets};
    use bevy_camera::primitives::Aabb;
    use bevy_camera::visibility::{RenderLayers, Visibility};
    use bevy_camera::{Camera, Camera3d};
    use bevy_image::Image;
    use bevy_math::Vec4;
    use bevy_mesh::{Mesh, MeshTag};
    use bevy_render::render_resource::TextureFormat;

    use super::super::draw::*;
    use super::*;

    /// The shaders slide and lay out a patch as the engine chooses them.
    #[test]
    fn the_shaders_know_the_patch_and_slide_the_engine_uses() {
        assert!(TERRAIN_SOURCE.contains(&format!("const PATCH: f32 = {:?};", PATCH as f32)));
        assert!(TERRAIN_SOURCE.contains(&format!("const MORPH: f32 = {:?};", lod::MORPH)));
        // As many centers and levels as the uniform holds.
        assert!(TERRAIN_SOURCE.contains(&format!("centers: array<vec4<f32>, {}>", lod::CENTERS)));
        assert!(
            TERRAIN_SOURCE.contains(&format!("ranges: array<vec4<f32>, {}>", lod::MAX_LEVELS / 4))
        );
        assert!(TERRAIN_SOURCE.contains(&format!("layers: array<vec4<f32>, {MAX_LAYERS}>")));
    }

    /// The terrain shaders compose for every way Bevy specializes them, and are WGSL naga takes,
    /// given what they read of Bevy's in place of Bevy's own.
    #[test]
    fn the_terrain_shaders_are_valid() {
        use crate::shading::composed::{composed, module, valid};

        let stand_ins = stand_ins();
        let mut modules: Vec<(wesl::syntax::ModulePath, &str)> = stand_ins
            .iter()
            .map(|(package, path, source)| (module(package, path), *source))
            .collect();
        modules.push((module("abyss_core", &["terrain"]), TERRAIN_SOURCE));
        modules.push((module("abyss_core", &["terrain_vertex"]), VERTEX_SOURCE));
        modules.push((module("abyss_core", &["terrain_prepass"]), PREPASS_SOURCE));
        modules.push((module("abyss_core", &["terrain_fragment"]), FRAGMENT_SOURCE));
        let constants = "const MATERIAL_BIND_GROUP = 3u;\n";
        let maps: &[&[&str]] = &[
            &[],
            &[
                "TERRAIN_COLOR_MAPS",
                "TERRAIN_NORMAL_MAPS",
                "TERRAIN_MASK_MAPS",
                "TERRAIN_SECOND_WEIGHTS",
            ],
        ];
        for flags in maps {
            let with = |more: &[&'static str]| -> Vec<&str> {
                flags
                    .iter()
                    .copied()
                    .chain(more.iter().copied())
                    .chain(["VERTEX_OUTPUT_INSTANCE_INDEX"])
                    .collect()
            };
            let vertex = composed(
                &module("abyss_core", &["terrain_vertex"]),
                &modules,
                &with(&[]),
                constants,
            );
            assert_eq!(valid(&vertex, "the vertex stage"), ["vertex"]);
            let fragment = composed(
                &module("abyss_core", &["terrain_fragment"]),
                &modules,
                &with(&[]),
                constants,
            );
            assert_eq!(valid(&fragment, "the fragment stage"), ["fragment"]);
            let ssao = composed(
                &module("abyss_core", &["terrain_fragment"]),
                &modules,
                &with(&["SCREEN_SPACE_AMBIENT_OCCLUSION"]),
                constants,
            );
            valid(&ssao, "the fragment stage with ambient occlusion");
            for prepass in [
                &["PREPASS_PIPELINE"][..],
                &[
                    "PREPASS_PIPELINE",
                    "PREPASS_FRAGMENT",
                    "NORMAL_PREPASS",
                    "NORMAL_PREPASS_OR_DEFERRED_PREPASS",
                    "MOTION_VECTOR_PREPASS",
                ],
                &["PREPASS_PIPELINE", "PREPASS_FRAGMENT", "UNCLIPPED_DEPTH_ORTHO_EMULATION"],
            ] {
                let shader = composed(
                    &module("abyss_core", &["terrain_prepass"]),
                    &modules,
                    &with(prepass),
                    constants,
                );
                valid(&shader, &format!("the prepass {prepass:?}"));
            }
            let deferred = with(&[
                "PREPASS_PIPELINE",
                "PREPASS_FRAGMENT",
                "DEFERRED_PREPASS",
                "NORMAL_PREPASS_OR_DEFERRED_PREPASS",
            ]);
            valid(
                &composed(
                    &module("abyss_core", &["terrain_prepass"]),
                    &modules,
                    &deferred,
                    constants,
                ),
                "the deferred vertex stage",
            );
            assert_eq!(
                valid(
                    &composed(
                        &module("abyss_core", &["terrain_fragment"]),
                        &modules,
                        &deferred,
                        constants
                    ),
                    "the deferred fragment stage"
                ),
                ["fragment"]
            );
        }
    }

    /// What the terrain shaders read of Bevy's, with the names and types Bevy's have (bevy_pbr
    /// 0.20.1, `src/render/` and `src/prepass/`), by package, path and source.
    fn stand_ins() -> Vec<(&'static str, &'static [&'static str], &'static str)> {
        vec![
            ("bevy_render", &["maths"], "fn mat2x4_f32_to_mat3x3_unpack(a: mat2x4<f32>, b: f32) -> mat3x3<f32> {
                return mat3x3<f32>(a[0].xyz, vec3<f32>(a[0].w, a[1].xy), vec3<f32>(a[1].zw, b));
            }"),
            ("bevy_pbr", &["render", "mesh_types"], "struct Mesh {
                world_from_local: mat3x4<f32>,
                previous_world_from_local: mat3x4<f32>,
                local_from_world_transpose_a: mat2x4<f32>,
                local_from_world_transpose_b: f32,
                flags: u32,
                tag: u32,
            }"),
            ("bevy_pbr", &["render", "mesh_bindings"], "import bevy_pbr::render::mesh_types::Mesh;
                @group(2) @binding(0) var<storage> mesh: array<Mesh>;"),
            ("bevy_pbr", &["render", "mesh_functions"], "import bevy_pbr::render::mesh_bindings::mesh;
                fn square(m: mat3x4<f32>) -> mat4x4<f32> {
                    return transpose(mat4x4<f32>(m[0], m[1], m[2], vec4<f32>(0.0, 0.0, 0.0, 1.0)));
                }
                fn get_world_from_local(instance_index: u32) -> mat4x4<f32> { return square(mesh[instance_index].world_from_local); }
                fn get_previous_world_from_local(instance_index: u32) -> mat4x4<f32> { return square(mesh[instance_index].previous_world_from_local); }
                fn get_tag(instance_index: u32) -> u32 { return mesh[instance_index].tag; }
                fn mesh_position_local_to_world(world_from_local: mat4x4<f32>, vertex_position: vec4<f32>) -> vec4<f32> { return world_from_local * vertex_position; }
                fn mesh_normal_local_to_world(vertex_normal: vec3<f32>, instance_index: u32) -> vec3<f32> { return normalize(vertex_normal); }
                fn get_visibility_range_dither_level(instance_index: u32, world_position: vec4<f32>) -> i32 { return 0; }"),
            ("bevy_pbr", &["render", "view_transformations"], "fn position_world_to_clip(world_pos: vec3<f32>) -> vec4<f32> { return vec4<f32>(world_pos, 1.0); }"),
            ("bevy_pbr", &["render", "forward_io"], "struct VertexOutput {
                @builtin(position) position: vec4<f32>,
                @location(0) world_position: vec4<f32>,
                @location(1) world_normal: vec3<f32>,
                @if(VERTEX_OUTPUT_INSTANCE_INDEX)
                @location(6) @interpolate(flat) instance_index: u32,
                @if(VISIBILITY_RANGE_DITHER)
                @location(7) @interpolate(flat) visibility_range_dither: i32,
            }
            struct FragmentOutput { @location(0) color: vec4<f32>, }"),
            ("bevy_pbr", &["prepass", "io"], "struct VertexOutput {
                @builtin(position) position: vec4<f32>,
                @if(NORMAL_PREPASS_OR_DEFERRED_PREPASS)
                @location(2) world_normal: vec3<f32>,
                @location(4) world_position: vec4<f32>,
                @if(MOTION_VECTOR_PREPASS)
                @location(5) previous_world_position: vec4<f32>,
                @if(UNCLIPPED_DEPTH_ORTHO_EMULATION)
                @location(6) unclipped_depth: f32,
                @if(VERTEX_OUTPUT_INSTANCE_INDEX)
                @location(7) @interpolate(flat) instance_index: u32,
                @if(VISIBILITY_RANGE_DITHER)
                @location(9) @interpolate(flat) visibility_range_dither: i32,
            }
            struct FragmentOutput {
                @if(NORMAL_PREPASS)
                @location(0) normal: vec4<f32>,
                @if(MOTION_VECTOR_PREPASS)
                @location(1) motion_vector: vec2<f32>,
                @if(DEFERRED_PREPASS)
                @location(2) deferred: vec4<u32>,
                @if(DEFERRED_PREPASS)
                @location(3) deferred_lighting_pass_id: u32,
                @if(UNCLIPPED_DEPTH_ORTHO_EMULATION)
                @builtin(frag_depth) frag_depth: f32,
            }"),
            ("bevy_pbr", &["render", "pbr_types"], "struct StandardMaterial {
                base_color: vec4<f32>,
                perceptual_roughness: f32,
                metallic: f32,
                flags: u32,
                deferred_lighting_pass_id: u32,
            }
            struct PbrInput {
                material: StandardMaterial,
                diffuse_occlusion: vec3<f32>,
                specular_occlusion: f32,
                frag_coord: vec4<f32>,
                world_position: vec4<f32>,
                world_normal: vec3<f32>,
                N: vec3<f32>,
                V: vec3<f32>,
                flags: u32,
            }"),
            ("bevy_pbr", &["render", "pbr_fragment"], "import bevy_pbr::render::pbr_types::PbrInput;
                @if(PREPASS_PIPELINE)
                import bevy_pbr::prepass::io::VertexOutput;
                @else
                import bevy_pbr::render::forward_io::VertexOutput;
                fn pbr_input_from_vertex_output(in: VertexOutput, is_front: bool, double_sided: bool) -> PbrInput {
                    var pbr_input: PbrInput;
                    pbr_input.world_position = in.world_position;
                    pbr_input.world_normal = in.world_normal;
                    pbr_input.N = in.world_normal;
                    pbr_input.V = vec3<f32>(0.0, 1.0, 0.0);
                    return pbr_input;
                }"),
            ("bevy_pbr", &["render", "pbr_functions"], "import bevy_pbr::render::pbr_types::PbrInput;
                fn apply_pbr_lighting(in: PbrInput) -> vec4<f32> { return in.material.base_color; }
                fn main_pass_post_lighting_processing(pbr_input: PbrInput, input_color: vec4<f32>) -> vec4<f32> { return input_color; }"),
            ("bevy_pbr", &["render", "pbr_lighting"], "fn perceptualRoughnessToRoughness(perceptualRoughness: f32) -> f32 { return perceptualRoughness * perceptualRoughness; }"),
            ("bevy_pbr", &["render", "pbr_prepass_functions"], "fn calculate_motion_vector(world_position: vec4<f32>, previous_world_position: vec4<f32>) -> vec2<f32> { return (world_position - previous_world_position).xy; }"),
            ("bevy_pbr", &["render", "mesh_view_bindings"], "struct View { viewport: vec4<f32>, }
                @group(0) @binding(0) var<uniform> view: View;
                @group(0) @binding(1) var screen_space_ambient_occlusion_texture: texture_2d<f32>;"),
            ("bevy_pbr", &["ssao", "utils"], "fn ssao_multibounce(visibility: f32, base_color: vec3<f32>) -> vec3<f32> { return vec3<f32>(visibility) * base_color; }"),
            ("bevy_pbr", &["decal", "clustered"], "import bevy_pbr::render::pbr_types::PbrInput;
                fn apply_decals(pbr_input: ptr<function, PbrInput>) {}"),
            ("bevy_pbr", &["deferred", "functions"], "import bevy_pbr::render::pbr_types::PbrInput;
                import bevy_pbr::prepass::io::{VertexOutput, FragmentOutput};
                fn deferred_output(in: VertexOutput, pbr_input: PbrInput) -> FragmentOutput {
                    var out: FragmentOutput;
                    out.deferred = vec4<u32>(pack4x8unorm(pbr_input.material.base_color));
                    out.deferred_lighting_pass_id = pbr_input.material.deferred_lighting_pass_id;
                    return out;
                }"),
        ]
    }

    /// Half floats round to the nearest, ties to even; numbers too small are a fraction of the
    /// smallest step, and too large infinite.
    #[test]
    fn half_floats_round_to_the_nearest() {
        assert_eq!(half_bits(0.0), 0);
        assert_eq!(half_bits(1.0), 0x3C00);
        assert_eq!(half_bits(0.5), 0x3800);
        assert_eq!(half_bits(-2.0), 0xC000);
        assert_eq!(half_bits(65504.0), 0x7BFF);
        assert_eq!(half_bits(65520.0), 0x7C00);
        assert_eq!(half_bits(1.0 / 3.0), 0x3555);
        assert_eq!(half_bits(2f32.powi(-24)), 0x0001);
        assert_eq!(half_bits(2f32.powi(-14)), 0x0400);
        assert_eq!(half_bits(1.0 + 2f32.powi(-11)), 0x3C00, "a tie to even");
        assert_eq!(half_bits(f32::NAN) & 0x7C00, 0x7C00);
    }

    /// Mipmaps average two by two down to a texel, an odd side's last counted twice.
    #[test]
    fn mipmaps_average_down_to_a_texel() {
        let top = vec![0.0, 4.0, 8.0, 2.0, 2.0, 2.0];
        let all = with_mips(top, 3, 2, 1, 2);
        assert_eq!(all.len(), 6 + 1);
        assert_eq!(all[6], (0.0 + 4.0 + 2.0 + 2.0) / 4.0);
    }

    /// The heights are whole numbers a sample, the slopes rise as the ground does, and the weights
    /// are each map's four layers, all with mipmaps but the heights.
    #[test]
    fn a_terrains_ground_is_made_into_textures() {
        let terrain = one_raised(129, 10, 10);
        let heights = heights_image(&terrain);
        assert_eq!(heights.texture_descriptor.format, TextureFormat::R16Uint);
        assert_eq!(heights.texture_descriptor.mip_level_count, 1);
        let at = (10 * 129 + 10) * 2;
        assert_eq!(heights.data.as_ref().unwrap()[at..at + 2], [0xFF, 0xFF]);

        let slopes = slopes_image(&terrain);
        assert_eq!(slopes.texture_descriptor.format, TextureFormat::Rg16Float);
        assert_eq!(slopes.texture_descriptor.mip_level_count, 8);
        let texel = |i: usize, j: usize| {
            let bytes = &slopes.data.as_ref().unwrap()[(j * 129 + i) * 4..][..4];
            (u16::from_le_bytes([bytes[0], bytes[1]]), u16::from_le_bytes([bytes[2], bytes[3]]))
        };
        // Rising half its full height a sample toward +X west of the raised sample, falling east.
        assert_eq!(texel(9, 10), (half_bits(0.5), 0));
        assert_eq!(texel(11, 10), (half_bits(-0.5), 0));

        let rolled = rolling(129, true);
        let weights = weights_image(&rolled, 1);
        assert_eq!(weights.texture_descriptor.format, TextureFormat::Rgba8Unorm);
        assert_eq!(weights.data.as_ref().unwrap()[..4], rolled.weights()[0][4..], "layers 5 to 8");
        assert_ne!(rolled.weights()[0][5], 0);
    }

    /// An image `side` texels a side in `format`, of `levels` mipmaps, each byte `fill`.
    fn image(side: u32, format: TextureFormat, levels: u32, fill: u8) -> Image {
        let mut bytes = 0;
        for level in 0..levels {
            let texels = (side >> level).max(1);
            bytes += (texels * texels) as usize * 4;
        }
        let mut image = Image::new_uninit(
            bevy_render::render_resource::Extent3d {
                width: side,
                height: side,
                depth_or_array_layers: 1,
            },
            bevy_render::render_resource::TextureDimension::D2,
            format,
            bevy_asset::RenderAssetUsages::default(),
        );
        image.data = Some(vec![fill; bytes]);
        image.texture_descriptor.mip_level_count = levels;
        image
    }

    /// Maps held alike are laid one after another as they are; held otherwise, decoded, stretched
    /// to the largest and given mipmaps again; a layer without one is empty, and an array is never
    /// one layer nor a multiple of six of a square, which WebGL2 would not bind as an array.
    #[test]
    fn a_layers_maps_are_made_one_array() {
        assert_eq!(padded(1, 8, 8), 2);
        assert_eq!(padded(6, 8, 8), 7);
        assert_eq!(padded(6, 8, 16), 6);
        assert_eq!(padded(5, 8, 8), 5);

        let first = image(4, TextureFormat::Rgba8UnormSrgb, 3, 10);
        let second = image(4, TextureFormat::Rgba8UnormSrgb, 3, 20);
        assert!(layer_array(&[None, None], true).is_none());
        let alike = layer_array(&[Some(&first), None, Some(&second)], true).unwrap();
        assert!(!alike.decoded);
        assert_eq!(alike.present, 0b101);
        let each = first.data.as_ref().unwrap().len();
        let data = alike.image.data.as_ref().unwrap();
        assert_eq!(alike.image.texture_descriptor.size.depth_or_array_layers, 3);
        assert_eq!(data.len(), each * 3);
        assert!(data[..each].iter().all(|&byte| byte == 10));
        assert!(data[each..each * 2].iter().all(|&byte| byte == 0));
        assert!(data[each * 2..].iter().all(|&byte| byte == 20));

        let larger = image(8, TextureFormat::Rgba8Unorm, 1, 255);
        let unlike = layer_array(&[Some(&first), Some(&larger)], true).unwrap();
        assert!(unlike.decoded);
        assert_eq!(unlike.image.texture_descriptor.format, TextureFormat::Rgba8UnormSrgb);
        assert_eq!(unlike.image.texture_descriptor.size.width, 8);
        assert_eq!(unlike.image.texture_descriptor.mip_level_count, 4);
        // The first stretched, opaque; the second turned from linear to sRGB, white still white.
        let texels = unlike.image.data.as_ref().unwrap();
        assert_eq!(texels[..4], [10, 10, 10, 255]);
        let second_layer = texels.len() / 2;
        assert_eq!(texels[second_layer..second_layer + 4], [255, 255, 255, 255]);
    }

    /// The grid faces up, each square parted by the diagonal the ground's cells are.
    #[test]
    fn the_grid_faces_up_and_parts_its_squares_as_the_ground_does() {
        let mesh = grid();
        let Some(bevy_mesh::VertexAttributeValues::Float32x3(points)) =
            mesh.attribute(Mesh::ATTRIBUTE_POSITION)
        else {
            panic!("the grid has points");
        };
        assert_eq!(points.len(), ((PATCH + 1) * (PATCH + 1)) as usize);
        let indices: Vec<usize> = mesh.indices().unwrap().iter().collect();
        assert_eq!(indices.len(), (PATCH * PATCH * 6) as usize);
        for triangle in indices.chunks(3) {
            let [a, b, c] = [0, 1, 2].map(|corner| Vec3::from(points[triangle[corner]]));
            assert!((b - a).cross(c - a).y > 0.0, "{a} {b} {c} faces down");
        }
        let first: Vec<Vec3> =
            indices[..3].iter().map(|&index| Vec3::from(points[index])).collect();
        assert_eq!(first, [Vec3::ZERO, Vec3::new(1.0, 0.0, 1.0), Vec3::X]);
    }

    /// A terrain's numbers as its shaders read them: its size and cells, its layers' tiles,
    /// numbers and tints, the places it is drawn finely around, and its ranges.
    #[test]
    fn a_terrain_is_said_to_its_shaders() {
        let terrain = Terrain {
            size: Vec3::new(100.0, 20.0, 50.0),
            data: [0; 2],
            layers: vec![
                TerrainLayer {
                    tile_size: Vec2::new(2.0, 4.0),
                    metallic: 0.5,
                    ..TerrainLayer::default()
                },
                TerrainLayer { tile_size: Vec2::ZERO, ..TerrainLayer::default() },
            ],
        };
        let ground = Ground { size: terrain.size, cells: 128 };
        let uniform = uniform_of(&terrain, ground, 4, &[Vec3::ONE, Vec3::X], [1, 2, 0]);
        assert_eq!(uniform.size, Vec4::new(100.0, 20.0, 50.0, 128.0));
        assert_eq!(uniform.counts, bevy_math::UVec4::new(2, 2, 4, 0));
        assert_eq!(uniform.maps, bevy_math::UVec4::new(1, 2, 0, 0));
        assert_eq!(uniform.layers[0], Vec4::new(0.5, 0.25, 0.5, 0.85));
        assert!(uniform.layers[1].x.is_finite() && uniform.layers[1].x > 0.0);
        assert_eq!(uniform.centers[1], Vec4::new(1.0, 0.0, 0.0, 0.0));
        assert_eq!(uniform.ranges[0].y, ground.ranges(4)[1]);
    }

    /// A world that keeps terrains and draws them with none of the renderer: the assets drawing
    /// makes.
    fn drawing_world() -> crate::AbyssWorld {
        let mut world = headless();
        let app = world.app_mut().unwrap();
        if !app.world().contains_resource::<Assets<Mesh>>() {
            app.init_asset::<Mesh>();
        }
        app.init_asset::<TerrainMaterial>();
        if !app.is_plugin_added::<bevy_camera::visibility::VisibilityPlugin>() {
            app.add_plugins(bevy_camera::visibility::VisibilityPlugin);
        }
        drawing(app);
        world
    }

    /// Each patch drawn: its tag, its box, where it is, and whether it is seen.
    fn patches(
        world: &mut crate::AbyssWorld,
        terrain: Entity,
    ) -> Vec<(Patch, Aabb, GlobalTransform, Visibility)> {
        let bevy = world.bevy_world_mut();
        let mut found: Vec<_> = bevy
            .query::<(&TerrainPatch, &MeshTag, &Aabb, &GlobalTransform, &Visibility)>()
            .iter(bevy)
            .filter(|(patch, ..)| patch.terrain == terrain)
            .map(|(_, tag, bounds, global, visibility)| {
                (Patch::of_tag(tag.value), *bounds, *global, *visibility)
            })
            .collect();
        found.sort_by_key(|(patch, ..)| *patch);
        found
    }

    /// A terrain is drawn as the patches chosen around the camera, each where the terrain is, boxed
    /// around its ground, in its render layers; hidden as it is, made finer as the camera nears,
    /// and taken away with it.
    #[test]
    fn a_terrain_is_drawn_as_patches_around_the_camera() {
        let mut world = drawing_world();
        hold(world.bevy_world_mut(), [1, 1], &rolling(513, false).written()).unwrap();
        let place = Transform::from_xyz(10.0, 0.0, -4.0);
        let terrain = world
            .bevy_world_mut()
            .spawn((
                Terrain {
                    size: Vec3::new(1000.0, 60.0, 1000.0),
                    data: [1, 1],
                    ..Terrain::default()
                },
                place,
                GlobalTransform::from(place),
                RenderLayers::layer(3),
            ))
            .id();
        let camera = world
            .bevy_world_mut()
            .spawn((Camera3d::default(), Camera::default(), Transform::from_xyz(5000.0, 50.0, 0.0)))
            .id();
        step(&mut world);
        step(&mut world);

        let far = patches(&mut world, terrain);
        let visible: Vec<_> =
            far.iter().filter(|(.., visibility)| *visibility != Visibility::Hidden).collect();
        assert!(!visible.is_empty());
        for (patch, bounds, global, _) in &visible {
            assert_eq!(global.translation(), place.translation, "{patch:?}");
            assert!(bounds.half_extents.y >= 0.0);
        }
        let layers = world
            .bevy_world_mut()
            .query::<(&TerrainPatch, &RenderLayers)>()
            .iter(world.bevy_world())
            .count();
        assert_eq!(layers, far.len(), "every patch in the terrain's layers");

        world.bevy_world_mut().entity_mut(camera).insert(Transform::from_xyz(10.0, 40.0, -4.0));
        step(&mut world);
        step(&mut world);
        let near = patches(&mut world, terrain);
        let finest = |drawn: &[(Patch, Aabb, GlobalTransform, Visibility)]| {
            drawn
                .iter()
                .filter(|(_, _, _, v)| *v != Visibility::Hidden)
                .map(|(p, ..)| p.level)
                .min()
        };
        assert_eq!(finest(&near), Some(0));
        assert!(finest(&far) > Some(0));

        world.bevy_world_mut().entity_mut(terrain).insert(Visibility::Hidden);
        step(&mut world);
        step(&mut world);
        assert!(
            patches(&mut world, terrain)
                .iter()
                .all(|(.., visibility)| *visibility == Visibility::Hidden)
        );

        world.bevy_world_mut().entity_mut(terrain).remove::<Terrain>();
        step(&mut world);
        assert!(patches(&mut world, terrain).is_empty());
    }

    /// A click on a drawn terrain, and a rectangle round it in the Scene view, find the Terrain,
    /// never the patches it is drawn as, whose grid is lifted on the GPU alone.
    #[test]
    fn a_drawn_terrain_is_picked_and_seen_as_itself() {
        let mut world = drawing_world();
        world.bevy_world_mut().resource_mut::<Assets<Mesh>>().insert(GRID.id(), grid()).unwrap();
        let terrain = world
            .bevy_world_mut()
            .spawn((
                Terrain { size: Vec3::new(64.0, 10.0, 64.0), ..Terrain::default() },
                Transform::default(),
                GlobalTransform::default(),
            ))
            .id();
        world.bevy_world_mut().spawn((
            Camera3d::default(),
            Camera::default(),
            Transform::from_xyz(5.0, 20.0, 5.0),
        ));
        step(&mut world);
        step(&mut world);
        assert!(!patches(&mut world, terrain).is_empty());

        let bevy = world.bevy_world_mut();
        let hits = crate::pick::cast_ray(bevy, Vec3::new(5.0, 20.0, 5.0), Vec3::NEG_Y);
        let hit: Vec<u64> = hits.iter().map(|hit| hit.entity).collect();
        assert_eq!(hit, [terrain.to_bits()]);

        #[cfg(feature = "editor")]
        {
            let down = crate::gizmo::Lens {
                position: [5.0, 20.0, 5.0],
                rotation: bevy_math::Quat::from_rotation_x(-core::f32::consts::FRAC_PI_2)
                    .to_array(),
                fov: core::f32::consts::FRAC_PI_4,
                near: 0.1,
                width: 200.0,
                height: 200.0,
                half_height: 0.0,
            };
            let seen = crate::seen::seen_in(bevy, &down, Vec2::splat(90.0), Vec2::splat(110.0));
            assert_eq!(seen, [terrain.to_bits()]);
            let beside = Transform::from_xyz(500.0, 0.0, 0.0);
            bevy.entity_mut(terrain).insert((beside, GlobalTransform::from(beside)));
            assert!(
                crate::seen::seen_in(bevy, &down, Vec2::splat(90.0), Vec2::splat(110.0)).is_empty()
            );
        }
    }

    /// A newer terrain held in a terrain's file is drawn: its heights made again in place.
    #[test]
    fn a_newer_terrain_in_its_file_is_drawn() {
        let mut world = drawing_world();
        hold(world.bevy_world_mut(), [2, 2], &TerrainData::flat(129).unwrap().written()).unwrap();
        world.bevy_world_mut().spawn((
            Terrain { size: Vec3::splat(100.0), data: [2, 2], ..Terrain::default() },
            Transform::default(),
        ));
        step(&mut world);
        let heights = |world: &crate::AbyssWorld| {
            let bevy = world.bevy_world();
            let material =
                bevy.resource::<Assets<TerrainMaterial>>().iter().next().unwrap().1.heights.clone();
            bevy.resource::<Assets<Image>>().get(&material).unwrap().data.clone().unwrap()
        };
        assert!(heights(&world).iter().all(|&byte| byte == 0));
        hold(world.bevy_world_mut(), [2, 2], &one_raised(129, 3, 3).written()).unwrap();
        step(&mut world);
        assert!(heights(&world).contains(&0xFF));
    }
}
