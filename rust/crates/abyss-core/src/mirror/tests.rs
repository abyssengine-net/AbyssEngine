use bevy_app::{App, Update};
use bevy_asset::Handle;
use bevy_asset::UntypedAssetId;
use bevy_color::Color;
use bevy_ecs::change_detection::{DetectChanges as _, Tick};
use bevy_ecs::world::{Mut, World};
use bevy_math::Vec3;
use bevy_pbr::RenderMaterialInstance;

use super::*;

/// The materials of Bevy's own kind that Bevy extracts on a frame.
type Extracted = ExtractedAssets<MeshMaterial3d<SurfaceMaterial>>;

/// A world following which meshes their transforms mirror, and nothing else: no renderer.
fn followed() -> App {
    let mut app = App::new();
    app.init_resource::<Mirrored<SurfaceMaterial>>();
    app.add_systems(Update, follow::<SurfaceMaterial>);
    app
}

/// A mesh drawn where `scale` puts it, with Bevy's default material.
fn put(app: &mut App, scale: Vec3) -> Entity {
    app.world_mut()
        .spawn((
            Mesh3d(Handle::default()),
            MeshMaterial3d::<SurfaceMaterial>(Handle::default()),
            GlobalTransform::from_scale(scale),
        ))
        .id()
}

/// When an entity's material was last marked changed.
fn marked(app: &App, entity: Entity) -> Tick {
    app.world().entity(entity).get_ref::<MeshMaterial3d<SurfaceMaterial>>().unwrap().last_changed()
}

fn is_mirrored(app: &App, entity: Entity) -> bool {
    app.world().resource::<Mirrored<SurfaceMaterial>>().entities.contains(&entity)
}

/// The copy culls the face the material culls the other of, and none where it culls none; the rest
/// is the material's, whether vertex colors tint it among them.
#[test]
fn a_copy_culls_the_other_face() {
    for (cull, copied) in
        [(Some(Face::Back), Some(Face::Front)), (Some(Face::Front), Some(Face::Back)), (None, None)]
    {
        let red = Color::srgb(1.0, 0.0, 0.0);
        let material = StandardMaterial { base_color: red, cull_mode: cull, ..Default::default() };
        let copy = crate::surface::surface(material, true).mirrored();
        assert_eq!(copy.base.cull_mode, copied, "{cull:?}");
        assert_eq!(copy.base.base_color, red);
        assert!(copy.extension.vertex_colors);
    }

    let material = ShaderMaterial::new(Handle::default(), &crate::shading::ShaderLayout::default());
    assert!(!material.mirrored, "as a material starts");
    assert!(material.mirrored().mirrored);
}

/// A mesh is mirrored where its transform's determinant is negative: a negative scale on one axis
/// or on all three, not on two.
#[test]
fn a_mesh_is_mirrored_by_a_negative_scale_on_one_axis_or_all_three() {
    let mut app = followed();
    let plain = put(&mut app, Vec3::ONE);
    let one = put(&mut app, Vec3::new(-1.0, 1.0, 1.0));
    let two = put(&mut app, Vec3::new(-1.0, -1.0, 1.0));
    let three = put(&mut app, Vec3::NEG_ONE);
    app.update();

    let found: Vec<bool> = [plain, one, two, three].map(|entity| is_mirrored(&app, entity)).into();
    assert_eq!(found, [false, true, false, true]);
}

/// A mesh that starts or stops being mirrored has its material marked changed, so Bevy takes it
/// again; one that moves and stays as it was is not.
#[test]
fn a_mesh_that_starts_or_stops_being_mirrored_has_its_material_marked() {
    let mut app = followed();
    let mesh = put(&mut app, Vec3::ONE);
    app.update();
    let before = marked(&app, mesh);

    let world = app.world_mut();
    *world.get_mut::<GlobalTransform>(mesh).unwrap() =
        GlobalTransform::from_scale(Vec3::splat(2.0));
    app.update();
    assert_eq!(marked(&app, mesh), before, "still not mirrored");

    let world = app.world_mut();
    *world.get_mut::<GlobalTransform>(mesh).unwrap() =
        GlobalTransform::from_scale(Vec3::new(1.0, 1.0, -2.0));
    app.update();
    assert!(is_mirrored(&app, mesh));
    let mirrored = marked(&app, mesh);
    assert_ne!(mirrored, before, "mirrored");

    app.update();
    assert_eq!(marked(&app, mesh), mirrored, "not again on a frame nothing moved");

    let world = app.world_mut();
    *world.get_mut::<GlobalTransform>(mesh).unwrap() = GlobalTransform::IDENTITY;
    app.update();
    assert!(!is_mirrored(&app, mesh));
    assert_ne!(marked(&app, mesh), mirrored, "not mirrored any more");
}

/// A mesh that loses its material or its mesh, or is gone, is mirrored no more; one given them back
/// is again.
#[test]
fn a_mesh_that_loses_what_draws_it_is_let_go() {
    let mut app = followed();
    let mirror = Vec3::new(-1.0, 1.0, 1.0);
    let [unmade, unmeshed, gone] = [(); 3].map(|()| put(&mut app, mirror));
    app.update();

    let world = app.world_mut();
    world.entity_mut(unmade).remove::<MeshMaterial3d<SurfaceMaterial>>();
    world.entity_mut(unmeshed).remove::<Mesh3d>();
    world.entity_mut(gone).despawn();
    app.update();
    for entity in [unmade, unmeshed, gone] {
        assert!(!is_mirrored(&app, entity), "{entity}");
    }

    app.world_mut().entity_mut(unmeshed).insert(Mesh3d(Handle::default()));
    app.update();
    assert!(is_mirrored(&app, unmeshed), "given its mesh back");
}

/// A render world whose main world draws `material` with each of `entities`, all mirrored, each
/// with the material Bevy noted it is drawn with.
fn rendering(material: &Handle<SurfaceMaterial>, entities: usize) -> (World, Vec<Entity>) {
    let mut main = World::new();
    main.init_resource::<Mirrored<SurfaceMaterial>>();
    let drawn: Vec<Entity> =
        (0..entities).map(|_| main.spawn(MeshMaterial3d(material.clone())).id()).collect();
    main.resource_mut::<Mirrored<SurfaceMaterial>>().entities.extend(drawn.iter().copied());

    let mut render = World::new();
    render.init_resource::<Copies<SurfaceMaterial>>();
    render.init_resource::<Extracted>();
    let mut instances = RenderMaterialInstances::default();
    for &entity in &drawn {
        let noted = RenderMaterialInstance {
            asset_id: material.id().untyped(),
            last_change_tick: Tick::new(0),
        };
        instances.instances.insert(MainEntity::from(entity), noted);
    }
    render.insert_resource(instances);
    let mut held = bevy_render::MainWorld::default();
    *held = main;
    render.insert_resource(held);
    (render, drawn)
}

fn main_world(render: &mut World) -> &mut World {
    render.resource_mut::<bevy_render::MainWorld>().into_inner()
}

/// A frame's materials, which Bevy extracts after clearing what it extracted the frame before.
fn extracted(render: &mut World) -> Mut<'_, Extracted> {
    let mut extracted = render.resource_mut::<Extracted>();
    extracted.extracted.clear();
    extracted.removed.clear();
    extracted.modified.clear();
    extracted.added.clear();
    extracted
}

/// The material Bevy draws `entity` with.
fn drawn_with(render: &World, entity: Entity) -> UntypedAssetId {
    render.resource::<RenderMaterialInstances>().instances[&MainEntity::from(entity)].asset_id
}

fn red() -> SurfaceMaterial {
    let red = StandardMaterial { base_color: Color::srgb(1.0, 0.0, 0.0), ..Default::default() };
    crate::surface::surface(red, false)
}

/// Mirrored meshes drawing one material are drawn with one copy of it, culling the other face,
/// extracted as a material Bevy adds; made again, mirrored, whenever Bevy extracts the material
/// again; and let go once no mirrored mesh draws it.
#[test]
fn mirrored_meshes_are_drawn_with_one_copy_of_their_material() {
    let mut assets = Assets::<SurfaceMaterial>::default();
    let material = assets.add(red());
    let (mut render, drawn) = rendering(&material, 2);
    main_world(&mut render).insert_resource(assets);
    let copy = render.register_system(copy::<SurfaceMaterial>);

    extracted(&mut render);
    render.run_system(copy).unwrap();
    let found = render.resource::<Extracted>();
    let [(id, made)] = found.extracted.as_slice() else {
        panic!("one copy: {:?}", found.extracted.len());
    };
    let id = *id;
    assert_ne!(id, material.id());
    assert_eq!(
        (made.base.cull_mode, made.base.base_color),
        (Some(Face::Front), red().base.base_color)
    );
    assert!(found.added.contains(&id));
    for &entity in &drawn {
        assert_eq!(drawn_with(&render, entity), id.untyped(), "{entity}");
    }

    extracted(&mut render);
    render.run_system(copy).unwrap();
    assert!(render.resource::<Extracted>().extracted.is_empty(), "made once");

    // Changed in the world, which Bevy extracts again.
    let mut blue = red();
    blue.base.base_color = Color::srgb(0.0, 0.0, 1.0);
    let mut again = extracted(&mut render);
    again.extracted.push((material.id(), blue.clone()));
    again.added.insert(material.id());
    again.modified.insert(material.id());
    render.run_system(copy).unwrap();
    let found = render.resource::<Extracted>();
    let made = found.extracted.iter().find(|(made, _)| *made == id).expect("made again");
    assert_eq!(
        (made.1.base.cull_mode, made.1.base.base_color),
        (Some(Face::Front), blue.base.base_color)
    );
    assert!(found.added.contains(&id) && found.modified.contains(&id));

    // One mirrored no more is drawn with the material, which Bevy notes when its material is
    // marked; the copy stays for the other.
    let main = main_world(&mut render);
    main.resource_mut::<Mirrored<SurfaceMaterial>>().entities.remove(&drawn[0]);
    extracted(&mut render);
    render.run_system(copy).unwrap();
    assert!(render.resource::<Extracted>().removed.is_empty(), "still drawn");

    let main = main_world(&mut render);
    main.resource_mut::<Mirrored<SurfaceMaterial>>().entities.clear();
    extracted(&mut render);
    render.run_system(copy).unwrap();
    let found = render.resource::<Extracted>();
    assert!(found.removed.contains(&id), "let go");
    assert!(render.resource::<Copies<SurfaceMaterial>>().of.is_empty());
}

/// A material still loading has its copy made once it is in the world; and a material that is gone
/// takes its copy with it.
#[test]
fn a_copy_is_made_once_its_material_is_there_and_goes_with_it() {
    let assets = Assets::<SurfaceMaterial>::default();
    let material = assets.reserve_handle();
    let (mut render, drawn) = rendering(&material, 1);
    main_world(&mut render).insert_resource(assets);
    let copy = render.register_system(copy::<SurfaceMaterial>);

    extracted(&mut render);
    render.run_system(copy).unwrap();
    assert!(render.resource::<Extracted>().extracted.is_empty(), "nothing to copy yet");
    assert_eq!(drawn_with(&render, drawn[0]), material.id().untyped());

    let main = main_world(&mut render);
    main.resource_mut::<Assets<SurfaceMaterial>>().insert(&material, red()).unwrap();
    extracted(&mut render);
    render.run_system(copy).unwrap();
    let found = render.resource::<Extracted>();
    let [(id, _)] = found.extracted.as_slice() else {
        panic!("one copy: {:?}", found.extracted.len());
    };
    let id = *id;
    assert_eq!(drawn_with(&render, drawn[0]), id.untyped());

    extracted(&mut render).removed.insert(material.id());
    render.run_system(copy).unwrap();
    assert!(render.resource::<Extracted>().removed.contains(&id));
}
