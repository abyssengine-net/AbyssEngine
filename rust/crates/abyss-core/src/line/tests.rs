use bevy_math::Quat;
use bevy_mesh::VertexAttributeValues;
use bevy_transform::components::{GlobalTransform, Transform};

use super::*;
use crate::particles::trails::{LYING_RIBBON_DRAWING, RIBBON_DRAWING, ROUNDED_RIBBON_DRAWING};
use crate::world::{AbyssWorld, WorldSetup};

/// An entity to draw for, whose lot is its own.
fn entity() -> Entity {
    World::new().spawn_empty().id()
}

/// How many points and triangles `mesh` has.
fn counted(mesh: &Mesh) -> (usize, usize) {
    (mesh.count_vertices(), mesh.indices().map_or(0, |indices| indices.len() / 3))
}

/// Where each point of `mesh` is.
fn positions(mesh: &Mesh) -> Vec<[f32; 3]> {
    match mesh.attribute(Mesh::ATTRIBUTE_POSITION) {
        Some(VertexAttributeValues::Float32x3(positions)) => positions.clone(),
        _ => panic!("positions"),
    }
}

/// How much of what a flat Line through `points`, looping or not, a unit wide, with its corners and ends rounded,
/// stands for - what is within half a unit of its points' path, but near its edge - its triangles
/// leave out, and how much they cover twice or more, each a share of it; and how many places
/// further from its path, past its edge, they cover.
fn coverage(points: &[Vec3], looping: bool) -> (f32, f32, usize) {
    let line = Line {
        points: points.to_vec(),
        looping,
        width: 1.0,
        corner_vertices: 8,
        end_cap_vertices: 16,
        flat: true,
        ..Line::default()
    };
    let mesh = mesh_of(&line, None, entity(), &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    let places = positions(&mesh);
    let Some(bevy_mesh::Indices::U32(indices)) = mesh.indices() else {
        panic!("indices");
    };
    let flat = |at: u32| Vec3::from_array(places[at as usize]).truncate();
    let triangles: Vec<[bevy_math::Vec2; 3]> = indices
        .chunks(3)
        .map(|triangle| [flat(triangle[0]), flat(triangle[1]), flat(triangle[2])])
        .filter(|[a, b, c]| (*b - *a).perp_dot(*c - *a).abs() > 1e-9)
        .collect();
    let path_points: Vec<Vec3> = if looping {
        points.iter().chain(&points[..1]).copied().collect()
    } else {
        points.to_vec()
    };
    let path = |place: bevy_math::Vec2| {
        path_points
            .windows(2)
            .map(|piece| {
                let (from, to) = (piece[0].truncate(), piece[1].truncate());
                let along = (place - from).dot(to - from) / (to - from).length_squared();
                place.distance(from + (to - from) * along.clamp(0.0, 1.0))
            })
            .fold(f32::MAX, f32::min)
    };
    let within = |place: bevy_math::Vec2, [a, b, c]: [bevy_math::Vec2; 3]| {
        let turns = [(a, b), (b, c), (c, a)].map(|(from, to)| (to - from).perp_dot(place - from));
        turns.iter().all(|turn| *turn >= 0.0) || turns.iter().all(|turn| *turn <= 0.0)
    };
    let low = points.iter().fold(Vec3::MAX, |low, point| low.min(*point)).truncate() - 0.6;
    let high = points.iter().fold(Vec3::MIN, |high, point| high.max(*point)).truncate() + 0.6;
    let (mut inside, mut missing, mut twice, mut astray) = (0, 0, 0, 0);
    for row in 0..((high.y - low.y) / 0.01) as usize {
        for column in 0..((high.x - low.x) / 0.01) as usize {
            let place = low + bevy_math::Vec2::new(column as f32, row as f32) * 0.01;
            let from_path = path(place);
            let covered = triangles.iter().filter(|triangle| within(place, **triangle)).count();
            if from_path < 0.48 {
                inside += 1;
                match covered {
                    0 => missing += 1,
                    1 => {}
                    _ => twice += 1,
                }
            } else if from_path > 0.52 && covered > 0 {
                astray += 1;
            }
        }
    }
    (missing as f32 / inside as f32, twice as f32 / inside as f32, astray)
}

/// How much of the XY plane the triangles of flat `mesh` cover, each counted however many times
/// they overlap.
fn drawn_area(mesh: &Mesh) -> f32 {
    let places = positions(mesh);
    let Some(bevy_mesh::Indices::U32(indices)) = mesh.indices() else {
        panic!("indices");
    };
    indices
        .chunks(3)
        .map(|triangle| {
            let [a, b, c] = [triangle[0], triangle[1], triangle[2]]
                .map(|at| Vec3::from_array(places[at as usize]));
            (b - a).cross(c - a).z.abs() / 2.0
        })
        .sum()
}

/// A Line's points are in its entity's space, moved and turned with it; with World Space they are
/// where they are in the world. Each is as wide and of the color Width over Line and Color over Line
/// say for how far along it is, from the first to the last.
#[test]
fn its_points_are_its_entitys_or_the_worlds() {
    let placed = Affine3A::from_scale_rotation_translation(
        Vec3::ONE,
        Quat::from_rotation_z(core::f32::consts::FRAC_PI_2),
        Vec3::new(5.0, 0.0, 0.0),
    );
    let line = Line {
        points: vec![Vec3::ZERO, Vec3::X, Vec3::new(3.0, 0.0, 0.0)],
        width: 2.0,
        width_over_line: ParticleNumber::RandomBetween { min: 0.0, max: 1.0 },
        ..Line::default()
    };
    let ribbon = ribbon_of(&line, None, &placed, 0.5);
    let places: Vec<Vec3> = ribbon.iter().map(|point| point.position).collect();
    assert!(places[1].abs_diff_eq(Vec3::new(5.0, 1.0, 0.0), 1e-5), "{places:?}");
    assert!(ribbon.iter().all(|point| (point.width - 1.0).abs() < 1e-5), "its lot's width");

    let world = Line { world_space: true, ..line.clone() };
    assert_eq!(ribbon_of(&world, None, &placed, 0.5)[1].position, Vec3::X);

    let tapering = Line {
        width_over_line: ParticleNumber::Curve(crate::particles::ParticleCurve {
            keys: vec![
                crate::particles::ParticleKey::at(0.0, 1.0),
                crate::particles::ParticleKey::at(1.0, 0.0),
            ],
        }),
        ..line.clone()
    };
    let widths: Vec<f32> = ribbon_of(&tapering, None, &Affine3A::IDENTITY, 0.5)
        .iter()
        .map(|point| point.width)
        .collect();
    assert!((widths[0] - 2.0).abs() < 1e-5 && widths[2].abs() < 1e-5, "{widths:?}");
    assert!(ribbon_of(&Line { points: vec![Vec3::ZERO], ..line }, None, &placed, 0.5).is_empty());
}

/// Its mesh faces the camera, lies in its entity's XZ plane turned as it is, or is flat; its corners
/// rounded have more pairs where they are, from the piece before to the piece after, and its ends
/// rounded are half discs; closed with Loop, its first point is a corner and it has no ends.
#[test]
fn its_mesh_rounds_its_corners_and_ends_and_closes_with_loop() {
    let bent = Line {
        points: vec![Vec3::ZERO, Vec3::X, Vec3::new(1.0, 1.0, 0.0)],
        width: 1.0,
        ..Line::default()
    };
    let at = |line: &Line| mesh_of(line, None, entity(), &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    assert_eq!(counted(&at(&bent)), (6, 4), "a pair a point, two triangles a piece");
    let drawing = |mesh: &Mesh| match mesh.attribute(crate::particles::draw::DRAWING) {
        Some(VertexAttributeValues::Float32x4(drawn)) => drawn[0],
        _ => panic!("drawing"),
    };
    assert_eq!(drawing(&at(&bent)), [RIBBON_DRAWING, 0.0, 0.0, 0.0]);

    // A corner with two points between its pieces' own: four pairs there, the pieces between them
    // both ways round; and each end three points round, a half disc of five and its middle.
    let rounded = Line { corner_vertices: 2, end_cap_vertices: 3, ..bent.clone() };
    assert_eq!(counted(&at(&rounded)), (2 + 8 + 2 + 12, 2 + 12 + 2 + 8));

    // Turned with its entity, its plane's up goes with it.
    let lying = Line { alignment: RibbonAlignment::Local, ..bent.clone() };
    let turned = Affine3A::from_rotation_x(core::f32::consts::FRAC_PI_2);
    let mesh = mesh_of(&lying, None, entity(), &turned, Vec3::ZERO).unwrap();
    let up = drawing(&mesh);
    assert_eq!(up[0], LYING_RIBBON_DRAWING);
    assert!(Vec3::new(up[1], up[2], up[3]).abs_diff_eq(Vec3::Z, 1e-5), "{up:?}");

    // Flat, an end rounded reaches half its width past its point, along the way it goes.
    let flat = Line {
        points: vec![Vec3::ZERO, Vec3::new(2.0, 0.0, 0.0)],
        end_cap_vertices: 1,
        flat: true,
        ..bent.clone()
    };
    let tips = positions(&at(&flat));
    let reaches = |x: f32| {
        tips.iter().any(|tip| Vec3::from_array(*tip).abs_diff_eq(Vec3::new(x, 0.0, 0.0), 1e-5))
    };
    assert!(reaches(-0.5) && reaches(2.5), "{tips:?}");

    // A square closed: its first point again at its end, and no ends however many points round them.
    let square = Line {
        points: vec![Vec3::ZERO, Vec3::X, Vec3::new(1.0, 1.0, 0.0), Vec3::Y],
        looping: true,
        end_cap_vertices: 4,
        ..bent.clone()
    };
    assert_eq!(counted(&at(&square)), (10, 8));
    let corners = Line { corner_vertices: 1, ..square.clone() };
    assert_eq!(counted(&at(&corners)).0, (3 * 2) + (3 * 3 * 2) + 2, "four corners, the seam too");
    let two = Line { points: vec![Vec3::ZERO, Vec3::X], ..square };
    assert_eq!(counted(&at(&two)), (4 + 14, 2 + 10), "two points close nothing; its ends round");
}

/// Flat, every triangle of it faces a 2D camera - counter-clockwise in the XY plane - its corners
/// rounded turning either way and its ends rounded.
#[test]
fn flat_every_triangle_faces_the_camera() {
    let zigzag = Line {
        points: vec![
            Vec3::ZERO,
            Vec3::new(1.0, 1.0, 0.0),
            Vec3::new(2.0, 0.0, 0.0),
            Vec3::new(3.0, 1.0, 0.0),
        ],
        width: 0.5,
        corner_vertices: 3,
        end_cap_vertices: 3,
        flat: true,
        ..Line::default()
    };
    let mesh = mesh_of(&zigzag, None, entity(), &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    let places = positions(&mesh);
    let Some(bevy_mesh::Indices::U32(indices)) = mesh.indices() else {
        panic!("indices");
    };
    for triangle in indices.chunks(3) {
        let [a, b, c] =
            [triangle[0], triangle[1], triangle[2]].map(|at| Vec3::from_array(places[at as usize]));
        let turning = (b - a).cross(c - a).z;
        assert!(turning >= -1e-6, "{triangle:?} turns clockwise: {turning}");
    }
}

/// Its corners are round however they are seen. Facing the camera, the shader turns each point round
/// one, from across the piece before it toward across the piece after, in the plane facing the
/// camera. Flat, or lying in its entity's plane, they are turned in that plane however far its points
/// stand out of it: a corner folded back as the plane sees it, though not in 3D, is a half disc round
/// its tip, not the few points of a turn over the plane's up all in one step.
#[test]
fn its_corners_are_round_however_they_are_seen() {
    let folded = Line {
        points: vec![Vec3::new(-1.0, 0.0, 1.0), Vec3::ZERO, Vec3::new(-1.0, -0.001, -1.0)],
        width: 1.0,
        corner_vertices: 8,
        ..Line::default()
    };
    let at = |line: &Line| mesh_of(line, None, entity(), &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    let drawn = |mesh: &Mesh| match mesh.attribute(crate::particles::draw::DRAWING) {
        Some(VertexAttributeValues::Float32x4(drawn)) => drawn.clone(),
        _ => panic!("drawing"),
    };
    let moving = |mesh: &Mesh| match mesh.attribute(crate::particles::draw::MOVING) {
        Some(VertexAttributeValues::Float32x3(moving)) => moving.clone(),
        _ => panic!("moving"),
    };

    // Facing the camera: ten pairs round the corner, each said from the first piece's way toward the
    // second's, each as long as its piece has to give - all of it, beside the line's ends - a ninth
    // further round than the one before; its ends' pairs drawn as a ribbon's.
    let facing = at(&folded);
    let drawings = drawn(&facing);
    let ways = moving(&facing);
    let Some(VertexAttributeValues::Float32x2(sides)) =
        facing.attribute(crate::particles::draw::CORNER)
    else {
        panic!("corner");
    };
    let (before, after) =
        (Vec3::new(-1.0, 0.0, 1.0).normalize(), Vec3::new(1.0, 0.001, 1.0).normalize());
    assert_eq!(drawings.len(), 24);
    for (step, pair) in (2..22).collect::<Vec<usize>>().chunks(2).enumerate() {
        for &each in pair {
            let [drawing, x, y, z] = drawings[each];
            assert_eq!(drawing, ROUNDED_RIBBON_DRAWING);
            let reach = 2.0f32.sqrt();
            assert!(Vec3::new(x, y, z).abs_diff_eq(after * reach, 1e-5), "{:?}", drawings[each]);
            let way = Vec3::from_array(ways[each]);
            assert!(way.abs_diff_eq(before * reach, 1e-5), "{:?}", ways[each]);
            assert!((sides[each][1] - step as f32 / 9.0).abs() < 1e-5, "{:?}", sides[each]);
        }
    }
    assert!([0, 1, 22, 23].iter().all(|&end| drawings[end][0] == RIBBON_DRAWING));

    // Flat, turned in the XY plane: round its tip, all but half its width past it, a ninth of a
    // half turn a step.
    let flat = at(&Line { flat: true, ..folded.clone() });
    let tip = positions(&flat).iter().map(|place| place[0]).fold(f32::MIN, f32::max);
    assert!(tip > 0.49 && tip < 0.5 + 1e-5, "{tip}");

    // The short way round: a right angle's corner points only in its two quarters across the turn,
    // so nothing of a line seen through is drawn twice more than it must be.
    let square = Line {
        points: vec![Vec3::ZERO, Vec3::X, Vec3::new(1.0, 1.0, 0.0)],
        flat: true,
        ..folded.clone()
    };
    let corner = &positions(&at(&square))[2..22];
    let across =
        |[x, y, _]: [f32; 3]| (x - 1.0 <= 1e-5 && y >= -1e-5) || (x >= 1.0 - 1e-5 && y <= 1e-5);
    assert!(corner.iter().all(|place| across(*place)), "{corner:?}");

    // Nothing of it is drawn twice: a right angle's triangles cover just what its outline holds - its
    // two pieces, less the square where they meet, and the quarter disc round it, nine steps round.
    let bent = Line {
        points: vec![Vec3::ZERO, Vec3::new(2.0, 0.0, 0.0), Vec3::new(2.0, 2.0, 0.0)],
        flat: true,
        ..folded.clone()
    };
    let rounding = 0.5 * 0.25 * 9.0 * (core::f32::consts::FRAC_PI_2 / 9.0).sin();
    let outline = 2.0 + 2.0 - 0.25 + rounding;
    let covered = drawn_area(&at(&bent));
    assert!((covered - outline).abs() < 1e-4, "{covered} drawn of {outline}");

    // The middle of the corner, where its outer side fans round, takes the middle of its texture
    // across it, as its middle line does: a soft-edged texture is no more see-through there.
    let mesh = at(&bent);
    let Some(VertexAttributeValues::Float32x2(uvs)) = mesh.attribute(Mesh::ATTRIBUTE_UV_0) else {
        panic!("uvs");
    };
    let amid: Vec<f32> = positions(&mesh)
        .iter()
        .zip(uvs)
        .filter(|(place, _)| Vec3::from_array(**place).abs_diff_eq(Vec3::new(2.0, 0.0, 0.0), 1e-5))
        .map(|(_, uv)| uv[1])
        .collect();
    assert!(amid.len() == 8 && amid.iter().all(|across| *across == 0.5), "{amid:?}");

    // Closed with Loop, its seam a corner as the others: a square ring, rounded outside.
    let ring = Line {
        points: vec![
            Vec3::ZERO,
            Vec3::new(2.0, 0.0, 0.0),
            Vec3::new(2.0, 2.0, 0.0),
            Vec3::new(0.0, 2.0, 0.0),
        ],
        looping: true,
        ..bent.clone()
    };
    let outline = 9.0 - 4.0 * (0.25 - rounding) - 1.0;
    let covered = drawn_area(&at(&ring));
    assert!((covered - outline).abs() < 1e-4, "{covered} drawn of {outline}");

    // Uneven pieces - a short newest one, as a Trail's, or a zigzag - lose nothing of their width
    // at their corners, nor does a gentle curve of uneven pieces, nor a hook folded back on a short
    // piece; and only where its pieces cross each other is anything drawn twice, which a gentle
    // curve's never do. Nothing is drawn past its edge: no inner side reaches further along a
    // piece than it has to give, where a hook's would meet the other's past the piece's end.
    let gentle = (0..30)
        .map(|step| {
            let angle = 0.04 * step as f32 + if step % 2 == 1 { 0.03 } else { 0.0 };
            Vec3::new(angle.cos(), angle.sin(), 0.0) * 3.0
        })
        .collect();
    for (shape, crossed) in [
        (vec![Vec3::ZERO, Vec3::X, Vec3::new(2.0, 0.3, 0.0), Vec3::new(2.02, 0.32, 0.0)], 0.02),
        (vec![Vec3::ZERO, Vec3::X, Vec3::new(1.05, 0.3, 0.0), Vec3::new(2.0, 0.4, 0.0)], 0.1),
        (gentle, 0.001),
        (
            vec![
                Vec3::ZERO,
                Vec3::new(2.0, 0.0, 0.0),
                Vec3::new(1.7, 0.1, 0.0),
                Vec3::new(1.7, 2.0, 0.0),
            ],
            1.0,
        ),
    ] {
        let (missing, twice, astray) = coverage(&shape, false);
        assert!(
            missing == 0.0 && twice <= crossed && astray == 0,
            "{shape:?}: {missing} missing, {twice} twice, {astray} astray"
        );
    }

    // Lying in its entity's XZ plane, turned in it: every way round the corner in the plane, some
    // all but across the fold, which put its sides all but half its width past its tip.
    let lying = at(&Line {
        points: vec![Vec3::new(-1.0, 1.0, 0.0), Vec3::ZERO, Vec3::new(-1.0, -1.0, 0.001)],
        alignment: RibbonAlignment::Local,
        ..folded
    });
    let round = &moving(&lying)[2..22];
    assert!(round.iter().all(|way| way[1].abs() < 1e-5), "{round:?}");
    assert!(round.iter().any(|way| way[2].abs() > 0.98), "{round:?}");
    assert!(drawn(&lying).iter().all(|drawing| drawing[0] == LYING_RIBBON_DRAWING));
}

/// Along Spline, it goes along the curve of its entity's Spline in place of its own points:
/// Smoothness points to each span, through each knot, moved with its entity whatever World Space
/// says; 1 point a span at fewest and 64 at most; closed as the Spline is whatever Loop says, a
/// closed one's first point not again at its end, so its seam is a corner as the others and it has
/// no ends. With no Spline it draws nothing.
#[test]
fn along_a_spline_it_goes_along_its_curve() {
    use crate::spline::{KnotMode, Spline, SplineKnot};

    let corner = |x: f32, y: f32| SplineKnot {
        mode: KnotMode::Corner,
        ..SplineKnot::at(Vec3::new(x, y, 0.0))
    };
    let bent =
        Spline { knots: vec![corner(0.0, 0.0), corner(2.0, 0.0), corner(2.0, 2.0)], closed: false };
    let placed = Affine3A::from_rotation_translation(
        Quat::from_rotation_z(core::f32::consts::FRAC_PI_2),
        Vec3::new(5.0, 0.0, 0.0),
    );
    let line = Line {
        points: vec![Vec3::new(9.0, 9.0, 9.0), Vec3::ZERO],
        world_space: true,
        looping: true,
        along_spline: true,
        smoothness: 4,
        ..Line::default()
    };

    let path = path_of(&line, Some(&bent), &placed);
    assert_eq!(path.len(), 2 * 4 + 1, "four points a span and the last knot");
    for (index, knot) in
        [(0, Vec3::ZERO), (4, Vec3::new(2.0, 0.0, 0.0)), (8, Vec3::new(2.0, 2.0, 0.0))]
    {
        let there = placed.transform_point3(knot);
        assert!(path[index].abs_diff_eq(there, 1e-5), "{index}: {:?} for {there:?}", path[index]);
    }
    let on_its_l = |point: &Vec3| {
        let local = placed.inverse().transform_point3(*point);
        local.y.abs() < 1e-5 || (local.x - 2.0).abs() < 1e-5
    };
    assert!(path.iter().all(on_its_l), "straight between Corner knots: {path:?}");
    assert!(!closes(&line, Some(&bent)), "open as its Spline is, whatever Loop says");

    let straight = Line { smoothness: 0, ..line.clone() };
    assert_eq!(path_of(&straight, Some(&bent), &placed).len(), 3, "its knots alone at fewest");
    let finest = Line { smoothness: 1000, ..line.clone() };
    assert_eq!(path_of(&finest, Some(&bent), &placed).len(), 2 * MOST_SMOOTHNESS as usize + 1);
    assert!(path_of(&line, None, &placed).is_empty());
    assert!(mesh_of(&line, None, entity(), &placed, Vec3::ZERO).is_none(), "no Spline, nothing");

    // A square closed, a point a knot: drawn as a square Line of the same points with Loop is.
    let square = Spline {
        knots: vec![corner(0.0, 0.0), corner(1.0, 0.0), corner(1.0, 1.0), corner(0.0, 1.0)],
        closed: true,
    };
    let ring = Line { looping: false, smoothness: 1, width: 1.0, end_cap_vertices: 4, ..line };
    let path = path_of(&ring, Some(&square), &Affine3A::IDENTITY);
    assert_eq!(path, vec![Vec3::ZERO, Vec3::X, Vec3::new(1.0, 1.0, 0.0), Vec3::Y]);
    assert!(closes(&ring, Some(&square)));
    let mesh = mesh_of(&ring, Some(&square), entity(), &Affine3A::IDENTITY, Vec3::ZERO).unwrap();
    assert_eq!(counted(&mesh), (10, 8), "closed, with no ends");
}

/// Its points are a choice, read and written whole, each \[x, y, z\]; code sets them all, or one by its
/// place, refusing a place past its last and an entity with no Line.
#[test]
fn its_points_are_a_choice_and_code_sets_them() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (component, ..) = world.component_lookup("Line").unwrap();
    let entity = world.bevy_world_mut().spawn(Line::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld| {
        let read = world.read_choices(bits, component).unwrap();
        let (_, json) = read.into_iter().find(|(path, _)| path == "points").unwrap();
        serde_json::from_str::<serde_json::Value>(&json).unwrap()
    };
    assert_eq!(read(&world), serde_json::json!([[0.0, 0.0, 0.0], [1.0, 0.0, 0.0]]));

    world.write_choice(bits, component, "points", "[[0,1,2],[3,4,5],[6,7,8]]").unwrap();
    assert_eq!(
        world.line_points(bits).unwrap(),
        vec![[0.0, 1.0, 2.0], [3.0, 4.0, 5.0], [6.0, 7.0, 8.0]]
    );

    world.set_line_points(bits, &[[1.0, 1.0, 1.0], [2.0, 2.0, 2.0]]).unwrap();
    world.set_line_point(bits, 1, [9.0, 0.0, 0.0]).unwrap();
    assert_eq!(read(&world), serde_json::json!([[1.0, 1.0, 1.0], [9.0, 0.0, 0.0]]));
    assert!(matches!(
        world.set_line_point(bits, 2, [0.0; 3]),
        Err(AbyssError::LinePointOutOfRange { index: 2, count: 2 })
    ));
    let bare = world.bevy_world_mut().spawn_empty().id().to_bits();
    assert!(matches!(
        world.set_line_points(bare, &[]),
        Err(AbyssError::ComponentNotPresent { .. })
    ));
    assert!(world.line_points(bare).unwrap().is_empty());
}

/// A Line's texture and material are among its choices, as a Trail's are: none, solid white, or one
/// of the engine's shapes; and none, or a material file.
#[test]
fn its_texture_and_material_are_among_its_choices() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let (component, ..) = world.component_lookup("Line").unwrap();
    let entity = world.bevy_world_mut().spawn(Line::default()).id();
    let bits = entity.to_bits();
    let read = |world: &AbyssWorld, path: &str| {
        let read = world.read_choices(bits, component).unwrap();
        read.iter().find(|(at, _)| at == path).map(|(_, json)| json.clone())
    };
    assert_eq!(read(&world, TEXTURE_CHOICE).as_deref(), Some("null"), "solid white");
    assert_eq!(read(&world, MATERIAL_CHOICE).as_deref(), Some("null"));

    world.write_choice(bits, component, TEXTURE_CHOICE, r#"{"shape":"Circle"}"#).unwrap();
    assert_eq!(read(&world, TEXTURE_CHOICE).as_deref(), Some(r#"{"shape":"Circle"}"#));
    let other = world.bevy_world_mut().spawn(Line::default()).id();
    assert!(!same_texture(world.bevy_world(), entity, other));
    assert!(same_material(world.bevy_world(), entity, other));
    world.write_choice(bits, component, TEXTURE_CHOICE, "null").unwrap();
    assert!(same_texture(world.bevy_world(), entity, other));
    assert!(world.write_choice(bits, component, MATERIAL_CHOICE, "{}").is_err(), "names no file");
    world.write_choice(bits, component, MATERIAL_CHOICE, "null").unwrap();
}

/// The Scene panel marks a Line where its entity is, drawn flat or not as it says.
#[test]
fn the_scene_panel_marks_a_line() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Line { flat: true, ..Line::default() },
            Transform::from_xyz(1.0, 2.0, 0.0),
            GlobalTransform::from_xyz(1.0, 2.0, 0.0),
        ))
        .id();
    let markers = crate::gizmo::scene_markers(world.bevy_world_mut());
    let marked = markers.iter().find(|marker| marker.entity == entity.to_bits()).unwrap();
    assert_eq!(
        (marked.kind, marked.flat, marked.position),
        (crate::gizmo::MARKER_LINE, 1, [1.0, 2.0, 0.0])
    );
}

/// Lines of uneven pieces turning every way, open and closed - a random few, the same each run -
/// lose nothing at their corners and draw nothing past their edges, however their pieces cross.
#[test]
fn every_shape_loses_nothing_and_draws_nothing_past_its_edge() {
    let mut seed: u64 = 12345;
    let mut next = || {
        seed = seed.wrapping_mul(6_364_136_223_846_793_005).wrapping_add(1_442_695_040_888_963_407);
        ((seed >> 33) as f32) / (1u64 << 31) as f32
    };
    for shape in 0..30 {
        let count = 3 + (next() * 4.0) as usize;
        let mut points = vec![Vec3::ZERO];
        let mut heading = 0.0f32;
        for _ in 1..count {
            let long = 0.02 * 100.0f32.powf(next());
            heading += (next() * 2.0 - 1.0) * 175f32.to_radians();
            let last = *points.last().unwrap();
            points.push(last + Vec3::new(heading.cos(), heading.sin(), 0.0) * long);
        }
        let (missing, _, astray) = coverage(&points, shape % 2 == 1);
        assert!(missing == 0.0 && astray == 0, "{points:?}: {missing} missing, {astray} astray");
    }
}
