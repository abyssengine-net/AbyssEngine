//! How long what an id names is kept, and what a running game can make: copies, images, a
//! material of an entity's own. See `held` for the rules.

use bevy_asset::Assets;
use bevy_image::Image;
use bevy_pbr::{MeshMaterial3d, StandardMaterial};

use super::{AssetKind, AssetState, ImageColor, ImageSampling, MaterialSpec, NO_ASSET};
use crate::command::{CommandHeader, apply};
use crate::error::AbyssError;
use crate::world::{AbyssWorld, WorldSetup};

fn assets() -> AbyssWorld {
    AbyssWorld::with(&WorldSetup::assets(None)).unwrap()
}

fn colored(red: f32, green: f32, blue: f32) -> MaterialSpec {
    MaterialSpec { base_color: [red, green, blue, 1.0], ..Default::default() }
}

/// An entity drawn with a material, the way the engine's own command draws one.
fn drawn_with(world: &mut AbyssWorld, material: u64) -> bevy_ecs::entity::Entity {
    let handle = world.assets().material(material).unwrap();
    world.bevy_world_mut().spawn(MeshMaterial3d(handle)).id()
}

/// Whether Bevy still has a material, which is the asset rather than the id.
fn bevy_has(world: &AbyssWorld, asset: bevy_asset::AssetId<StandardMaterial>) -> bool {
    world.bevy_world().resource::<Assets<StandardMaterial>>().contains(asset)
}

/// The model the sample is drawn with, and its checkerboard; both this repository's own.
const PYRAMID: &[u8] = include_bytes!("../../../../../assets/models/pyramid.gltf");
const CHECKER: &[u8] = include_bytes!("../../../../../assets/textures/checker.png");
const SURFACE: &str = "models/pyramid.gltf#Material0";

/// A world reading files out of a folder of its own, with the model and the checkerboard in it.
fn with_files(name: &str) -> AbyssWorld {
    let root = std::env::temp_dir().join(format!("abyss-lifetime-{name}"));
    std::fs::create_dir_all(root.join("models")).expect("a temp directory");
    std::fs::create_dir_all(root.join("textures")).expect("a temp directory");
    std::fs::write(root.join("models").join("pyramid.gltf"), PYRAMID).expect("the fixture");
    std::fs::write(root.join("textures").join("checker.png"), CHECKER).expect("the fixture");
    AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap()
}

/// Runs frames until an asset reaches `want`, or long enough that it never will.
fn wait_for(world: &mut AbyssWorld, asset: u64, want: AssetState) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);

    while std::time::Instant::now() < deadline && world.asset_state(asset).unwrap() != want {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }

    assert_eq!(world.asset_state(asset).unwrap(), want);
}

/// A material let go of that nothing is drawn with goes at the next frame's edge, and Bevy drops
/// it on the frame after.
#[test]
fn a_released_asset_nothing_uses_goes_at_the_next_tick() {
    let mut world = assets();
    let material = world.create_material(&MaterialSpec::default()).unwrap();
    let asset = world.assets().material(material).unwrap().id();

    world.release_asset(material).unwrap();

    // Not at the release: a command recorded beside it may be about to put it on an entity.
    assert!(world.assets().material(material).is_ok(), "kept until the frame's edge");
    assert!(!world.assets().is_held(material));

    world.tick();

    assert!(
        matches!(world.assets().material(material), Err(AbyssError::AssetReleased(id)) if id == material)
    );
    assert_eq!(world.asset_state(material).unwrap(), AssetState::Unloaded);
    assert_eq!(world.assets().material_count(), 0);

    // Bevy drops the asset itself once the last strong handle has gone, on its next frame.
    world.update_bevy().unwrap();
    assert!(!bevy_has(&world, asset), "Bevy has let go of the material too");
}

/// Two loads of one path are one id kept for both: the first given back leaves it kept for the
/// second, the second lets it go, and a load before the frame's edge keeps it again; one release
/// more than there were loads is refused. Stop puts back how many loads there were.
#[test]
fn each_load_of_a_path_is_a_hold_of_its_own() {
    let mut world = with_files("counted");
    let first = world.load_image("textures/checker.png").unwrap();
    let second = world.load_image("textures/checker.png").unwrap();
    assert_eq!(first, second, "one path, one id");
    assert_eq!(world.assets().holds_of(first), 2);

    let mut snapshot = world.snapshot(&[]).unwrap();

    world.release_asset(first).unwrap();
    world.tick();
    assert_eq!(world.assets().holds_of(first), 1, "the second load keeps it");

    world.release_asset(second).unwrap();
    assert!(!world.assets().is_held(first));
    let again = world.load_image("textures/checker.png").unwrap();
    assert_eq!(again, first, "not gone yet, so the same id, held again");
    world.tick();
    assert!(world.assets().image(again).is_ok());

    world.release_asset(again).unwrap();
    assert!(
        matches!(world.release_asset(again), Err(AbyssError::AssetReleased(id)) if id == again)
    );

    // Stop: as many loads as when the game started.
    world.restore(&mut snapshot).unwrap();
    drop(snapshot);
    world.tick();
    assert_eq!(world.assets().holds_of(first), 2);
}

/// What a material file loads for itself - its image - is the material's, and adds no load of a
/// caller's: one load of the image, one release, and it is the material's alone.
#[test]
fn what_a_material_file_loads_is_not_a_callers_load() {
    let mut world = with_files("material-file-holds");
    let root = std::env::temp_dir().join("abyss-lifetime-material-file-holds");
    std::fs::create_dir_all(root.join("materials")).unwrap();
    std::fs::write(
        root.join("materials").join("checked.mat"),
        r#"{ "abyssMaterial": 1, "shader": "standard", "textures": { "base_color": "textures/checker.png" } }"#,
    )
    .unwrap();

    let image = world.load_image("textures/checker.png").unwrap();
    let material = world.load_material("materials/checked.mat").unwrap();
    assert_eq!(world.assets().holds_of(material), 1);
    assert_eq!(world.assets().holds_of(image), 1, "the material file's load is not counted");
}

/// A material let go of that an entity is drawn with stays, id and all, until the entity goes.
///
/// The case a script copying a material for one entity relies on: copy, put it on, let go - and
/// the surface lasts exactly as long as the entity.
#[test]
fn a_released_material_an_entity_is_drawn_with_stays_until_the_entity_goes() {
    let mut world = assets();
    let material = world.create_material(&colored(1.0, 0.0, 0.0)).unwrap();
    let entity = drawn_with(&mut world, material);

    world.release_asset(material).unwrap();
    world.tick();
    world.update_bevy().unwrap();

    // Still there, and still everything an id is: an inspector can show it, a script change it.
    assert_eq!(world.material_of(entity), Some(material));
    assert_eq!(world.material_spec(material).unwrap(), colored(1.0, 0.0, 0.0));
    world.update_material(material, &colored(0.0, 1.0, 0.0)).unwrap();
    assert!(!world.assets().is_held(material), "kept by the entity, not by the world");

    world.bevy_world_mut().despawn(entity);
    world.tick();

    assert!(matches!(world.release_asset(material), Err(AbyssError::AssetReleased(_))));
    assert!(matches!(world.material_spec(material), Err(AbyssError::AssetReleased(_))));
}

/// An image a material uses is held by the material, the same way.
#[test]
fn a_released_image_a_material_uses_stays_while_the_material_does() {
    let mut world = assets();
    let image = world.create_image(1, 1, &[255, 0, 0, 255], ImageColor::Srgb).unwrap();
    let material = world
        .create_material(&MaterialSpec { base_color_texture: image, ..Default::default() })
        .unwrap();

    world.release_asset(image).unwrap();
    world.tick();
    assert!(world.assets().image(image).is_ok(), "the material still holds it");

    world.release_asset(material).unwrap();
    world.tick();
    assert!(world.assets().material(material).is_err(), "nothing held the material");

    // Bevy drops the material on its next frame, and the material's handle to the image with it,
    // so the image goes at the edge after that: a link of the chain a frame.
    world.tick();
    assert!(world.assets().image(image).is_ok(), "the material is still in Bevy's hands");

    world.update_bevy().unwrap();
    world.tick();
    assert!(matches!(world.assets().image(image), Err(AbyssError::AssetReleased(_))));
}

/// Letting go twice is refused, and so is a number the world never gave out - told apart.
#[test]
fn releasing_twice_is_refused_and_a_number_never_given_is_not_found() {
    let mut world = assets();
    let material = world.create_material(&MaterialSpec::default()).unwrap();
    let _keeps = drawn_with(&mut world, material);

    world.release_asset(material).unwrap();

    // Twice while it is still there is the same mistake as once it has gone.
    assert!(matches!(world.release_asset(material), Err(AbyssError::AssetReleased(_))));

    let never = AssetKind::Material.first() + 999;
    assert!(
        matches!(world.release_asset(never), Err(AbyssError::AssetNotFound(id)) if id == never)
    );
    assert!(matches!(world.release_asset(NO_ASSET), Err(AbyssError::AssetNotFound(_))));
    assert!(matches!(world.release_asset(7), Err(AbyssError::AssetNotFound(7))), "no kind is zero");
}

/// An id is never given out again: a number kept from before cannot come to name another asset.
#[test]
fn an_id_is_never_given_out_again() {
    let mut world = assets();
    let first = world.create_material(&MaterialSpec::default()).unwrap();

    world.release_asset(first).unwrap();
    world.tick();

    let second = world.create_material(&MaterialSpec::default()).unwrap();

    assert_ne!(second, first);
    assert!(matches!(world.material_spec(first), Err(AbyssError::AssetReleased(_))));
    assert!(world.material_spec(second).is_ok());
}

/// A copy is a material of its own: changing it leaves the original, and everything drawn with
/// the original, as they were.
#[test]
fn a_copy_is_a_material_of_its_own() {
    let mut world = assets();
    let original = world.create_material(&colored(1.0, 0.0, 0.0)).unwrap();
    let shared = drawn_with(&mut world, original);

    let copy = world.copy_material(original).unwrap();
    assert_ne!(copy, original);
    assert_eq!(world.material_spec(copy).unwrap(), colored(1.0, 0.0, 0.0), "starts as it was");

    let materials = world.bevy_world().resource::<Assets<StandardMaterial>>();
    let drawn = materials.get(&world.assets().material(copy).unwrap()).unwrap();
    assert_eq!(
        drawn.base_color,
        bevy_color::Color::linear_rgba(1.0, 0.0, 0.0, 1.0),
        "drawn as it was"
    );

    world.update_material(copy, &colored(0.0, 0.0, 1.0)).unwrap();

    assert_eq!(world.material_spec(original).unwrap(), colored(1.0, 0.0, 0.0));
    assert_eq!(world.material_of(shared), Some(original));

    // What Bevy draws, not only what the engine says.
    let materials = world.bevy_world().resource::<Assets<StandardMaterial>>();
    let drawn = |id| materials.get(&world.assets().material(id).unwrap()).unwrap().base_color;
    assert_eq!(drawn(original), bevy_color::Color::linear_rgba(1.0, 0.0, 0.0, 1.0));
    assert_eq!(drawn(copy), bevy_color::Color::linear_rgba(0.0, 0.0, 1.0, 1.0));
}

/// A copy keeps its original's textures without copying them.
#[test]
fn a_copy_shares_its_original_s_textures() {
    let mut world = assets();
    let image = world.create_image(1, 1, &[0, 0, 255, 255], ImageColor::Srgb).unwrap();
    let original = world
        .create_material(&MaterialSpec { base_color_texture: image, ..Default::default() })
        .unwrap();

    let copy = world.copy_material(original).unwrap();

    assert_eq!(world.material_spec(copy).unwrap().base_color_texture, image);
    assert_eq!(world.assets().image_count(), 1, "a copy costs a material and not a texture");
}

/// A copy of a file's material made before the file arrives becomes what the file says when it
/// does, carries the file's path until it is changed - and changing it leaves the file's own.
#[test]
fn a_copy_of_a_file_s_material_waits_for_the_file_and_keeps_its_path_until_changed() {
    let mut world = with_files("copy");
    let original = world.load_material(SURFACE).unwrap();
    let copy = world.copy_material(original).unwrap();

    assert_eq!(world.asset_path(copy).unwrap(), SURFACE, "the file's until it is changed");

    let root = std::env::temp_dir().join("abyss-lifetime-copy");
    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    wait_for(&mut world, original, AssetState::Loaded);
    assert_eq!(world.asset_state(copy).unwrap(), AssetState::Loaded);

    let file = world.material_spec(original).unwrap();
    assert_eq!(world.material_spec(copy).unwrap(), file);

    // What Bevy draws the copy with is what the file says, not the placeholder it was copied from.
    let materials = world.bevy_world().resource::<Assets<StandardMaterial>>();
    let drawn = materials.get(&world.assets().material(copy).unwrap()).unwrap();
    assert!((drawn.perceptual_roughness - file.perceptual_roughness).abs() < 1e-6);
    assert!(drawn.base_color_texture.is_some(), "with the file's checkerboard");

    world.update_material(copy, &colored(0.0, 0.0, 1.0)).unwrap();

    assert_eq!(world.asset_path(copy).unwrap(), "", "the caller's now");
    assert_eq!(world.asset_path(original).unwrap(), SURFACE);
    assert_eq!(
        world.load_material(SURFACE).unwrap(),
        original,
        "the file still loads as the original"
    );
}

/// A file let go of and gone is read again by the next load of it, under a new id.
#[test]
fn a_file_let_go_of_and_gone_loads_again_as_a_new_id() {
    let mut world = with_files("again");
    let image = world.load_image("textures/checker.png").unwrap();
    wait_for(&mut world, image, AssetState::Loaded);

    world.release_asset(image).unwrap();
    world.tick();
    assert_eq!(world.asset_state(image).unwrap(), AssetState::Unloaded);

    let again = world.load_image("textures/checker.png").unwrap();

    assert_ne!(again, image);
    assert_eq!(world.asset_path(again).unwrap(), "textures/checker.png");
    wait_for(&mut world, again, AssetState::Loaded);
}

/// A file's image given new pixels stops being the file's, and the file loads afresh.
#[test]
fn a_file_s_image_given_new_pixels_is_the_file_s_no_longer() {
    let mut world = with_files("pixels");
    let image = world.load_image("textures/checker.png").unwrap();

    assert!(
        matches!(
            world.update_image(image, 1, 1, &[0, 0, 0, 255]),
            Err(AbyssError::AssetNotReady(_))
        ),
        "a file still on its way would land on top of the new pixels"
    );

    wait_for(&mut world, image, AssetState::Loaded);
    world.update_image(image, 1, 1, &[0, 0, 0, 255]).unwrap();

    assert_eq!(world.asset_path(image).unwrap(), "");
    assert_ne!(world.load_image("textures/checker.png").unwrap(), image);
}

/// An image made from pixels is told how to be drawn: point-filtered and clamped, with mipmaps of
/// its pixels down to one texel, each the average in light of the two by two above it, weighted by
/// how much of each shows - a white and a black make a light grey, not 128, and a clear blue gives
/// a red beside it nothing. Made again of every pixels it is given after, as many levels as asked;
/// and a filter there is none of, an id that names no image and a file's image are refused.
#[test]
fn an_image_made_from_pixels_is_told_how_to_be_drawn() {
    use bevy_image::{ImageAddressMode, ImageFilterMode, ImageSampler};
    use bevy_render::render_resource::TextureUsages;

    let (white, black, red, clear) =
        ([255, 255, 255, 255], [0, 0, 0, 255], [255, 0, 0, 255], [0, 0, 255, 0]);
    let pixels: Vec<u8> = [white, black, red, clear, white, black, red, clear].concat();

    let mut world = assets();
    let image = world.create_image(4, 2, &pixels, ImageColor::Srgb).unwrap();
    let every = ImageSampling { filter: 1, wrap: 1, aniso: 0, mip_levels: 0 };
    world.set_image_sampling(image, every).unwrap();

    let handle = world.assets().image(image).unwrap();
    let drawn = |world: &AbyssWorld| {
        world.bevy_world().resource::<Assets<Image>>().get(&handle).unwrap().clone()
    };
    let now = drawn(&world);
    assert_eq!(now.texture_descriptor.mip_level_count, 3, "4 by 2, 2 by 1, 1 by 1");
    assert_eq!(
        now.texture_descriptor.usage,
        TextureUsages::TEXTURE_BINDING,
        "made again whole when changed"
    );
    let ImageSampler::Descriptor(sampler) = &now.sampler else { panic!("a sampler of its own") };
    assert_eq!(sampler.mag_filter, ImageFilterMode::Nearest);
    assert_eq!(sampler.min_filter, ImageFilterMode::Nearest);
    assert_eq!(sampler.address_mode_u, ImageAddressMode::ClampToEdge);

    let data = now.data.unwrap();
    assert_eq!(&data[..32], &pixels[..], "its own level as it was");
    // Half white and half black is half the light, which sRGB writes as 188.
    assert_eq!(&data[32..36], &[188, 188, 188, 255]);
    // The clear blue counts for nothing in the color, half in how much shows.
    assert_eq!(&data[36..40], &[255, 0, 0, 128]);
    // The last: grey shown whole and red half shown, averaged as light weighted by alpha.
    let encode = |light: f32| (1.055 * light.powf(1.0 / 2.4) - 0.055) * 255.0;
    let wanted = [encode(2.0 / 3.0), encode(1.0 / 3.0), encode(1.0 / 3.0), 0.75 * 255.0];
    for (got, want) in data[40..44].iter().zip(wanted) {
        assert!((f32::from(*got) - want).abs() <= 1.0, "{:?} against {wanted:?}", &data[40..44]);
    }

    // New pixels are drawn as it was told, their own mipmaps made.
    world.update_image(image, 4, 2, &[255; 32]).unwrap();
    let again = drawn(&world);
    assert_eq!(again.texture_descriptor.mip_level_count, 3);
    assert_eq!(&again.data.unwrap()[32..], &[255; 12][..]);
    assert!(
        matches!(&again.sampler, ImageSampler::Descriptor(kept) if kept.mag_filter == ImageFilterMode::Nearest)
    );

    // As many levels as asked, and none past one texel.
    world.set_image_sampling(image, ImageSampling { mip_levels: 2, ..every }).unwrap();
    assert_eq!(drawn(&world).texture_descriptor.mip_level_count, 2);
    world.set_image_sampling(image, ImageSampling { mip_levels: 1, ..every }).unwrap();
    let one = drawn(&world);
    assert_eq!((one.texture_descriptor.mip_level_count, one.data.unwrap().len()), (1, 32));

    assert!(matches!(
        world.set_image_sampling(image, ImageSampling { filter: 9, ..every }),
        Err(AbyssError::InvalidImportSettings(_))
    ));
    assert!(world.set_image_sampling(12_345, every).is_err());

    let mut files = with_files("sampling");
    let file = files.load_image("textures/checker.png").unwrap();
    wait_for(&mut files, file, AssetState::Loaded);
    assert!(matches!(files.set_image_sampling(file, every), Err(AbyssError::InvalidImage(_))));
}

/// An image's pixels are read back: as they were made, a file's as it was read, and an image given
/// new pixels keeps how it was drawn: a file's own sampler, which new pixels must not replace.
#[test]
fn an_image_s_pixels_are_read_back() {
    let mut world = assets();
    let made = [9, 8, 7, 255, 1, 2, 3, 4];
    let image = world.create_image(2, 1, &made, ImageColor::Srgb).unwrap();
    assert_eq!(world.image_pixels(image).unwrap(), (2, 1, made.to_vec()));

    let mut files = with_files("readback");
    let file = files.load_image("textures/checker.png").unwrap();
    assert!(matches!(files.image_pixels(file), Err(AbyssError::AssetNotReady(_))));
    wait_for(&mut files, file, AssetState::Loaded);

    let (width, height, pixels) = files.image_pixels(file).unwrap();
    let decoded = image::load_from_memory(CHECKER).unwrap().into_rgba8();
    assert_eq!((width, height), decoded.dimensions());
    assert_eq!(pixels, decoded.into_raw());

    let handle = files.assets().image(file).unwrap();
    let sampler = |world: &AbyssWorld| {
        world.bevy_world().resource::<Assets<Image>>().get(&handle).unwrap().sampler.clone()
    };
    let before = sampler(&files);
    files.update_image(file, 1, 1, &[0, 0, 0, 255]).unwrap();
    assert_eq!(format!("{:?}", sampler(&files)), format!("{before:?}"), "drawn as it was");
}

/// A primitive let go of and asked for again before it goes is kept for good again, not dropped
/// at the frame's edge from under whoever asked.
#[test]
fn a_primitive_asked_for_again_before_it_goes_is_kept() {
    let mut world = assets();
    let cube = world.mesh_by_name("Cube").unwrap();

    world.release_asset(cube).unwrap();
    assert_eq!(world.mesh_by_name("Cube"), Some(cube), "the same one, not yet gone");

    world.tick();

    assert!(world.assets().is_held(cube));
    assert!(world.assets().mesh(cube).is_ok());
}

/// A command gives an entity a material and leaves its mesh alone.
#[test]
fn a_command_gives_an_entity_a_material_and_keeps_its_mesh() {
    let mut world = assets();
    let mesh = world.mesh_by_name("Cube").unwrap();
    let shared = world.create_material(&MaterialSpec::default()).unwrap();
    let own = world.copy_material(shared).unwrap();

    let transform = world.engine_component("Transform").unwrap().id;
    let entity = world.spawn_batch(&[transform], 1).unwrap()[0];

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&shared.to_ne_bytes());
    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id, one mesh id and one material id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&own.to_ne_bytes());
    let headers = [CommandHeader { kind: 7, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id and one material id.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    assert_eq!(outcome.added, 1);
    assert_eq!(world.mesh_of(entity), Some((mesh, own)));
}

/// A material given in a command recorded beside its release is the entity's to keep.
///
/// The order a script writes it in: copy, record it going onto the entity, let go. The release
/// comes before the command is applied, and the frame's edge comes after.
#[test]
fn a_material_released_before_its_command_applies_is_kept_by_the_entity() {
    let mut world = assets();
    let copy = world.create_material(&colored(0.0, 1.0, 0.0)).unwrap();
    let transform = world.engine_component("Transform").unwrap().id;
    let entity = world.spawn_batch(&[transform], 1).unwrap()[0];

    world.release_asset(copy).unwrap();

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&copy.to_ne_bytes());
    let headers = [CommandHeader { kind: 7, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id and one material id.
    unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();

    world.tick();

    assert_eq!(world.material_of(entity), Some(copy));
    assert_eq!(world.material_spec(copy).unwrap(), colored(0.0, 1.0, 0.0));
}

/// A truncated material payload is refused before anything applies.
#[test]
fn a_truncated_set_material_payload_is_rejected() {
    let mut world = assets();
    let data = 0u64.to_ne_bytes().to_vec();
    let headers = [CommandHeader { kind: 7, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: `data` is readable for its own length, which is what `apply` is told.
    let result = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) };

    assert!(matches!(result, Err(AbyssError::CommandOutOfBounds { .. })));
}

/// An image made from pixels holds those pixels, and changing it changes it in place.
#[test]
fn an_image_is_made_from_pixels_and_changed_in_place() {
    let mut world = assets();
    let image =
        world.create_image(2, 1, &[255, 0, 0, 255, 0, 255, 0, 255], ImageColor::Linear).unwrap();
    let handle = world.assets().image(image).unwrap();

    assert_eq!(AssetKind::of(image), Some(AssetKind::Image));
    assert_eq!(
        world.asset_state(image).unwrap(),
        AssetState::NotLoaded,
        "made, not read off a disk"
    );
    assert_eq!(world.asset_path(image).unwrap(), "");

    world.update_image(image, 1, 1, &[1, 2, 3, 4]).unwrap();

    let images = world.bevy_world().resource::<Assets<Image>>();
    let now = images.get(&handle).unwrap();
    assert_eq!(now.data.as_deref(), Some(&[1u8, 2, 3, 4][..]));
    assert_eq!(now.width(), 1, "the size may change");
    assert_eq!(
        now.texture_descriptor.format,
        bevy_render::render_resource::TextureFormat::Rgba8Unorm,
        "linear stays linear"
    );

    // Pixels of the wrong length leave it as it was.
    assert!(matches!(world.update_image(image, 2, 2, &[0; 4]), Err(AbyssError::InvalidImage(_))));
    let images = world.bevy_world().resource::<Assets<Image>>();
    assert_eq!(images.get(&handle).unwrap().data.as_deref(), Some(&[1u8, 2, 3, 4][..]));
}

/// New pixels, or a new way of drawing them, are drawn by every material using the image: each is
/// marked changed, as a material keeps the texture it was bound to until it is, and one that does
/// not use it is left alone: an atlas tile given a new frame eight times a second is drawn as the
/// newest, not the first.
#[test]
fn every_material_using_an_image_draws_its_new_pixels() {
    use bevy_asset::AssetEvent;
    use bevy_ecs::message::Messages;

    let mut world = assets();
    let image = world.create_image(1, 1, &[255, 0, 0, 255], ImageColor::Srgb).unwrap();
    let material = world
        .create_material(&MaterialSpec { base_color_texture: image, ..Default::default() })
        .unwrap();
    let other = world.create_material(&MaterialSpec::default()).unwrap();
    let changed = |world: &mut AbyssWorld| -> Vec<bevy_asset::AssetId<StandardMaterial>> {
        world.update_bevy().unwrap();
        world
            .bevy_world()
            .resource::<Messages<AssetEvent<StandardMaterial>>>()
            .iter_current_update_messages()
            .filter_map(|event| match event {
                AssetEvent::Modified { id } => Some(*id),
                _ => None,
            })
            .collect()
    };
    let id = |world: &AbyssWorld, material| world.assets().material(material).unwrap().id();
    changed(&mut world);

    world.update_image(image, 1, 1, &[0, 0, 255, 255]).unwrap();
    let after_pixels = changed(&mut world);
    assert!(
        after_pixels.contains(&id(&world, material)),
        "the material drawn with it: {after_pixels:?}"
    );
    assert!(!after_pixels.contains(&id(&world, other)), "and not one that is not");

    let every = ImageSampling { filter: 1, wrap: 1, aniso: 0, mip_levels: 0 };
    world.set_image_sampling(image, every).unwrap();
    assert!(changed(&mut world).contains(&id(&world, material)), "a new way of drawing it too");
}

/// Putting a snapshot back holds exactly what the world held when it was taken.
///
/// What Stop does: an asset the game made and kept is let go of, and goes once nothing holds it;
/// one of the scene's the game let go of is held again.
#[test]
fn stop_holds_what_play_started_with() {
    let mut world = assets();
    let scene = world.create_material(&colored(1.0, 1.0, 1.0)).unwrap();
    let entity = drawn_with(&mut world, scene);

    let mut snapshot = world.snapshot(&[]).unwrap();

    // While the game plays: it gives the entity a copy, and lets go of the scene's material.
    let copy = world.copy_material(scene).unwrap();
    let handle = world.assets().material(copy).unwrap();
    world.bevy_world_mut().entity_mut(entity).insert(MeshMaterial3d(handle));
    world.release_asset(scene).unwrap();
    world.tick();
    assert!(world.assets().material(scene).is_ok(), "the snapshot keeps it while the game plays");

    world.restore(&mut snapshot).unwrap();
    drop(snapshot);
    world.tick();

    assert_eq!(world.material_of(entity), Some(scene), "the entity is as it was");
    assert!(world.assets().is_held(scene), "held again");
    assert!(matches!(world.assets().material(copy), Err(AbyssError::AssetReleased(_))));
}

/// An engine primitive first asked for while a game played, let go of on Stop, is made again
/// the next time it is asked for rather than named by an id that has gone.
#[test]
fn a_primitive_let_go_of_on_stop_is_made_again() {
    let mut world = assets();
    let mut snapshot = world.snapshot(&[]).unwrap();

    let cube = world.mesh_by_name("Cube").unwrap();

    world.restore(&mut snapshot).unwrap();
    drop(snapshot);
    world.tick();

    let again = world.mesh_by_name("Cube").unwrap();
    assert_ne!(again, cube, "the first went with Stop");
    assert!(world.assets().mesh(again).is_ok());
    assert_eq!(world.mesh_name(again), Some("Cube"));
}

/// A mesh given with no material keeps the material the entity has, or none; a mesh of none
/// leaves a `Mesh3d` holding nothing; and what an entity carries is read with or without a
/// material, a mesh the engine did not make read as none.
#[test]
fn a_mesh_changes_alone_and_is_read_without_a_material() {
    let mut world = assets();
    let cube = world.mesh_by_name("Cube").unwrap();
    let sphere = world.mesh_by_name("Sphere").unwrap();
    let material = world.create_material(&colored(1.0, 0.0, 0.0)).unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id();
    assert_eq!(world.mesh_carried(entity), None);

    let give = |world: &mut AbyssWorld, mesh: u64, material: u64| {
        let registry = world.take_asset_registry();
        let given = super::attach_meshes(
            world.bevy_world_mut(),
            &registry,
            &[entity],
            &[mesh],
            &[material],
        );
        world.restore_asset_registry(registry);
        given
    };
    assert_eq!(give(&mut world, cube, NO_ASSET).unwrap(), 1);
    assert_eq!(world.mesh_carried(entity), Some(cube));
    assert_eq!(world.material_of(entity), None, "none given, none kept");
    assert!(world.bevy_world().get::<bevy_camera::visibility::Visibility>(entity).is_some());

    give(&mut world, cube, material).unwrap();
    give(&mut world, sphere, NO_ASSET).unwrap();
    assert_eq!(world.mesh_of(entity), Some((sphere, material)), "its material kept");

    give(&mut world, NO_ASSET, NO_ASSET).unwrap();
    assert_eq!(world.mesh_carried(entity), Some(NO_ASSET), "a Mesh3d holding nothing");
    assert_eq!(world.material_of(entity), Some(material));
    assert!(world.mesh_of(entity).is_none());

    // An empty mesh with a material given is the material, and the mesh still empty.
    let other = world.create_material(&colored(0.0, 1.0, 0.0)).unwrap();
    give(&mut world, NO_ASSET, other).unwrap();
    assert_eq!(
        (world.mesh_carried(entity), world.material_of(entity)),
        (Some(NO_ASSET), Some(other))
    );

    // An id naming no mesh is refused, and nothing is given.
    assert!(give(&mut world, u64::MAX, NO_ASSET).is_err());
    assert_eq!(world.mesh_carried(entity), Some(NO_ASSET));
}
