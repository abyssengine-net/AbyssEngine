//! Blend shapes' tests: a node carrying the list given Bevy's weights and its parts the reference
//! to them, the list copied into them as it changes and the weights a clip plays back into it, and
//! a shape found, set and read by its name at and under an entity.

use bevy_asset::{Assets, Handle, RenderAssetUsages};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_mesh::morph::{MeshMorphWeights, MorphAttributes, MorphWeights};
use bevy_mesh::{Mesh, Mesh3d, PrimitiveTopology};

use super::*;
use crate::layout::{DeclaredField, FieldKind};
use crate::world::{AbyssWorld, WorldSetup};

/// A world that keeps meshes, with the list registered as C# registers it.
fn world(name: &str) -> (AbyssWorld, u32) {
    let root = std::env::temp_dir().join(format!("abyss-shapes-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).unwrap();
    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    let weight = DeclaredField { name: "Weight".into(), offset: 0, kind: FieldKind::F32, count: 1 };
    let list = world.register_list(LIST, ITEM, 4, &[weight]).unwrap();
    (world, list)
}

/// A triangle with a shape for each of `names`.
fn shaped(world: &mut AbyssWorld, names: &[&str]) -> Handle<Mesh> {
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, vec![[0.0f32, 0.0, 0.0]; 3]);
    mesh.set_morph_targets(vec![MorphAttributes::default(); 3 * names.len()]);
    mesh.set_morph_target_names(names.iter().map(|&name| name.to_owned()).collect());
    world.bevy_world_mut().resource_mut::<Assets<Mesh>>().add(mesh)
}

/// An entity drawing `mesh` and carrying the list, holding `weights`.
fn node(world: &mut AbyssWorld, list: u32, mesh: Option<Handle<Mesh>>, weights: &[f32]) -> Entity {
    let mut spawned = world.bevy_world_mut().spawn_empty();
    if let Some(mesh) = mesh {
        spawned.insert(Mesh3d(mesh));
    }
    let entity = spawned.id();
    assert!(world.add_component(entity.to_bits(), list).unwrap());
    write(world, list, entity, weights);
    entity
}

fn write(world: &mut AbyssWorld, list: u32, entity: Entity, weights: &[f32]) {
    world.resize_list(entity.to_bits(), list, weights.len() as u32).unwrap();
    let bytes: Vec<u8> = weights.iter().flat_map(|weight| weight.to_ne_bytes()).collect();
    world.write_list(entity.to_bits(), list, 0, &bytes).unwrap();
}

fn held(world: &AbyssWorld, list: u32, entity: Entity) -> Vec<f32> {
    weights_of(world.bevy_world(), entity, ComponentId::new(list as usize))
}

fn drawn(world: &AbyssWorld, entity: Entity) -> Vec<f32> {
    world.bevy_world().get::<MorphWeights>(entity).unwrap().weights().to_vec()
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// A node drawing a mesh with shapes is given Bevy's weights from its list, as many as the mesh has
/// shapes, and the reference to them; a child drawing a part of its mesh the reference as well,
/// and one moved out from under it loses it.
#[test]
fn a_node_and_its_parts_are_drawn_with_its_list() {
    let (mut world, list) = world("linked");
    let face = shaped(&mut world, &["Smile", "Blink", "Frown"]);
    let node = node(&mut world, list, Some(face.clone()), &[0.25, 0.5]);
    let part = world.bevy_world_mut().spawn((Mesh3d(face), ChildOf(node))).id();
    frame(&mut world);

    assert_eq!(drawn(&world, node), [0.25, 0.5, 0.0], "as many as the mesh has shapes");
    for entity in [node, part] {
        assert!(matches!(
            world.bevy_world().get::<MeshMorphWeights>(entity),
            Some(MeshMorphWeights::Reference(to)) if *to == node
        ));
    }

    let elsewhere = world.bevy_world_mut().spawn_empty().id();
    world.bevy_world_mut().entity_mut(part).insert(ChildOf(elsewhere));
    frame(&mut world);
    assert!(world.bevy_world().get::<MeshMorphWeights>(part).is_none());
}

/// A list changed is drawn the frame after; weights a clip plays are copied back into the list,
/// which is then not taken for a change and copied over them again.
#[test]
fn a_list_is_pushed_and_a_clips_weights_pulled_back() {
    let (mut world, list) = world("pushed");
    let face = shaped(&mut world, &["Smile", "Blink"]);
    let node = node(&mut world, list, Some(face), &[0.0, 0.0]);
    frame(&mut world);

    write(&mut world, list, node, &[1.0, 0.75]);
    frame(&mut world);
    assert_eq!(drawn(&world, node), [1.0, 0.75]);

    // As a clip writes them, between the two.
    world.bevy_world_mut().get_mut::<MorphWeights>(node).unwrap().weights_mut()[1] = 0.125;
    frame(&mut world);
    assert_eq!(held(&world, list, node), [1.0, 0.125], "the clip's, read back");
    frame(&mut world);
    assert_eq!(drawn(&world, node), [1.0, 0.125], "and not pushed over as a change");
}

/// A shape is found by its name at the place a key says where the mesh's shape there has that
/// name, and by the name where another is there; on every node at and under the entity, each at
/// its own place; set, the lists grow to hold it, and it is read back.
#[test]
fn a_shape_is_found_set_and_read_by_its_name_under_a_root() {
    let (mut world, list) = world("found");
    let face = shaped(&mut world, &["Smile", "Blink"]);
    let teeth = shaped(&mut world, &["Blink", "Smile"]);
    let root = world.bevy_world_mut().spawn_empty().id();
    let head = node(&mut world, list, Some(face), &[]);
    let jaw = node(&mut world, list, Some(teeth), &[]);
    world.bevy_world_mut().entity_mut(head).insert(ChildOf(root));
    world.bevy_world_mut().entity_mut(jaw).insert(ChildOf(head));
    frame(&mut world);

    let bevy = world.bevy_world();
    assert_eq!(find(bevy, root, "Smile", Some(0)).unwrap(), [(head, 0), (jaw, 1)]);
    assert_eq!(find(bevy, root, "Smile", None).unwrap(), [(head, 0), (jaw, 1)]);
    assert_eq!(find(bevy, jaw, "Smile", Some(0)).unwrap(), [(jaw, 1)], "under the entity only");
    assert!(find(bevy, root, "Grin", None).unwrap().is_empty());

    assert_eq!(set(world.bevy_world_mut(), root, "Smile", Some(0), 0.5).unwrap(), 2);
    assert_eq!(held(&world, list, head), [0.5]);
    assert_eq!(held(&world, list, jaw), [0.0, 0.5], "grown to hold it");
    assert_eq!(get(world.bevy_world(), jaw, "Smile", Some(0)).unwrap(), Some(0.5));
    assert_eq!(get(world.bevy_world(), root, "Grin", None).unwrap(), None);
    frame(&mut world);
    assert_eq!(drawn(&world, jaw), [0.0, 0.5]);

    assert_eq!(
        names_of(world.bevy_world(), jaw).unwrap().names().collect::<Vec<_>>(),
        ["Blink", "Smile"]
    );
}

/// A clip's curve whose field is `BlendShapes.<name>` sets that shape's weight on the mesh at or
/// under what it writes on, a shape's name dots and all; a field of anything else is the curves'.
#[test]
fn a_curve_sets_a_shape_by_its_name() {
    let (mut world, list) = world("curve");
    let face = shaped(&mut world, &["Smile", "mouth.open"]);
    let node = node(&mut world, list, Some(face), &[0.0, 0.0]);
    frame(&mut world);

    assert_eq!(shape_of("BlendShapes.mouth.open"), Some("mouth.open"));
    assert_eq!(shape_of("BlendShapes."), None);
    assert_eq!(shape_of("Transform.translation.x"), None);

    let bevy = world.bevy_world_mut();
    assert!(write_curve(bevy, node, "BlendShapes.mouth.open", 0.75));
    assert!(!write_curve(bevy, node, "Transform.translation.x", 1.0));
    assert_eq!(held(&world, list, node), [0.0, 0.75]);
    frame(&mut world);
    assert_eq!(drawn(&world, node), [0.0, 0.75], "drawn the frame it is set");
}

/// The Animation window's playhead shows a clip's weights in what is drawn alone: the list stays as
/// a scene saves it, a frame does not push it over what is shown, and letting go draws the list
/// again.
#[test]
fn a_pose_shows_a_clips_weights_without_changing_the_list() {
    use crate::model::animation::{ClipCurve, CurveKey, KeyEase, LengthUnit};

    let (mut world, list) = world("pose");
    let face = shaped(&mut world, &["Smile", "Blink"]);
    let node = node(&mut world, list, Some(face), &[0.25, 0.0]);
    world.bevy_world_mut().entity_mut(node).insert(bevy_ecs::name::Name::new("Face"));
    let animator = world.bevy_world_mut().spawn_empty().id();
    world.bevy_world_mut().entity_mut(node).insert(ChildOf(animator));
    frame(&mut world);

    let clip = bevy_asset::AssetId::<bevy_animation::AnimationClip>::Uuid {
        uuid: bevy_asset::uuid::Uuid::from_u128(0x5ba1e),
    };
    let key = |time, value| CurveKey { time, value, ease: KeyEase::Curve };
    let curve = ClipCurve {
        path: vec!["Face".into()],
        field: "BlendShapes.Blink".into(),
        unit: LengthUnit::Px,
        smooth: false,
        keys: vec![key(0.0, 0.0), key(1.0, 1.0)],
    };
    world
        .bevy_world_mut()
        .resource_mut::<crate::animation::ClipCurves>()
        .0
        .insert(clip, vec![curve].into());

    assert!(pose(world.bevy_world_mut(), animator, clip, 0.5).unwrap());
    frame(&mut world);
    assert_eq!(drawn(&world, node), [0.25, 0.5]);
    assert_eq!(held(&world, list, node), [0.25, 0.0], "the list as a scene saves it");

    end_pose(world.bevy_world_mut(), animator);
    frame(&mut world);
    assert_eq!(drawn(&world, node), [0.25, 0.0]);
    let none = bevy_asset::AssetId::Uuid { uuid: bevy_asset::uuid::Uuid::from_u128(1) };
    assert!(!pose(world.bevy_world_mut(), animator, none, 0.5).unwrap());
}

/// ufbx's weights of a channel's frames at `weight`, as `ufbxi_update_blend_channel` works them out
/// (ufbx 0.11.5, `ufbx/ufbx.c:23302-23345`): each frame's, by the frames sorted by weight, `None`
/// standing for the mesh itself at 0, which the file's frames leave out.
fn ufbx_weights(frames: &[f32], weight: f32) -> Vec<f32> {
    let mut effective = vec![0.0; frames.len()];
    let last_negative = frames.iter().rposition(|&frame| frame < 0.0);
    let at = |key: Option<usize>| key.map_or(0.0, |key| frames[key]);
    let (mut prev, mut next): (Option<usize>, Option<usize>) = (None, None);
    if weight > 0.0 {
        if let Some(negative) = last_negative {
            prev = Some(negative);
        }
        let first_positive = last_negative.map_or(0, |negative| negative + 1);
        for (key, &frame) in frames.iter().enumerate().skip(first_positive) {
            prev = next;
            next = Some(key);
            if frame > weight {
                break;
            }
        }
    } else {
        let first_positive = last_negative.map_or(0, |negative| negative + 1);
        if first_positive < frames.len() {
            prev = Some(first_positive);
        }
        for key in (0..first_positive).rev() {
            prev = next;
            next = Some(key);
            if frames[key] < weight {
                break;
            }
        }
    }
    let delta = at(next) - at(prev);
    if delta != 0.0 {
        let along = (weight - at(prev)) / delta;
        if let Some(prev) = prev {
            effective[prev] = 1.0 - along;
        }
        if let Some(next) = next {
            effective[next] = along;
        }
    }
    effective
}

/// A shape of in-betweens is drawn at every weight as ufbx draws it: its targets, the changes from
/// one frame to the next, added by the weights [`Targets::spread`] gives them come to the frames
/// ufbx adds by its weights, between frames, on past the last and back past 0 where one side has
/// none; and [`Targets::gather`] makes the weight again of what it spread.
#[test]
fn a_shape_of_in_betweens_is_drawn_as_ufbx_draws_it() {
    // A frame's shape: one number of its own, so a sum tells each apart.
    let shape_at = |frame: f32| frame * 10.0 + if frame < 0.0 { 3.0 } else { 0.0 };
    for frames in
        [vec![1.0], vec![-1.0, 1.0], vec![0.5, 1.0], vec![-1.0], vec![-1.0, -0.5, 0.25, 1.0]]
    {
        let order = ordered(frames.iter().copied());
        let names: Vec<String> = order.iter().map(|frame| format!("Smile{FRAME}{frame}")).collect();
        let targets = Targets(&names);
        assert_eq!(targets.names().collect::<Vec<_>>(), ["Smile"], "{frames:?}");
        let segments = segments(&order);
        let changes: Vec<f32> = segments
            .iter()
            .map(|segment| {
                shape_at(segment.to)
                    - if segment.from == 0.0 { 0.0 } else { shape_at(segment.from) }
            })
            .collect();
        for step in -30..=30 {
            let weight = step as f32 / 10.0;
            let ours: f32 = targets
                .spread(&[weight])
                .iter()
                .zip(&changes)
                .map(|(target, change)| target * change)
                .sum();
            let theirs: f32 = ufbx_weights(&frames, weight)
                .iter()
                .zip(&frames)
                .map(|(key, &frame)| key * shape_at(frame))
                .sum();
            assert!(
                (ours - theirs).abs() < 1e-3,
                "{frames:?} at {weight}: {ours} against ufbx's {theirs}"
            );
            let again = targets.gather(&targets.spread(&[weight]));
            assert!((again[0] - weight).abs() < 1e-5, "{frames:?} at {weight}: gathered {again:?}");
        }
    }

    let names: Vec<String> = [
        "Blink".to_owned(),
        format!("Smile{FRAME}1"),
        format!("Smile{FRAME}-1"),
        "Frown".to_owned(),
    ]
    .into();
    let targets = Targets(&names);
    assert_eq!(targets.names().collect::<Vec<_>>(), ["Blink", "Smile", "Frown"]);
    assert_eq!((targets.len(), targets.targets()), (3, 4));
    assert_eq!(targets.spread(&[0.5, -0.25, 1.0]), [0.5, 0.0, 0.25, 1.0]);
    assert_eq!(targets.ranges(), [(0.0, 1.0), (-1.0, 1.0), (0.0, 1.0)]);
}

/// A node whose mesh has a shape of in-betweens holds one weight for it: set by its name to -0.5,
/// its target to -1 is drawn half and its target to 1 not at all; and a clip playing its targets'
/// weights is read back into the list as the shape's one weight.
#[test]
fn a_shape_of_in_betweens_is_one_weight_of_the_list() {
    let (mut world, list) = world("in-betweens");
    let names = [format!("Smile{FRAME}1"), format!("Smile{FRAME}-1"), "Blink".to_owned()];
    let face = shaped(&mut world, &names.iter().map(String::as_str).collect::<Vec<_>>());
    let node = node(&mut world, list, Some(face), &[0.0, 0.0]);
    frame(&mut world);
    assert_eq!(drawn(&world, node), [0.0, 0.0, 0.0]);
    assert_eq!(world.blend_shape_names(node.to_bits()).unwrap(), ["Smile", "Blink"]);
    assert_eq!(world.blend_shape_ranges(node.to_bits()).unwrap(), [(-1.0, 1.0), (0.0, 1.0)]);

    assert_eq!(set(world.bevy_world_mut(), node, "Smile", None, -0.5).unwrap(), 1);
    assert_eq!(set(world.bevy_world_mut(), node, "Blink", None, 1.0).unwrap(), 1);
    frame(&mut world);
    assert_eq!(drawn(&world, node), [0.0, 0.5, 1.0]);
    assert_eq!(held(&world, list, node), [-0.5, 1.0], "not read back as anything else");

    // As a clip writes them: the target to 1 at three quarters.
    world
        .bevy_world_mut()
        .get_mut::<MorphWeights>(node)
        .unwrap()
        .weights_mut()
        .copy_from_slice(&[0.75, 0.0, 1.0]);
    frame(&mut world);
    assert_eq!(held(&world, list, node), [0.75, 1.0]);
    assert_eq!(get(world.bevy_world(), node, "Smile", None).unwrap(), Some(0.75));
}

/// A shape whose frame at 0.3 makes its weight, spread over its targets and gathered again, come
/// back a step of a `f32` off: the list, which no clip played, keeps its own weight to the bit, so
/// an instance of a prefab holding it is no override of it.
#[test]
fn a_list_no_clip_played_keeps_its_weights_to_the_bit() {
    let names = [format!("Smile{FRAME}0.3"), format!("Smile{FRAME}1")];
    let targets = Targets(&names);
    let off = (1..1000)
        .map(|step| step as f32 / 997.0)
        .find(|&weight| targets.gather(&targets.spread(&[weight]))[0] != weight)
        .expect("a weight a gather does not give back exactly");

    let (mut world, list) = world("to-the-bit");
    let face = shaped(&mut world, &names.iter().map(String::as_str).collect::<Vec<_>>());
    let node = node(&mut world, list, Some(face), &[off]);
    frame(&mut world);
    frame(&mut world);
    assert_eq!(held(&world, list, node), [off]);

    write(&mut world, list, node, &[off * 0.5]);
    frame(&mut world);
    frame(&mut world);
    assert_eq!(held(&world, list, node), [off * 0.5], "pushed and kept");
}
