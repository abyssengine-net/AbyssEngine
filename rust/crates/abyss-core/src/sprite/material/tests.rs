//! A sprite's material: drawn with it in place of Bevy's own, kept as its file, given by code.

use bevy_asset::{AssetEvent, Assets, Handle};
use bevy_ecs::message::Messages;
use bevy_ecs::system::RunSystemOnce;
use bevy_image::{Image, TextureAtlasLayout};
use bevy_sprite_render::{MeshMaterial2d, SpriteMeshMaterial};

use super::*;
use crate::command::{CommandHeader, apply};
use crate::shading::layout;
use crate::shading::sprite::ShadedSprite;
use crate::world::{AbyssWorld, WorldSetup};

/// A sprite's shader: a flash amount at binding 20.
const FLASH: &str = "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;

struct Params {
    @default(0) flash: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(20) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(params.flash);
}
";

/// A mesh's shader, which draws no sprite.
const GLOW: &str = "import bevy_pbr::render::forward_io::VertexOutput;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(1.0);
}
";

/// A world drawing sprites with their materials as one that renders does, without the renderer:
/// the assets, and what takes Bevy's own material away.
fn drawing() -> World {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<TextureAtlasLayout>>();
    world.init_resource::<Assets<ShaderMaterial>>();
    world.init_resource::<Assets<ShadedSprite>>();
    world.init_resource::<Assets<SpriteMeshMaterial>>();
    world.init_resource::<Messages<AssetEvent<ShaderMaterial>>>();
    world.init_resource::<Shaded>();
    world.add_observer(drop_plain);
    world
}

/// A material running [`FLASH`], as a material file running it starts.
fn flash(world: &mut World) -> Handle<ShaderMaterial> {
    let material = ShaderMaterial::new(Handle::default(), &layout::read(FLASH).unwrap());
    world.resource_mut::<Assets<ShaderMaterial>>().add(material)
}

/// What Bevy does to a sprite as it is made or changed: gives it a material of its own.
fn given_bevys_own(world: &mut World, entity: Entity) {
    let sprite = world.get::<Sprite>(entity).unwrap().clone();
    let own = world
        .resource_mut::<Assets<SpriteMeshMaterial>>()
        .add(SpriteMeshMaterial::from_sprite(sprite));
    world.entity_mut(entity).insert(MeshMaterial2d(own));
    world.flush();
}

/// What a sprite is drawn with: with its material, if it is, and whether with Bevy's own.
fn drawn_with(world: &World, entity: Entity) -> (Option<Handle<ShadedSprite>>, bool) {
    (
        world.get::<MeshMaterial2d<ShadedSprite>>(entity).map(|drawn| drawn.0.clone()),
        world.get::<MeshMaterial2d<SpriteMeshMaterial>>(entity).is_some(),
    )
}

/// A sprite naming a material is drawn with it, its image Bevy's way, in place of Bevy's own, which
/// is taken away again when Bevy gives it once more; sprites alike share what they are drawn with,
/// and a sprite flipped does not; one with none is drawn as Bevy draws it. The material changed,
/// the sprites drawn with it are too; taken away, the sprite is drawn as Bevy draws it again; and
/// one naming a material not there yet is drawn as Bevy draws it until it is.
#[test]
fn a_sprite_with_a_material_is_drawn_with_it_in_place_of_bevys_own() {
    let mut world = drawing();
    let flash = flash(&mut world);
    let image = world.resource_mut::<Assets<Image>>().reserve_handle();
    let spawn = |world: &mut World, flip_x: bool, material: &Handle<ShaderMaterial>| {
        let sprite = Sprite { image: image.clone(), flip_x, ..Sprite::default() };
        let entity = world.spawn((sprite, SpriteShading { material: material.clone() })).id();
        given_bevys_own(world, entity);
        entity
    };
    let one = spawn(&mut world, false, &flash);
    let alike = spawn(&mut world, false, &flash);
    let flipped = spawn(&mut world, true, &flash);
    let plain = spawn(&mut world, false, &Handle::default());
    world.run_system_once(shade).unwrap();

    let (drawn, own) = drawn_with(&world, one);
    let drawn = drawn.expect("drawn with its material");
    assert!(!own, "Bevy's own taken away");
    assert_eq!(drawn_with(&world, alike).0, Some(drawn.clone()), "shared by sprites alike");
    assert_ne!(drawn_with(&world, flipped).0, Some(drawn.clone()));
    assert_eq!(drawn_with(&world, plain), (None, true));
    let made = world.resource::<Assets<ShadedSprite>>().get(&drawn).unwrap();
    assert_eq!(made.base.image, image);
    assert!(!made.base.flip_x);

    given_bevys_own(&mut world, one);
    assert_eq!(drawn_with(&world, one), (Some(drawn.clone()), false), "taken away again");

    let param = layout::read(FLASH).unwrap().param("flash").unwrap().clone();
    world
        .resource_mut::<Assets<ShaderMaterial>>()
        .get_mut(&flash)
        .unwrap()
        .write(&param, &[1.0f32.to_bits()]);
    world.write_message(AssetEvent::Modified { id: flash.id() });
    world.run_system_once(follow).unwrap();
    let made = world.resource::<Assets<ShadedSprite>>().get(&drawn).unwrap();
    assert_eq!(made.extension.values[0].x, 1.0f32.to_bits(), "the material's value now");

    world.get_mut::<SpriteShading>(one).unwrap().material = Handle::default();
    world.run_system_once(shade).unwrap();
    assert_eq!(drawn_with(&world, one), (None, true));
    assert_eq!(drawn_with(&world, alike).0, Some(drawn), "the other kept");

    let later = world.resource_mut::<Assets<ShaderMaterial>>().reserve_handle();
    let waiting = spawn(&mut world, false, &later);
    world.run_system_once(shade).unwrap();
    assert_eq!(drawn_with(&world, waiting), (None, true), "as Bevy draws it, meanwhile");
    let material = ShaderMaterial::new(Handle::default(), &layout::read(FLASH).unwrap());
    world.resource_mut::<Assets<ShaderMaterial>>().insert(later.id(), material).unwrap();
    world.write_message(AssetEvent::Added { id: later.id() });
    world.run_system_once(follow).unwrap();
    world.run_system_once(shade).unwrap();
    assert!(drawn_with(&world, waiting).0.is_some(), "drawn with it once it is there");
}

/// A Tiled sprite drawn with a material measures its tiles in world units, as one drawn without:
/// the part of what it is drawn with that is Bevy's own is scaled.
#[test]
fn a_tiled_sprite_drawn_with_a_material_measures_in_world_units() {
    use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat};
    use bevy_sprite::SpriteImageMode;

    let mut world = drawing();
    world.init_resource::<crate::sprite::sheet::SpriteSheets>();
    let flash = flash(&mut world);
    let image = world.resource_mut::<Assets<Image>>().add(Image::new_fill(
        Extent3d { width: 64, height: 64, depth_or_array_layers: 1 },
        TextureDimension::D2,
        &[255, 255, 255, 255],
        TextureFormat::Rgba8Unorm,
        bevy_asset::RenderAssetUsages::default(),
    ));
    let tiled =
        |stretch_value| SpriteImageMode::Tiled { tile_x: true, tile_y: false, stretch_value };
    let sprite = Sprite { image, image_mode: tiled(2.0), ..Sprite::default() };
    let entity = world.spawn((sprite, SpriteShading { material: flash })).id();
    given_bevys_own(&mut world, entity);
    world.run_system_once(shade).unwrap();
    world.run_system_once(crate::sprite::scale_slices).unwrap();

    let drawn = drawn_with(&world, entity).0.unwrap();
    let made = world.resource::<Assets<ShadedSprite>>().get(&drawn).unwrap();
    assert_eq!(made.base.image_mode, tiled(0.02), "a hundred pixels a unit, where nothing says");
    assert_eq!(
        world.get::<Sprite>(entity).unwrap().image_mode,
        tiled(2.0),
        "the sprite's as given"
    );
}

/// A world reading files from a project folder of its own: `assets`, and `shaders` beside it.
fn project(name: &str, shaders: &[(&str, &str)]) -> (AbyssWorld, std::path::PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-sprite-material-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets").join("fx")).expect("a temp directory");
    std::fs::create_dir_all(root.join("shaders")).expect("a temp directory");
    for (file, text) in shaders {
        std::fs::write(root.join("shaders").join(file), text).expect("the fixture");
    }
    let assets = root.join("assets");
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// What the log has said since `mark`.
fn said_since(mark: u64) -> Vec<String> {
    let mut said = Vec::new();
    let mut after = mark;
    while let Some((sequence, message)) =
        crate::log::read_after(after, |entry, _| (entry.sequence, entry.message.clone()))
    {
        said.push(message);
        after = sequence;
    }
    said
}

/// Every sprite carries a material of none; code gives one a sprite's material, which it is then
/// drawn with and said to be, without a word; Bevy's own surface is refused; and a mesh's shader's
/// material is given, said in the log to draw magenta - as a sprite's is on a mesh.
#[test]
fn code_gives_a_sprite_its_material() {
    let (mut world, _root) = project("code", &[("flash.wesl", FLASH), ("glow.wesl", GLOW)]);
    let flash = world.load_shader("flash.wesl").unwrap();
    let glow = world.load_shader("glow.wesl").unwrap();
    let shaded = world.create_shader_material(flash).unwrap();
    let meshes = world.create_shader_material(glow).unwrap();
    let standard = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let hero =
        world.bevy_world_mut().spawn((Sprite::default(), bevy_ecs::name::Name::new("Hero"))).id();
    assert_eq!(world.bevy_world().get::<SpriteShading>(hero), Some(&SpriteShading::default()));
    assert_eq!(world.material_of(hero), None);
    let give = |world: &mut AbyssWorld, entity: Entity, material: u64| {
        let mut data = entity.to_bits().to_ne_bytes().to_vec();
        data.extend_from_slice(&material.to_ne_bytes());
        let headers = [CommandHeader { kind: 7, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: the payload holds one entity id and one material id.
        unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.map(|_| true)
    };

    let quiet = crate::log::latest();
    assert_eq!(give(&mut world, hero, shaded), Ok(true));
    assert_eq!(world.material_of(hero), Some(shaded));
    let shading = world.bevy_world().get::<SpriteShading>(hero).unwrap().material.clone();
    assert_eq!(world.assets().shaded_id(&shading), Some(shaded));
    let said = said_since(quiet);
    assert!(!said.iter().any(|message| message.contains("'Hero' draws it magenta")), "{said:?}");

    assert!(matches!(give(&mut world, hero, standard), Err(AbyssError::InvalidMaterial(_))));
    assert_eq!(world.material_of(hero), Some(shaded), "kept");

    let mark = crate::log::latest();
    assert_eq!(give(&mut world, hero, meshes), Ok(true));
    assert_eq!(world.material_of(hero), Some(meshes));
    let said = said_since(mark);
    assert!(
        said.iter().any(|message| message
            .contains("a mesh's shader, so 'Hero' draws it magenta: a sprite is drawn by a material running a sprite shader")),
        "{said:?}"
    );

    let rock = world.bevy_world_mut().spawn(bevy_ecs::name::Name::new("Rock")).id();
    let mark = crate::log::latest();
    assert_eq!(give(&mut world, rock, shaded), Ok(true));
    let said = said_since(mark);
    assert!(
        said.iter().any(|message| message.contains("a sprite shader, so 'Rock' draws it magenta")),
        "{said:?}"
    );
}

/// A sprite's material is kept among its choices as its file, as a UI element's is: none as it
/// starts, a material file read and found by its path, none again; one running Bevy's own surface
/// is refused; a scene writes it where a load would not give it; and a file rewritten to run Bevy's
/// own surface leaves the sprite none.
#[test]
fn a_sprite_s_material_is_kept_as_its_file() {
    let (mut world, root) = project("choice", &[("flash.wesl", FLASH)]);
    let fx = root.join("assets").join("fx");
    std::fs::write(
        fx.join("flash.mat"),
        r#"{"abyssMaterial": 1, "shader": "shaders/flash.wesl", "values": {"flash": 0.5}}"#,
    )
    .unwrap();
    std::fs::write(fx.join("plain.mat"), r#"{"abyssMaterial": 1, "shader": "standard"}"#).unwrap();
    let hero = world.bevy_world_mut().spawn(Sprite::default()).id();
    let component =
        world.bevy_world().components().component_id::<SpriteShading>().unwrap().index() as u32;
    let bits = hero.to_bits();
    let held = |world: &AbyssWorld| world.read_choices(bits, component).unwrap();
    let listed = world.component_choices(component).unwrap();
    assert_eq!(
        listed.iter().map(|choice| choice.path.as_str()).collect::<Vec<_>>(),
        [MATERIAL_CHOICE]
    );
    let at = listed.iter().position(|choice| choice.path == MATERIAL_CHOICE).unwrap();
    let same = |world: &mut AbyssWorld| {
        world.given(bits, &[component], &[component]).unwrap()[0].choices[at]
    };

    assert_eq!(held(&world), vec![(MATERIAL_CHOICE.to_owned(), "null".to_owned())]);
    assert!(same(&mut world), "none, as a load gives it");

    world.write_choice(bits, component, MATERIAL_CHOICE, r#"{"material":"fx/flash.mat"}"#).unwrap();
    let material = world.material_of(hero).unwrap();
    assert_eq!(world.asset_path(material).unwrap(), "fx/flash.mat");
    let written: serde_json::Value = serde_json::from_str(&held(&world)[0].1).unwrap();
    assert_eq!(written["material"], "fx/flash.mat");
    assert!(!same(&mut world), "a material file, which a load does not give");

    world.write_choice(bits, component, MATERIAL_CHOICE, "null").unwrap();
    assert_eq!(world.material_of(hero), None);
    assert!(matches!(
        world.write_choice(bits, component, MATERIAL_CHOICE, r#"{"material":"fx/plain.mat"}"#),
        Err(AbyssError::InvalidMaterial(_))
    ));
    assert!(matches!(
        world.write_choice(bits, component, MATERIAL_CHOICE, "{}"),
        Err(AbyssError::InvalidChoice(_))
    ));

    world.write_choice(bits, component, MATERIAL_CHOICE, r#"{"material":"fx/flash.mat"}"#).unwrap();
    std::fs::write(fx.join("flash.mat"), r#"{"abyssMaterial": 1, "shader": "standard"}"#).unwrap();
    world.reload_material("fx/flash.mat").unwrap();
    assert_eq!(world.bevy_world().get::<SpriteShading>(hero), Some(&SpriteShading::default()));
    assert_eq!(world.material_of(hero), None);
}
