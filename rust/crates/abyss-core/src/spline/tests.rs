use bevy_ecs::schedule::Schedule;
use bevy_math::Quat;

use super::*;
use crate::world::{AbyssWorld, WorldSetup};

/// A spline through `knots`, each a knot of `mode` at its place.
fn through(mode: KnotMode, places: &[[f32; 3]], closed: bool) -> Spline {
    Spline {
        knots: places
            .iter()
            .map(|&at| SplineKnot { mode, ..SplineKnot::at(Vec3::from_array(at)) })
            .collect(),
        closed,
    }
}

/// Whether two points are within a thousandth of a unit of each other.
fn near(a: Vec3, b: Vec3) -> bool {
    a.distance(b) < 1e-3
}

/// Two Auto knots alone make a straight path, read by its length from end to end and stopped at
/// both ends.
#[test]
fn two_auto_knots_make_a_straight_path() {
    let spline = through(KnotMode::Auto, &[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0]], false);
    let table = SplineTable::new(&spline, &Affine3A::IDENTITY);

    assert!((table.length() - 4.0).abs() < 1e-4, "{}", table.length());
    let at = table.at(1.0, &Affine3A::IDENTITY);
    assert!(near(at.position, Vec3::new(1.0, 0.0, 0.0)), "{at:?}");
    assert!(near(at.direction, Vec3::X), "{at:?}");
    assert!(near(table.at(-3.0, &Affine3A::IDENTITY).position, Vec3::ZERO), "stopped at its start");
    assert!(
        near(table.at(9.0, &Affine3A::IDENTITY).position, Vec3::new(4.0, 0.0, 0.0)),
        "and its end"
    );
}

/// Corner knots make straight pieces between them, each going its own way from its very start,
/// where the curve's own speed is nothing.
#[test]
fn corner_knots_make_straight_pieces() {
    let spline =
        through(KnotMode::Corner, &[[0.0, 0.0, 0.0], [2.0, 0.0, 0.0], [2.0, 2.0, 0.0]], false);
    let table = SplineTable::new(&spline, &Affine3A::IDENTITY);

    assert!((table.length() - 4.0).abs() < 1e-4, "{}", table.length());
    let start = table.at(0.0, &Affine3A::IDENTITY);
    assert!(near(start.direction, Vec3::X), "{start:?}");
    let up = table.at(3.0, &Affine3A::IDENTITY);
    assert!(near(up.position, Vec3::new(2.0, 1.0, 0.0)), "{up:?}");
    assert!(near(up.direction, Vec3::Y), "{up:?}");
}

/// An Auto knot's handles lie along the line from the knot before it to the knot after, each a
/// third as long as the way to its side's knot; an open end's aims at its neighbor's handle.
#[test]
fn auto_handles_follow_their_neighbors() {
    let knots =
        through(KnotMode::Auto, &[[0.0, 0.0, 0.0], [2.0, 2.0, 0.0], [6.0, 0.0, 0.0]], false).knots;
    let handles = handles_of(&knots, false);

    let way = Vec3::X;
    let (before, after) = (Vec3::new(2.0, 2.0, 0.0).length(), Vec3::new(4.0, -2.0, 0.0).length());
    assert!(near(handles[1].0, -way * before / 3.0), "{handles:?}");
    assert!(near(handles[1].1, way * after / 3.0), "{handles:?}");

    let aim = (knots[1].position + handles[1].0).normalize();
    assert!(near(handles[0].1, aim * before / 3.0), "{handles:?}");
    let back = (knots[1].position + handles[1].1 - knots[2].position).normalize();
    assert!(near(handles[2].0, back * after / 3.0), "{handles:?}");
}

/// A Mirrored knot curves by its Out handle and that handle's opposite, whatever its In handle
/// holds; a Broken one by both as they are; a Corner one by none.
#[test]
fn mirrored_broken_and_corner_handles() {
    let out = Vec3::new(1.0, 0.5, 0.0);
    let held = Vec3::new(0.0, 3.0, 0.0);
    let knot = |mode| SplineKnot { position: Vec3::ZERO, mode, handle_in: held, handle_out: out };
    let handles = handles_of(
        &[knot(KnotMode::Mirrored), knot(KnotMode::Broken), knot(KnotMode::Corner)],
        false,
    );

    assert_eq!(handles[0], (-out, out));
    assert_eq!(handles[1], (held, out));
    assert_eq!(handles[2], (Vec3::ZERO, Vec3::ZERO));
}

/// A closed spline goes on from its last knot to its first, and its distances go round.
#[test]
fn a_closed_spline_goes_round() {
    let square = [[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [1.0, 1.0, 0.0], [0.0, 1.0, 0.0]];
    let spline = through(KnotMode::Corner, &square, true);
    let table = SplineTable::new(&spline, &Affine3A::IDENTITY);

    assert!((table.length() - 4.0).abs() < 1e-4, "{}", table.length());
    let at = |distance| table.at(distance, &Affine3A::IDENTITY).position;
    assert!(near(at(3.5), Vec3::new(0.0, 0.5, 0.0)), "back to its first knot");
    assert!(near(at(5.0), at(1.0)), "round again");
    assert!(near(at(-1.0), at(3.0)), "and backward");

    let open = SplineTable::new(&through(KnotMode::Corner, &square, false), &Affine3A::IDENTITY);
    assert!((open.length() - 3.0).abs() < 1e-4, "open, it stops at its last knot");
}

/// Read at even distances, a curved spline's places are evenly spaced, however its knots are.
#[test]
fn even_distances_are_evenly_spaced() {
    let spline = through(
        KnotMode::Auto,
        &[[0.0, 0.0, 0.0], [1.0, 3.0, 0.0], [2.0, 3.2, 0.0], [9.0, 0.0, 0.0]],
        false,
    );
    let table = SplineTable::new(&spline, &Affine3A::IDENTITY);
    let step = table.length() / 200.0;
    let places: Vec<Vec3> = (0..=200)
        .map(|index| table.at(step * index as f32, &Affine3A::IDENTITY).position)
        .collect();

    for pair in places.windows(2) {
        let apart = pair[0].distance(pair[1]);
        assert!((apart - step).abs() < step * 0.01, "{apart} apart where {step} was asked");
    }
}

/// Distances are the world's: a spline scaled twice as large is twice as long. Its table fits its
/// entity however the entity moves or turns, but not once it is scaled.
#[test]
fn distances_are_the_worlds() {
    let spline = Spline::default();
    let still = Affine3A::IDENTITY;
    let scaled = Affine3A::from_scale(Vec3::splat(2.0));
    let table = SplineTable::new(&spline, &still);

    let twice = SplineTable::new(&spline, &scaled);
    assert!(
        (twice.length() - 2.0 * table.length()).abs() < 1e-3,
        "{} {}",
        twice.length(),
        table.length()
    );
    let moved =
        Affine3A::from_rotation_translation(Quat::from_rotation_z(1.0), Vec3::new(5.0, 6.0, 7.0));
    assert!(table.fits(&spline, &moved), "moved and turned");
    assert!(!table.fits(&spline, &scaled), "scaled");
    let mut other = spline.clone();
    other.knots[1].position.y = 2.0;
    assert!(!table.fits(&other, &still), "another spline");

    let at = table.at(1.0, &moved);
    assert!(near(at.position, moved.transform_point3(table.at(1.0, &still).position)), "{at:?}");
}

/// The distance along a spline nearest a point is where that point's place on it is, in the world.
#[test]
fn nearest_finds_the_distance_along_it() {
    let straight = through(KnotMode::Auto, &[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0]], false);
    let moved = Affine3A::from_translation(Vec3::new(10.0, 0.0, 0.0));
    let table = SplineTable::new(&straight, &moved);
    assert!((table.nearest(Vec3::new(11.5, 3.0, 0.0), &moved) - 1.5).abs() < 1e-3);
    assert!((table.nearest(Vec3::new(-20.0, 0.0, 0.0), &moved)).abs() < 1e-3, "past its start");

    let curved = SplineTable::new(&Spline::default(), &Affine3A::IDENTITY);
    for distance in [0.3, 1.7, 2.9, 4.1] {
        let on = curved.at(distance, &Affine3A::IDENTITY).position;
        let found = curved.nearest(on, &Affine3A::IDENTITY);
        assert!((found - distance).abs() < 0.01, "{found} for {distance}");
    }
}

/// Its shape is its points at even steps of each span, from its first knot to its last, or round
/// to its first again where it is closed; one knot alone is a point.
#[test]
fn its_shape_runs_from_end_to_end() {
    let spline = Spline::default();
    let shape = shape_of(&spline.knots, false, 8);
    assert_eq!(shape.len(), 2 * 8 + 1);
    assert!(near(shape[0], Vec3::ZERO) && near(shape[8], Vec3::new(2.0, 1.0, 0.0)));
    assert!(near(*shape.last().unwrap(), Vec3::new(4.0, 0.0, 0.0)));

    let round = shape_of(&spline.knots, true, 8);
    assert_eq!(round.len(), 3 * 8 + 1);
    assert!(near(*round.last().unwrap(), Vec3::ZERO));

    assert_eq!(shape_of(&spline.knots[..1], false, 8), vec![Vec3::ZERO]);
    let alone = SplineTable::new(
        &Spline { knots: spline.knots[..1].to_vec(), closed: false },
        &Affine3A::IDENTITY,
    );
    assert_eq!((alone.length(), alone.at(3.0, &Affine3A::IDENTITY)), (0.0, SplinePoint::default()));
}

/// The world keeps each spline's table while nothing changes it, makes it again when its knots or
/// its entity's scale change, and forgets it when the spline goes.
#[test]
fn tables_are_kept_until_they_no_longer_fit() {
    let mut world = World::new();
    world.init_resource::<SplineTables>();
    let mut schedule = Schedule::default();
    schedule.add_systems(refresh);
    let entity = world.spawn((Spline::default(), GlobalTransform::IDENTITY)).id();
    let kept =
        |world: &World| world.resource::<SplineTables>().0.get(&entity).map(SplineTable::length);

    schedule.run(&mut world);
    let first = kept(&world).unwrap();
    let tables = world.resource::<SplineTables>();
    let spline = world.get::<Spline>(entity).unwrap();
    assert!(matches!(tables.of(entity, spline, &Affine3A::IDENTITY), Cow::Borrowed(_)), "kept");
    assert!(matches!(
        tables.of(entity, spline, &Affine3A::from_scale(Vec3::splat(3.0))),
        Cow::Owned(_)
    ));

    world.get_mut::<Spline>(entity).unwrap().knots[2].position.x = 8.0;
    schedule.run(&mut world);
    assert!(kept(&world).unwrap() > first + 3.0, "made again");

    *world.get_mut::<GlobalTransform>(entity).unwrap() =
        GlobalTransform::from_scale(Vec3::splat(0.5));
    let before = kept(&world).unwrap();
    schedule.run(&mut world);
    assert!((kept(&world).unwrap() - before / 2.0).abs() < 1e-3, "scaled");

    world.entity_mut(entity).remove::<Spline>();
    schedule.run(&mut world);
    assert_eq!(kept(&world), None, "forgotten");
}

/// A Spline's knots are a choice, which a scene keeps whole, and game code sets and reads them;
/// what it reads along one follows its knots at once, before any frame.
#[test]
fn its_knots_are_a_choice_and_code_sets_them() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (component, ..) = world.component_lookup("Spline").unwrap();
    let entity = world
        .bevy_world_mut()
        .spawn(through(KnotMode::Auto, &[[0.0; 3], [2.0, 0.0, 0.0]], false))
        .id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld| {
        let read = world.read_choices(bits, component).unwrap();
        let (_, json) = read.into_iter().find(|(path, _)| path == "knots").unwrap();
        serde_json::from_str::<serde_json::Value>(&json).unwrap()
    };
    assert_eq!(
        read(&world)[1],
        serde_json::json!({"position": [2.0, 0.0, 0.0], "mode": "Auto", "handle_in": [0.0, 0.0, 0.0], "handle_out": [0.0, 0.0, 0.0]})
    );
    assert!((world.spline_length(bits).unwrap() - 2.0).abs() < 1e-4);

    world
        .write_choice(
            bits,
            component,
            "knots",
            r#"[{"position":[0,0,0],"mode":"Corner","handle_in":[0,0,0],"handle_out":[0,0,0]},{"position":[0,3,0],"mode":"Broken","handle_in":[1,0,0],"handle_out":[0,0,0]}]"#,
        )
        .unwrap();
    let knots = world.spline_knots(bits).unwrap();
    assert_eq!(
        (knots.len(), knots[1].mode, knots[1].handle_in),
        (2, KnotMode::Broken as u32, [1.0, 0.0, 0.0])
    );

    let corner = KnotData { mode: KnotMode::Corner as u32, ..KnotData::default() };
    let far = KnotData { position: [0.0, 0.0, 5.0], ..corner };
    world.set_spline_knots(bits, &[corner, far]).unwrap();
    assert_eq!(read(&world)[1]["mode"], serde_json::json!("Corner"));
    assert!((world.spline_length(bits).unwrap() - 5.0).abs() < 1e-4, "read along at once");
    let at = world.spline_at(bits, 2.0).unwrap();
    assert!(near(at.position, Vec3::new(0.0, 0.0, 2.0)) && near(at.direction, Vec3::Z), "{at:?}");
    assert!((world.spline_nearest(bits, [1.0, 1.0, 4.0]).unwrap() - 4.0).abs() < 1e-3);

    assert!(matches!(
        world.set_spline_knots(bits, &[KnotData { mode: 9, ..corner }]),
        Err(AbyssError::UnknownKnotMode(9))
    ));
    let bare = world.bevy_world_mut().spawn_empty().id().to_bits();
    assert!(matches!(
        world.set_spline_knots(bare, &[]),
        Err(AbyssError::ComponentNotPresent { .. })
    ));
    assert!(matches!(world.spline_at(bare, 0.0), Err(AbyssError::ComponentNotPresent { .. })));
    assert!(world.spline_knots(bare).unwrap().is_empty());
}

/// The Scene panel marks a Spline where its entity is, and not one that is hidden.
#[test]
fn the_scene_panel_marks_a_spline() {
    use bevy_camera::visibility::Visibility;

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let place = Transform::from_xyz(1.0, 2.0, 0.0);
    let shown =
        world.bevy_world_mut().spawn((Spline::default(), place, GlobalTransform::from(place))).id();
    let hidden = world
        .bevy_world_mut()
        .spawn((Spline::default(), place, GlobalTransform::from(place), Visibility::Hidden))
        .id();

    let markers = crate::gizmo::scene_markers(world.bevy_world_mut());
    let marked = markers.iter().find(|marker| marker.entity == shown.to_bits()).unwrap();
    assert_eq!((marked.kind, marked.position), (crate::gizmo::MARKER_SPLINE, [1.0, 2.0, 0.0]));
    assert!(markers.iter().all(|marker| marker.entity != hidden.to_bits()));
}

/// A world made as the editor's draws each shown spline's curve with its gizmos, where its entity
/// is and faint while it is not selected, and not a hidden one's.
#[cfg(feature = "editor")]
#[test]
fn the_scene_view_draws_a_shown_spline_s_curve() {
    use bevy_camera::visibility::Visibility;

    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let straight = through(KnotMode::Auto, &[[0.0, 0.0, 0.0], [4.0, 0.0, 0.0]], false);
    world.bevy_world_mut().spawn((straight.clone(), Transform::from_xyz(1.0, 2.0, 0.0)));
    world.bevy_world_mut().spawn((
        straight,
        Transform::from_xyz(0.0, 9.0, 0.0),
        Visibility::Hidden,
    ));
    assert!(world.update_bevy().unwrap());

    let drawn = world.game_gizmos().unwrap();
    assert!(!drawn.is_empty(), "drawn");
    let ends: Vec<[f32; 3]> = drawn.iter().flat_map(|line| [line.from, line.to]).collect();
    assert!(ends.iter().all(|end| (end[1] - 2.0).abs() < 1e-4), "the shown one alone: {ends:?}");
    let reach = |pick: fn(f32, f32) -> f32| ends.iter().map(|end| end[0]).reduce(pick).unwrap();
    assert!((reach(f32::min) - 1.0).abs() < 1e-4 && (reach(f32::max) - 5.0).abs() < 1e-4);
    assert!(drawn.iter().all(|line| (line.from_color[3] - 0.45).abs() < 1e-3), "faint");
}
