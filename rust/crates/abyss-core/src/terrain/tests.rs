//! Terrains: their file written and read, their ground sampled and hit by rays, made another size
//! and a layer taken away; their levels of detail; their layers kept as a choice; sculpted and
//! painted in the editor, changed in place; and, with 3D, their textures, written whole or in
//! part, layer arrays and patches.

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

/// A ray from far away meets flat ground, which lies on the floor of the terrain's box: as the
/// Scene view's orthographic camera casts it, from as far behind the camera as its far plane is in
/// front, half a million units for a terrain 500 across.
#[test]
fn a_ray_from_far_away_meets_flat_ground() {
    let size = Vec3::new(500.0, 100.0, 500.0);
    let terrain = TerrainData::flat(513).unwrap();
    let toward = Vec3::new(20.0, 0.0, -35.0);
    let ways = [
        Vec3::new(0.3, -0.8, -0.5).normalize(),
        Vec3::NEG_Y,
        Vec3::new(1e-4, -1.0, 2e-4).normalize(),
    ];
    let distances = [1_000.0f32, 50_000.0, 500_000.0, 5_000_000.0, 50_000_000.0];
    for (far, way) in distances.into_iter().flat_map(|far| ways.map(|way| (far, way))) {
        let origin = toward - way * far;
        let t = terrain
            .ray_hit(origin, way, size)
            .unwrap_or_else(|| panic!("a ray {way} from {far} away misses the flat ground"));
        let hit = origin + way * t;
        // Where it was aimed, as near as an f32 origin that far away can say: about a ten
        // millionth of the distance.
        let near = 0.5 + far * 2e-7;
        assert!(
            (hit.x - toward.x).abs() < near && (hit.z - toward.z).abs() < near,
            "{hit} from {far} away"
        );
    }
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

/// Bounds made again where heights changed are those of the terrain made whole: where they rose
/// and fell, along a patch's shared edge, and at the terrain's far corner.
#[test]
fn bounds_made_again_in_part_are_as_made_whole() {
    use bevy_math::UVec2;

    let mut terrain = rolling(257, false);
    let mut bounds = Bounds::of(&terrain);
    let regions = [
        Region { from: UVec2::new(30, 100), to: UVec2::new(61, 140) },
        Region { from: UVec2::new(16, 32), to: UVec2::new(16, 32) },
        Region { from: UVec2::new(250, 240), to: UVec2::new(256, 256) },
        Region::whole(257),
    ];
    for (step, region) in regions.into_iter().enumerate() {
        let mut heights = terrain.heights().to_vec();
        for (n, at) in region.indices(257).enumerate() {
            heights[at] = match (n + step) % 3 {
                0 => u16::MAX,
                1 => 0,
                _ => heights[at] / 2,
            };
        }
        terrain = TerrainData::new(257, heights, terrain.weights().to_vec()).unwrap();
        bounds.update(&terrain, region);
        assert_eq!(bounds, Bounds::of(&terrain), "{region:?}");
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

/// A Terrain's ground keeps its version while nothing about it changes, moved or not, and is given
/// a newer one as its file is held again, its size changes or it names another file; another
/// Terrain's is its own; a size that is no number is the same as itself; a Terrain gone is
/// forgotten at the next frame; one whose file is not read cannot be had.
#[test]
fn a_grounds_version_changes_only_as_the_ground_does() {
    let mut world = headless();
    let bevy = world.bevy_world_mut();
    hold(bevy, [5, 5], &rolling(129, false).written()).unwrap();
    let size = Vec3::new(64.0, 8.0, 32.0);
    let spawn = |bevy: &mut World| {
        bevy.spawn((
            Terrain { size, data: [5, 5], ..Terrain::default() },
            Transform::default(),
            GlobalTransform::default(),
        ))
        .id()
    };
    let (entity, other) = (spawn(bevy), spawn(bevy));

    let first = ground(bevy, entity).unwrap();
    assert_ne!(first.version, 0);
    assert_eq!(first.size, size);
    assert_eq!(*first.data, rolling(129, false));
    assert_eq!(ground(bevy, entity).unwrap().version, first.version, "nothing changed");
    assert_ne!(ground(bevy, other).unwrap().version, first.version, "another Terrain's");
    *bevy.get_mut::<GlobalTransform>(entity).unwrap() = GlobalTransform::from_xyz(9.0, 1.0, 0.0);
    assert_eq!(ground(bevy, entity).unwrap().version, first.version, "moved");

    hold(bevy, [5, 5], &one_raised(129, 3, 3).written()).unwrap();
    let held = ground(bevy, entity).unwrap();
    assert!(held.version > first.version);
    assert_eq!(*held.data, one_raised(129, 3, 3));

    bevy.get_mut::<Terrain>(entity).unwrap().size.y = 9.0;
    let taller = ground(bevy, entity).unwrap();
    assert!(taller.version > held.version);
    assert_eq!(taller.size.y, 9.0);

    bevy.get_mut::<Terrain>(entity).unwrap().size.y = f32::NAN;
    let no_number = ground(bevy, entity).unwrap().version;
    assert!(no_number > taller.version);
    assert_eq!(ground(bevy, entity).unwrap().version, no_number);

    bevy.get_mut::<Terrain>(entity).unwrap().data = [0; 2];
    let flat = ground(bevy, entity).unwrap();
    assert!(flat.version > no_number);
    assert!(flat.data.heights().iter().all(|&height| height == 0));

    bevy.entity_mut(other).despawn();
    step(&mut world);
    let kept = &world.bevy_world().resource::<KeptGrounds>().kept;
    assert!(!kept.contains_key(&other), "forgotten");
    assert!(kept.contains_key(&entity));

    let unread = spawn(world.bevy_world_mut());
    world.bevy_world_mut().get_mut::<Terrain>(unread).unwrap().data = [1, 2];
    assert!(matches!(ground(world.bevy_world_mut(), unread), Err(AbyssError::InvalidTerrain(_))));
}

#[cfg(feature = "editor")]
mod sculpted {
    use bevy_math::UVec2;

    use super::super::brush::{self, Brush, BrushTool};
    use super::*;

    /// The file the terrains sculpted here name.
    const FILE: [u64; 2] = [6, 6];

    /// A world holding `data` in [`FILE`], and a Terrain naming it at `place`, 128 across and long
    /// and 10 high: a cell a unit across where it is not scaled.
    fn sculpting(data: &TerrainData, place: Transform) -> (crate::AbyssWorld, Entity) {
        let mut world = headless();
        hold(world.bevy_world_mut(), FILE, &data.written()).unwrap();
        let entity = world
            .bevy_world_mut()
            .spawn((
                Terrain { size: Vec3::new(128.0, 10.0, 128.0), data: FILE, ..Terrain::default() },
                place,
                GlobalTransform::from(place),
            ))
            .id();
        (world, entity)
    }

    /// The terrain [`FILE`] holds now.
    fn now(world: &crate::AbyssWorld) -> TerrainData {
        (*world.bevy_world().resource::<TerrainFiles>().peek(FILE).unwrap().data).clone()
    }

    /// A brush reaching `radius`, at full strength, fading over its outer half.
    fn reaching(radius: f32) -> Brush {
        Brush { radius, strength: 1.0, falloff: 0.5, height: 0.0, layer: 0 }
    }

    /// A stroke of `tool` held still at `at` for `seconds`, ended.
    fn held_still(
        world: &mut crate::AbyssWorld,
        entity: Entity,
        tool: BrushTool,
        brush: Brush,
        at: Vec3,
        seconds: f32,
    ) -> Option<brush::Ended> {
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, tool).unwrap();
        brush::stroke(bevy, entity, brush, at, at, seconds).unwrap();
        brush::end(bevy, entity).unwrap()
    }

    /// The height of sample `(i, j)` of `data`.
    fn at(data: &TerrainData, i: i64, j: i64) -> u16 {
        data.height(i, j)
    }

    /// Whether `result` is refused as no terrain could be.
    fn refused<T>(result: AbyssResult<T>) -> bool {
        matches!(result, Err(AbyssError::InvalidTerrain(_)))
    }

    /// Raise lifts the ground under the brush a quarter of the terrain's height a second at full
    /// strength: all of it within the part of its radius that does not fade, half half way along
    /// the part that does, none at its edge. Its stroke ends as the file it leaves.
    #[test]
    fn raise_lifts_the_ground_under_the_brush() {
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), Transform::default());
        let ended =
            held_still(&mut world, entity, BrushTool::Raise, reaching(16.0), Vec3::ZERO, 1.0);
        let raised = now(&world);
        let quarter = (0.25 * 65535.0f32).round() as u16;
        assert_eq!(at(&raised, 64, 64), quarter);
        assert_eq!(at(&raised, 72, 64), quarter, "within the part that does not fade");
        assert_eq!(at(&raised, 64, 52), (0.125 * 65535.0f32).round() as u16, "half way along it");
        assert_eq!(at(&raised, 80, 64), 0, "at its edge");
        assert_eq!(at(&raised, 64, 90), 0);
        let ended = ended.expect("it changed the ground");
        assert_eq!(TerrainData::read(&ended.written).unwrap(), raised);
    }

    /// A stroke that changes the heights gives the ground a newer version, which what meets it is
    /// made again by; one that changes nothing, or paints, leaves it as it was.
    #[test]
    fn a_stroke_gives_the_ground_a_newer_version() {
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), Transform::default());
        let before = ground(world.bevy_world_mut(), entity).unwrap().version;
        held_still(&mut world, entity, BrushTool::Lower, reaching(16.0), Vec3::ZERO, 1.0);
        assert_eq!(
            ground(world.bevy_world_mut(), entity).unwrap().version,
            before,
            "at its lowest"
        );
        held_still(&mut world, entity, BrushTool::Raise, reaching(16.0), Vec3::ZERO, 1.0);
        let raised = ground(world.bevy_world_mut(), entity).unwrap();
        assert!(raised.version > before);
        assert_eq!(*raised.data, now(&world));

        let paint = Brush { layer: 1, ..reaching(16.0) };
        held_still(&mut world, entity, BrushTool::Paint, paint, Vec3::ZERO, 1.0);
        let painted = ground(world.bevy_world_mut(), entity).unwrap();
        assert_eq!(painted.version, raised.version, "painted");
        assert_eq!(*painted.data, now(&world), "its weights read as painted all the same");
    }

    /// A stroke's steps add up however small: a thousand steps at a hundredth of the strength,
    /// each lifting the ground less than the file's smallest step of height, lift it as far as
    /// one step of all their time.
    #[test]
    fn a_strokes_small_steps_add_up() {
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), Transform::default());
        let gentle = Brush { strength: 0.01, ..reaching(16.0) };
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, BrushTool::Raise).unwrap();
        for _ in 0..1000 {
            brush::stroke(bevy, entity, gentle, Vec3::ZERO, Vec3::ZERO, 0.001).unwrap();
        }
        brush::end(bevy, entity).unwrap().expect("it changed the ground");
        let expected = 0.25 * 0.01 * 65535.0;
        assert!((f32::from(at(&now(&world), 64, 64)) - expected).abs() <= 1.0);
    }

    /// Lower lowers the ground no further than its lowest and Raise lifts it no higher than its
    /// highest; a stroke that changes nothing ends as none.
    #[test]
    fn the_ground_stays_within_its_height() {
        let flat = TerrainData::flat(129).unwrap();
        let (mut world, entity) = sculpting(&flat, Transform::default());
        let brush = reaching(16.0);
        assert_eq!(held_still(&mut world, entity, BrushTool::Lower, brush, Vec3::ZERO, 1.0), None);
        assert_eq!(now(&world), flat);
        held_still(&mut world, entity, BrushTool::Raise, brush, Vec3::ZERO, 10.0).unwrap();
        assert_eq!(at(&now(&world), 64, 64), u16::MAX);
        held_still(&mut world, entity, BrushTool::Lower, brush, Vec3::ZERO, 10.0).unwrap();
        assert_eq!(at(&now(&world), 64, 64), 0);
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, BrushTool::Raise).unwrap();
        assert_eq!(brush::end(bevy, entity).unwrap(), None, "no step");
    }

    /// Smooth evens the ground out: a lone peak sinks to nearly the average of the five by five
    /// samples around it, a sixteenth of the radius out each way, its neighbors rise to theirs,
    /// and ground whose average does not reach the peak is left as it is.
    #[test]
    fn smooth_evens_the_ground_out() {
        let (mut world, entity) = sculpting(&one_raised(129, 64, 64), Transform::default());
        held_still(&mut world, entity, BrushTool::Smooth, reaching(16.0), Vec3::ZERO, 1.0).unwrap();
        let smoothed = now(&world);
        let average = 65535.0 / 25.0;
        assert!((average..average + 30.0).contains(&f32::from(at(&smoothed, 64, 64))));
        assert!((average - 30.0..=average).contains(&f32::from(at(&smoothed, 66, 64))));
        assert_eq!(at(&smoothed, 67, 64), 0);
        assert_eq!(at(&smoothed, 64, 100), 0);
    }

    /// Flatten levels the ground under the brush at the height where the stroke began, wherever
    /// it then goes.
    #[test]
    fn flatten_levels_the_ground_where_the_stroke_began() {
        let rolled = rolling(129, false);
        let (mut world, entity) = sculpting(&rolled, Transform::default());
        let level = rolled.height_at(Vec2::splat(64.0)) * 65535.0;
        assert!((f32::from(at(&rolled, 88, 64)) - level).abs() > 1000.0, "rolling ground");
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, BrushTool::Flatten).unwrap();
        brush::stroke(bevy, entity, reaching(16.0), Vec3::ZERO, Vec3::ZERO, 2.0).unwrap();
        let along = Vec3::new(20.0, 0.0, 0.0);
        brush::stroke(bevy, entity, reaching(16.0), Vec3::ZERO, along, 4.0).unwrap();
        brush::end(bevy, entity).unwrap().unwrap();
        let flattened = now(&world);
        for (i, j) in [(64, 64), (60, 68), (84, 64), (88, 64)] {
            assert!((f32::from(at(&flattened, i, j)) - level).abs() <= 1.0, "{i}, {j}");
        }
    }

    /// Set Height levels the ground under the brush at the brush's height, in the terrain's own
    /// units above its lowest ground.
    #[test]
    fn set_height_levels_the_ground_at_the_brushs_height() {
        let place = Transform::from_xyz(0.0, 3.0, 0.0);
        let (mut world, entity) = sculpting(&rolling(129, false), place);
        let brush = Brush { height: 2.5, ..reaching(16.0) };
        let middle = Vec3::new(0.0, 3.0, 0.0);
        held_still(&mut world, entity, BrushTool::SetHeight, brush, middle, 2.0).unwrap();
        let set = now(&world);
        for (i, j) in [(64, 64), (70, 60)] {
            assert!((i32::from(at(&set, i, j)) - 16384).abs() <= 1, "{i}, {j}");
        }
    }

    /// Paint gives its layer the ground under the brush, all of it within the part of its radius
    /// that does not fade and some toward its edge, the weights at each sample still all there is
    /// between them and the heights as they were; its small steps add up as Raise's do.
    #[test]
    fn paint_gives_its_layer_the_ground() {
        let rolled = rolling(129, false);
        let (mut world, entity) = sculpting(&rolled, Transform::default());
        let sixth = Brush { layer: 6, ..reaching(16.0) };
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, BrushTool::Paint).unwrap();
        for _ in 0..1000 {
            brush::stroke(bevy, entity, sixth, Vec3::ZERO, Vec3::ZERO, 0.002).unwrap();
        }
        let ended = brush::end(bevy, entity).unwrap().expect("it painted");
        let painted = now(&world);
        let weights = |i: usize, j: usize| painted.weights()[j * 129 + i];
        assert_eq!(weights(64, 64)[6], 255);
        assert_eq!(weights(70, 60)[6], 255);
        assert!((1..255).contains(&weights(64, 49)[6]), "toward its edge");
        assert_eq!(weights(100, 100), rolled.weights()[100 * 129 + 100]);
        let whole = |each: &[u8; MAX_LAYERS]| each.iter().map(|&w| u32::from(w)).sum::<u32>();
        assert!(painted.weights().iter().all(|each| whole(each) == 255));
        assert_eq!(painted.heights(), rolled.heights());
        assert!(painted.uses_second_map());
        assert_eq!(TerrainData::read(&ended.written).unwrap(), painted);
    }

    /// A brush works where it is in the world, on a terrain placed, turned and scaled: its middle
    /// where the stroke is, and its radius in the world's units.
    #[test]
    fn a_brush_works_where_it_is_in_the_world() {
        let place = Transform::from_xyz(100.0, 0.0, 50.0)
            .with_rotation(bevy_math::Quat::from_rotation_y(0.7))
            .with_scale(Vec3::splat(2.0));
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), place);
        let middle = place.transform_point(Vec3::new(20.0, 0.0, -10.0));
        held_still(&mut world, entity, BrushTool::Raise, reaching(8.0), middle, 1.0).unwrap();
        let raised = now(&world);
        assert_eq!(at(&raised, 84, 54), 16384);
        assert!((i32::from(at(&raised, 87, 54)) - 8192).abs() <= 8, "half way along its fade");
        assert!((i32::from(at(&raised, 84, 51)) - 8192).abs() <= 8, "the same each way");
        assert_eq!(at(&raised, 88, 54), 0);
        assert_eq!(at(&raised, 84, 58), 0);
    }

    /// A stroke moved far in one step leaves no gap along its way.
    #[test]
    fn a_fast_stroke_leaves_no_gaps() {
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), Transform::default());
        let bevy = world.bevy_world_mut();
        brush::begin(bevy, entity, BrushTool::Raise).unwrap();
        let (from, to) = (Vec3::new(-40.0, 0.0, 0.0), Vec3::new(40.0, 0.0, 0.0));
        brush::stroke(bevy, entity, reaching(4.0), from, to, 1.0).unwrap();
        brush::end(bevy, entity).unwrap().unwrap();
        let raised = now(&world);
        assert!((24..=104).all(|i| at(&raised, i, 64) > 0));
    }

    /// A stroke on a terrain naming no file of its own, of a tool no number names, of no size, of
    /// a layer past the last or from nowhere, or with none begun, is refused; one past the
    /// terrain's edge changes nothing.
    #[test]
    fn strokes_that_cannot_be_are_refused() {
        let (mut world, entity) = sculpting(&TerrainData::flat(129).unwrap(), Transform::default());
        let bevy = world.bevy_world_mut();
        let brush = reaching(4.0);
        assert!(refused(brush::stroke(bevy, entity, brush, Vec3::ZERO, Vec3::ZERO, 1.0)));
        assert!(refused(brush::end(bevy, entity)));
        assert!(refused(brush::cancel(bevy, entity)));
        let unnamed =
            bevy.spawn((Terrain::default(), Transform::default(), GlobalTransform::default())).id();
        assert!(refused(brush::begin(bevy, unnamed, BrushTool::Raise)));
        assert_eq!(BrushTool::from_code(4), Some(BrushTool::SetHeight));
        assert_eq!(BrushTool::from_code(6), None);

        brush::begin(bevy, entity, BrushTool::Raise).unwrap();
        for wrong in [reaching(0.0), reaching(f32::NAN), Brush { layer: 8, ..brush }] {
            assert!(refused(brush::stroke(bevy, entity, wrong, Vec3::ZERO, Vec3::ZERO, 1.0)));
        }
        assert!(refused(brush::stroke(bevy, entity, brush, Vec3::NAN, Vec3::ZERO, 1.0)));
        let past = Vec3::new(500.0, 0.0, 0.0);
        brush::stroke(bevy, entity, brush, past, past, 1.0).unwrap();
        assert_eq!(brush::end(bevy, entity).unwrap(), None);
    }

    /// A stroke cancelled puts the ground back as it was, its bounds too, whatever its tool.
    #[test]
    fn a_stroke_cancelled_puts_the_ground_back() {
        let rolled = rolling(129, true);
        let (mut world, entity) = sculpting(&rolled, Transform::default());
        let (from, to) = (Vec3::new(-10.0, 0.0, 5.0), Vec3::new(30.0, 0.0, -5.0));
        for tool in [BrushTool::Raise, BrushTool::Smooth, BrushTool::Paint] {
            let bevy = world.bevy_world_mut();
            brush::begin(bevy, entity, tool).unwrap();
            brush::stroke(bevy, entity, Brush { layer: 3, ..reaching(20.0) }, from, to, 1.0)
                .unwrap();
            assert_ne!(now(&world), rolled, "{tool:?}");
            brush::cancel(world.bevy_world_mut(), entity).unwrap();
            assert_eq!(now(&world), rolled, "{tool:?}");
        }
        let held = world.bevy_world().resource::<TerrainFiles>().peek(FILE).unwrap().clone();
        assert_eq!(*held.bounds, Bounds::of(&rolled));
    }

    /// What a stroke changed puts the ground back as it was, and then as the stroke left it,
    /// heights and weights alike, each time handing back the whole file as it then is; a change
    /// that is none, of another resolution, past the terrain's edge, cut short or for a file not
    /// held is refused.
    #[test]
    fn what_a_stroke_changed_is_put_back_and_again() {
        let (mut world, entity) = sculpting(&rolling(129, false), Transform::default());
        let mut last = None;
        for tool in [BrushTool::Raise, BrushTool::Paint] {
            let before = now(&world);
            let brush = Brush { layer: 2, ..reaching(10.0) };
            let middle = Vec3::new(30.0, 0.0, 30.0);
            let ended = held_still(&mut world, entity, tool, brush, middle, 1.0).unwrap();
            let after = now(&world);
            assert_ne!(before, after);
            assert!(ended.before.len() < ended.written.len() / 4, "only the rectangle it changed");
            let written = brush::apply_region(world.bevy_world_mut(), FILE, &ended.before).unwrap();
            assert_eq!(TerrainData::read(&written).unwrap(), before);
            assert_eq!(now(&world), before);
            let written = brush::apply_region(world.bevy_world_mut(), FILE, &ended.after).unwrap();
            assert_eq!(now(&world), after);
            assert_eq!(written, ended.written);
            last = Some(ended);
        }

        let given = last.unwrap().before;
        let kept = now(&world);
        let bevy = world.bevy_world_mut();
        let changed = |at: usize, bytes: &[u8]| {
            let mut wrong = given.clone();
            wrong[at..at + bytes.len()].copy_from_slice(bytes);
            wrong
        };
        let wrongs = [
            Vec::new(),
            changed(0, &[9]),
            changed(1, &257u32.to_le_bytes()),
            changed(1, &300u32.to_le_bytes()),
            changed(13, &129u32.to_le_bytes()),
            given[..given.len() - 3].to_vec(),
        ];
        for (n, wrong) in wrongs.iter().enumerate() {
            assert!(refused(brush::apply_region(bevy, FILE, wrong)), "{n}");
        }
        assert!(refused(brush::apply_region(bevy, [7, 7], &given)));
        assert_eq!(now(&world), kept);
    }

    /// An edit in place makes its terrain a newer version and is kept, so what changed since any
    /// version kept is known, all of it together: up to [`KEPT_EDITS`], past which, and once the
    /// terrain is held whole again, all of it is said changed. An edit that changes nothing makes
    /// no version.
    #[test]
    fn edits_in_place_say_what_changed_since() {
        let mut files = TerrainFiles::default();
        files.hold(FILE, TerrainData::flat(129).unwrap());
        let version = |files: &TerrainFiles| files.peek(FILE).unwrap().version;
        let first = version(&files);
        let one = Region { from: UVec2::new(1, 1), to: UVec2::new(2, 2) };
        let two = Region { from: UVec2::new(10, 3), to: UVec2::new(12, 4) };
        let heights = Changed { region: one, heights: true, weights: false };
        let weights = Changed { region: two, heights: false, weights: true };
        files.edit(FILE, |_| Ok(Some(heights))).unwrap();
        let second = version(&files);
        files.edit(FILE, |_| Ok(Some(weights))).unwrap();
        let held = files.peek(FILE).unwrap();
        let both = Region { from: UVec2::new(1, 1), to: UVec2::new(12, 4) };
        assert_eq!(
            held.changed_since(first),
            Some(Changed { region: both, heights: true, weights: true })
        );
        assert_eq!(held.changed_since(second), Some(weights));
        assert_eq!(held.changed_since(first + 1000), None);

        let latest = version(&files);
        assert_eq!(files.edit(FILE, |_| Ok(None)).unwrap(), None);
        assert_eq!(version(&files), latest);
        for _ in 0..KEPT_EDITS {
            files.edit(FILE, |_| Ok(Some(weights))).unwrap();
        }
        let held = files.peek(FILE).unwrap();
        assert_eq!(held.edits.len(), KEPT_EDITS);
        assert_eq!(held.changed_since(first), None, "its first edits let go");
        assert_eq!(held.changed_since(latest), Some(weights));
        files.hold(FILE, TerrainData::flat(129).unwrap());
        assert!(files.peek(FILE).unwrap().edits.is_empty());
        assert!(refused(files.edit([7, 7], |_| Ok(None))));
    }
}

#[cfg(feature = "3d")]
mod drawn {
    use bevy_asset::{AssetApp, Assets};
    use bevy_camera::primitives::Aabb;
    use bevy_camera::visibility::{InheritedVisibility, RenderLayers, Visibility};
    use bevy_camera::{Camera, Camera3d};
    use bevy_ecs::hierarchy::ChildOf;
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

        // And the Scene panel's grid on the ground, drawn in the editor alone, over the picture
        // behind it where the camera copies one and gray where it does not.
        #[cfg(feature = "editor")]
        {
            let grid = module("abyss_core", &["terrain_grid"]);
            modules.push((grid.clone(), super::super::grid::GRID_SOURCE));
            modules.push((module("abyss_core", &["grid_lines"]), crate::scene_grid::LINES_SOURCE));
            for copied in [&[][..], &["VIEW_TRANSMISSION_TEXTURE"]] {
                let flags = [&["VERTEX_OUTPUT_INSTANCE_INDEX"][..], copied].concat();
                let shader = composed(&grid, &modules, &flags, constants);
                assert_eq!(valid(&shader, &format!("the grid {copied:?}")), ["vertex", "fragment"]);
            }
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
            }
            fn pbr_input_new() -> PbrInput { var pbr_input: PbrInput; return pbr_input; }"),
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
                @group(0) @binding(1) var screen_space_ambient_occlusion_texture: texture_2d<f32>;
                @if(VIEW_TRANSMISSION_TEXTURE)
                @group(0) @binding(24) var view_transmission_texture: texture_2d<f32>;"),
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

    /// A terrain's layers changed make their maps' arrays again as new images, never the old ones
    /// given new texels, which Bevy writes as every layer's largest mipmap one after another
    /// (bevy_render 0.20.1, `texture/gpu_image.rs:70-99`), drawing each layer but the first from
    /// the texels of the ones before it: a map on the second layer, its tint changed, is read from
    /// a new array whose second layer is the map.
    #[test]
    fn layers_changed_make_their_arrays_as_new_images() {
        let mut world = drawing_world();
        hold(world.bevy_world_mut(), [4, 4], &rolling(129, false).written()).unwrap();
        let map = image(4, TextureFormat::Rgba8UnormSrgb, 3, 20);
        let each = map.data.as_ref().unwrap().len();
        let map = world.bevy_world_mut().resource_mut::<Assets<Image>>().add(map);
        let terrain = world
            .bevy_world_mut()
            .spawn((
                Terrain {
                    size: Vec3::new(128.0, 10.0, 128.0),
                    data: [4, 4],
                    layers: vec![
                        TerrainLayer::default(),
                        TerrainLayer { color_map: map, ..TerrainLayer::default() },
                    ],
                },
                Transform::default(),
                GlobalTransform::default(),
            ))
            .id();
        let color_maps = |world: &mut crate::AbyssWorld| {
            let bevy = world.bevy_world();
            let (_, material) = bevy.resource::<Assets<TerrainMaterial>>().iter().next().unwrap();
            material.color_maps.id()
        };
        step(&mut world);
        let before = color_maps(&mut world);

        let bevy = world.bevy_world_mut();
        bevy.get_mut::<Terrain>(terrain).unwrap().layers[1].tint = Color::WHITE;
        step(&mut world);
        let after = color_maps(&mut world);
        assert_ne!(before, after, "the array made again is a new image");
        let images = world.bevy_world().resource::<Assets<Image>>();
        let data = images.get(after).unwrap().data.as_ref().unwrap();
        assert!(data[..each].iter().all(|&byte| byte == 0));
        assert!(data[each..each * 2].iter().all(|&byte| byte == 20));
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

    /// Bevy sees the patches a frame shows, and not the ones it hides, that same frame, so none is
    /// culled for a frame as hidden: the first frame, the frame the camera nears and more patches are
    /// chosen than the frame before, and the frames the terrain's parent is hidden and shown again.
    #[test]
    fn patches_are_seen_the_frame_they_are_shown() {
        let mut world = drawing_world();
        hold(world.bevy_world_mut(), [1, 1], &rolling(513, false).written()).unwrap();
        let bevy = world.bevy_world_mut();
        let parent = bevy.spawn((Transform::default(), Visibility::default())).id();
        let size = Vec3::new(1000.0, 60.0, 1000.0);
        let terrain = bevy
            .spawn((Terrain { size, data: [1, 1], ..Terrain::default() }, ChildOf(parent)))
            .id();
        let far = Transform::from_xyz(5000.0, 50.0, 0.0);
        let camera = bevy.spawn((Camera3d::default(), Camera::default(), far)).id();

        // How many patches the frame shows, each one shown seen and each one hidden not.
        let shown = |world: &mut crate::AbyssWorld| {
            step(world);
            let bevy = world.bevy_world_mut();
            let mut shown = 0;
            for (patch, visibility, inherited) in bevy
                .query::<(&TerrainPatch, &Visibility, &InheritedVisibility)>()
                .iter(bevy)
                .filter(|(patch, ..)| patch.terrain == terrain)
            {
                let showing = *visibility != Visibility::Hidden;
                assert_eq!(inherited.get(), showing, "{patch:?} shown {showing}");
                shown += usize::from(showing);
            }
            shown
        };
        let first = shown(&mut world);
        assert!(first > 0);
        world.bevy_world_mut().entity_mut(camera).insert(Transform::from_xyz(10.0, 40.0, -4.0));
        let near = shown(&mut world);
        assert!(near > first, "{near} patches near, {first} far");
        world.bevy_world_mut().entity_mut(parent).insert(Visibility::Hidden);
        assert_eq!(shown(&mut world), 0);
        world.bevy_world_mut().entity_mut(parent).insert(Visibility::Inherited);
        assert_eq!(shown(&mut world), near);
    }

    /// With the Scene panel's grid on the ground, each patch drawn has a twin drawing the grid on its
    /// ground: the same patch where it is, seen as it is, on the grid's layer alone, and a patch of
    /// its terrain, which picking skips; its material holds the terrain's numbers and heights and
    /// where the grid is. None before the grid is first shown; hidden with the grid and while it
    /// stands upright for 2D; and taken away with its terrain.
    #[cfg(feature = "editor")]
    #[test]
    fn the_scene_grid_lies_on_a_terrains_ground() {
        use bevy_ecs::query::{With, Without};
        use bevy_pbr::MeshMaterial3d;

        use super::super::grid::{TerrainGridMaterial, TerrainGridPatch};
        use crate::scene_grid::{SCENE_GRID_LAYER, SceneGridLines, set_scene_grid, shade};

        type Drawn = (Patch, Aabb, GlobalTransform, Visibility);
        // The patches seen, the terrain's own or their twins, by patch.
        fn seen<F: bevy_ecs::query::QueryFilter>(world: &mut crate::AbyssWorld) -> Vec<Drawn> {
            let bevy = world.bevy_world_mut();
            let mut found: Vec<Drawn> = bevy
                .query_filtered::<(&MeshTag, &Aabb, &GlobalTransform, &Visibility), (With<TerrainPatch>, F)>()
                .iter(bevy)
                .filter(|(.., visibility)| **visibility != Visibility::Hidden)
                .map(|(tag, bounds, global, visibility)| {
                    (Patch::of_tag(tag.value), *bounds, *global, *visibility)
                })
                .collect();
            found.sort_by_key(|(patch, ..)| *patch);
            found
        }
        let twins = |world: &mut crate::AbyssWorld| {
            let bevy = world.bevy_world_mut();
            bevy.query_filtered::<(&TerrainPatch, &RenderLayers), With<TerrainGridPatch>>()
                .iter(bevy)
                .map(|(patch, layers)| (patch.terrain, layers.clone()))
                .collect::<Vec<_>>()
        };

        let mut world = drawing_world();
        let app = world.app_mut().unwrap();
        app.init_asset::<TerrainGridMaterial>();
        app.init_asset::<crate::scene_grid::SceneGridMaterial>();
        app.add_systems(
            bevy_app::PostUpdate,
            crate::scene_grid::follow.before(bevy_transform::TransformSystems::Propagate),
        );
        hold(world.bevy_world_mut(), [1, 1], &rolling(513, false).written()).unwrap();
        let place = Transform::from_xyz(10.0, 0.0, -4.0);
        let bevy = world.bevy_world_mut();
        let size = Vec3::new(1000.0, 60.0, 1000.0);
        let terrain = bevy
            .spawn((
                Terrain { size, data: [1, 1], ..Terrain::default() },
                place,
                GlobalTransform::from(place),
            ))
            .id();
        let camera = bevy
            .spawn((Camera3d::default(), Camera::default(), Transform::from_xyz(10.0, 40.0, -4.0)))
            .id();
        bevy.insert_resource(crate::render::EngineCamera { entity: camera, shown: true });
        step(&mut world);
        step(&mut world);
        assert!(twins(&mut world).is_empty(), "none before the grid is shown");

        set_scene_grid(world.bevy_world_mut(), true, false);
        step(&mut world);
        let own = seen::<Without<TerrainGridPatch>>(&mut world);
        assert!(!own.is_empty());
        assert_eq!(seen::<With<TerrainGridPatch>>(&mut world), own, "a twin of each patch seen");
        let all = twins(&mut world);
        assert!(
            all.iter()
                .all(|(of, layers)| *of == terrain
                    && *layers == RenderLayers::layer(SCENE_GRID_LAYER))
        );

        let bevy = world.bevy_world_mut();
        let ground = bevy
            .query_filtered::<&MeshMaterial3d<TerrainMaterial>, Without<TerrainGridPatch>>()
            .iter(bevy)
            .next()
            .map(|material| material.0.clone())
            .unwrap();
        let grid = bevy
            .query::<&MeshMaterial3d<TerrainGridMaterial>>()
            .iter(bevy)
            .next()
            .map(|material| material.0.clone())
            .unwrap();
        let lines =
            *bevy.query_filtered::<&Transform, With<SceneGridLines>>().single(bevy).unwrap();
        let ground = bevy.resource::<Assets<TerrainMaterial>>().get(&ground).unwrap().clone();
        let grid = bevy.resource::<Assets<TerrainGridMaterial>>().get(&grid).unwrap().clone();
        assert!(
            bevy_pbr::Material::reads_view_transmission_texture(&grid),
            "drawn over the picture behind it, as the editor's grid is"
        );
        assert_eq!((grid.ground, &grid.heights), (ground.ground, &ground.heights));
        assert_eq!(grid.grid.middle, lines.translation.extend(10.0), "lines ten apart from 40 up");
        assert_eq!(grid.grid.shade, shade(10.0));

        set_scene_grid(world.bevy_world_mut(), false, false);
        step(&mut world);
        assert!(seen::<With<TerrainGridPatch>>(&mut world).is_empty(), "hidden with the grid");
        set_scene_grid(world.bevy_world_mut(), true, true);
        step(&mut world);
        assert!(seen::<With<TerrainGridPatch>>(&mut world).is_empty(), "and upright");
        set_scene_grid(world.bevy_world_mut(), true, false);
        step(&mut world);
        assert_eq!(seen::<With<TerrainGridPatch>>(&mut world), own, "and shown again");

        world.bevy_world_mut().entity_mut(terrain).remove::<Terrain>();
        step(&mut world);
        step(&mut world);
        assert!(twins(&mut world).is_empty(), "taken away with the terrain");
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

    /// The GPU's copy of each texture, as Bevy and the parts drawing writes leave it: Bevy writes
    /// an image it already has a texture of the same size for to its largest mipmap alone
    /// (bevy_render 0.20.1, `texture/gpu_image.rs:84`), and a new one whole; the parts are written
    /// over it after.
    #[derive(Default)]
    struct Gpu {
        textures: std::collections::HashMap<bevy_asset::AssetId<Image>, Vec<u8>>,
        seen: std::collections::HashMap<bevy_asset::AssetId<Image>, Vec<u8>>,
    }

    impl Gpu {
        /// Takes in what the last frame made: the images made or made again, then the parts.
        /// How many images were made again, and how many parts.
        fn take(&mut self, world: &mut crate::AbyssWorld) -> (usize, usize) {
            let bevy = world.bevy_world_mut();
            let parts = std::mem::take(&mut bevy.resource_mut::<TerrainUploads>().0);
            let images = bevy.resource::<Assets<Image>>();
            let mut made = 0;
            for (id, image) in images.iter() {
                let Some(data) = &image.data else {
                    continue;
                };
                if self.seen.get(&id) == Some(data) {
                    continue;
                }
                match self.textures.get_mut(&id) {
                    Some(texture) if texture.len() == data.len() => {
                        made += 1;
                        let (largest, _) = level_of(image, 1);
                        texture[..largest].copy_from_slice(&data[..largest]);
                    }
                    _ => {
                        self.textures.insert(id, data.clone());
                    }
                }
                self.seen.insert(id, data.clone());
            }
            for part in &parts {
                let image = images.get(part.image).expect("a part of a texture there is");
                let texel = image.texture_descriptor.format.block_copy_size(None).unwrap() as usize;
                let (start, row) = level_of(image, part.level);
                let size = image.texture_descriptor.size;
                assert!(part.from.x + part.size.x <= row);
                assert!(part.from.y + part.size.y <= (size.height >> part.level).max(1));
                let width = part.size.x as usize * texel;
                assert_eq!(part.bytes.len(), width * part.size.y as usize);
                let texture = self.textures.get_mut(&part.image).unwrap();
                for y in 0..part.size.y {
                    let to = start + ((part.from.y + y) * row + part.from.x) as usize * texel;
                    let from = y as usize * width;
                    texture[to..to + width].copy_from_slice(&part.bytes[from..from + width]);
                }
            }
            (made, parts.len())
        }

        /// Checks the GPU holds the textures of the terrain `file` holds as they would be made
        /// whole, every mipmap.
        fn holds(&self, world: &crate::AbyssWorld, file: [u64; 2]) {
            let bevy = world.bevy_world();
            let data = &bevy.resource::<TerrainFiles>().peek(file).unwrap().data;
            let (_, material) = bevy.resource::<Assets<TerrainMaterial>>().iter().next().unwrap();
            let mut textures = vec![
                ("heights", material.heights.id(), heights_image(data)),
                ("slopes", material.slopes.id(), slopes_image(data)),
                ("weights", material.weights.id(), weights_image(data, 0)),
            ];
            if data.uses_second_map() {
                textures.push(("more weights", material.more_weights.id(), weights_image(data, 1)));
            }
            for (name, id, made) in textures {
                let held = self.textures.get(&id).expect(name);
                let made = made.data.unwrap();
                let image = &bevy.resource::<Assets<Image>>().get(id).unwrap();
                for level in 0..image.texture_descriptor.mip_level_count {
                    let (start, _) = level_of(image, level);
                    let (end, _) = level_of(image, level + 1);
                    assert!(held[start..end] == made[start..end], "{name}, mipmap {level}");
                }
            }
        }
    }

    /// Where mipmap `level` of `image` starts in its data, and how many texels a row it has.
    fn level_of(image: &Image, level: u32) -> (usize, u32) {
        let texel = image.texture_descriptor.format.block_copy_size(None).unwrap() as usize;
        let size = image.texture_descriptor.size;
        let start = (0..level)
            .map(|above| {
                ((size.width >> above).max(1) * (size.height >> above).max(1)) as usize * texel
            })
            .sum();
        (start, (size.width >> level).max(1))
    }

    /// A world drawing a terrain of `data`, with a renderer's parts to write, and the GPU's copy
    /// of its textures as made.
    fn drawn_with_parts(data: &TerrainData) -> (crate::AbyssWorld, Entity, Gpu) {
        let mut world = drawing_world();
        world.bevy_world_mut().init_resource::<TerrainUploads>();
        hold(world.bevy_world_mut(), [3, 3], &data.written()).unwrap();
        let terrain = world
            .bevy_world_mut()
            .spawn((
                Terrain { size: Vec3::new(128.0, 10.0, 128.0), data: [3, 3], ..Terrain::default() },
                Transform::default(),
                GlobalTransform::default(),
            ))
            .id();
        step(&mut world);
        let mut gpu = Gpu::default();
        gpu.take(&mut world);
        gpu.holds(&world, [3, 3]);
        (world, terrain, gpu)
    }

    /// A terrain held anew at the same size has every mipmap of its textures written, not only
    /// the largest, which is all Bevy writes of a texture it keeps.
    #[test]
    fn a_terrain_held_anew_has_every_mipmap_written() {
        let (mut world, _, mut gpu) = drawn_with_parts(&rolling(129, true));
        for data in [one_raised(129, 40, 90), rolling(129, true)] {
            hold(world.bevy_world_mut(), [3, 3], &data.written()).unwrap();
            step(&mut world);
            gpu.take(&mut world);
            gpu.holds(&world, [3, 3]);
        }
    }

    /// A terrain changed in place is written to the GPU in part, its textures not made again,
    /// change after change, heights and weights, several between frames and at its edges, the
    /// GPU then holding what they would be made whole, every mipmap; and made again whole where
    /// layers 5 to 8 are first painted.
    #[cfg(feature = "editor")]
    #[test]
    fn a_terrain_changed_in_place_is_written_in_part() {
        use super::super::brush::{self, Brush, BrushTool};

        let (mut world, terrain, mut gpu) = drawn_with_parts(&rolling(129, false));
        let reaching = Brush { radius: 12.0, strength: 0.7, falloff: 0.5, height: 4.0, layer: 2 };
        let stroke = |world: &mut crate::AbyssWorld, tool, brush, from, to| {
            let bevy = world.bevy_world_mut();
            brush::begin(bevy, terrain, tool).unwrap();
            brush::stroke(bevy, terrain, brush, from, to, 0.3).unwrap();
            brush::end(bevy, terrain).unwrap();
        };
        let ways = [
            (BrushTool::Raise, Vec3::new(-20.0, 0.0, 10.0), Vec3::new(15.0, 0.0, 30.0)),
            (BrushTool::Paint, Vec3::new(0.0, 0.0, -40.0), Vec3::new(10.0, 0.0, 0.0)),
            (BrushTool::Smooth, Vec3::new(-20.0, 0.0, 10.0), Vec3::new(0.0, 0.0, 20.0)),
            (BrushTool::Lower, Vec3::new(60.0, 0.0, 60.0), Vec3::new(64.0, 0.0, 64.0)),
        ];
        for (tool, from, to) in ways {
            stroke(&mut world, tool, reaching, from, to);
            step(&mut world);
            let (made, parts) = gpu.take(&mut world);
            assert_eq!(made, 0, "{tool:?} made no texture again");
            assert!(parts > 0, "{tool:?}");
            gpu.holds(&world, [3, 3]);
        }

        // Two strokes between frames, one at the terrain's -X, -Z corner.
        stroke(&mut world, BrushTool::Raise, reaching, Vec3::splat(-64.0), Vec3::splat(-60.0));
        stroke(&mut world, BrushTool::Paint, reaching, Vec3::ZERO, Vec3::new(5.0, 0.0, 5.0));
        step(&mut world);
        assert_eq!(gpu.take(&mut world).0, 0);
        gpu.holds(&world, [3, 3]);

        // Layer 7 first painted: made again whole, then in part again.
        let seventh = Brush { layer: 6, ..reaching };
        for _ in 0..2 {
            stroke(&mut world, BrushTool::Paint, seventh, Vec3::ZERO, Vec3::new(30.0, 0.0, 0.0));
            step(&mut world);
            gpu.take(&mut world);
            gpu.holds(&world, [3, 3]);
        }
    }
}
