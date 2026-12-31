use bevy_asset::Handle;
use bevy_camera::visibility::Visibility;
use bevy_camera::{OrthographicProjection, PerspectiveProjection};
use bevy_color::Color;
use bevy_ecs::entity_disabling::Disabled;
use bevy_ecs::hierarchy::ChildOf;
use bevy_math::Rect;
use bevy_render::render_resource::Face;
use bevy_transform::components::Transform;

use bevy_pbr::StandardMaterial;

use super::*;
use crate::primitive::Primitive;
use crate::surface::surface;

/// A world with meshes and materials to hold, and nothing else: no renderer, no camera.
fn world() -> World {
    let mut world = World::new();
    world.insert_resource(Assets::<Mesh>::default());
    world.insert_resource(Assets::<SurfaceMaterial>::default());
    world
}

fn mesh(world: &mut World, mesh: Mesh) -> Handle<Mesh> {
    world.resource_mut::<Assets<Mesh>>().add(mesh)
}

/// An entity drawing `primitive` where `transform` puts it, with Bevy's default material, which
/// draws the front alone.
fn put(world: &mut World, primitive: Primitive, transform: Transform) -> Entity {
    put_drawn(world, primitive, transform, Some(Face::Back))
}

/// The same, drawn with a material that culls `cull`.
fn put_drawn(
    world: &mut World,
    primitive: Primitive,
    transform: Transform,
    cull: Option<Face>,
) -> Entity {
    let handle = mesh(world, primitive.mesh());
    let material = world
        .resource_mut::<Assets<SurfaceMaterial>>()
        .add(surface(StandardMaterial { cull_mode: cull, ..StandardMaterial::default() }, false));
    world.spawn((Mesh3d(handle), MeshMaterial3d(material), GlobalTransform::from(transform))).id()
}

fn at(x: f32, y: f32, z: f32) -> Transform {
    Transform::from_xyz(x, y, z)
}

/// Bevy's default perspective, at `transform`, into a view 200 by 200.
fn lens(transform: Transform) -> Lens {
    Lens {
        position: transform.translation.to_array(),
        rotation: transform.rotation.to_array(),
        fov: core::f32::consts::FRAC_PI_4,
        near: 0.1,
        width: 200.0,
        height: 200.0,
        half_height: 0.0,
    }
}

/// The lens at the origin, looking along `-Z`.
fn ahead() -> Lens {
    lens(Transform::IDENTITY)
}

fn length(edges: &[OutlineEdge]) -> f32 {
    edges.iter().map(|edge| Vec2::from(edge.from).distance(Vec2::from(edge.to))).sum()
}

fn middle(edge: &OutlineEdge) -> Vec2 {
    (Vec2::from(edge.from) + Vec2::from(edge.to)) / 2.0
}

/// How far a front face `half` units across each way, `depth` in front of the lens, reaches across
/// the 200-pixel view from its middle: Bevy's default field of view is a quarter of a turn.
fn reach(half: f32, depth: f32) -> f32 {
    half / (depth * (core::f32::consts::FRAC_PI_8).tan()) * 100.0
}

/// How far `point` is from the edge of the square `half` across each way about `center`.
fn off_square(point: Vec2, center: Vec2, half: f32) -> f32 {
    ((point - center).abs().max_element() - half).abs()
}

/// Whether `point` is inside that square by more than `by`.
fn inside_square(point: Vec2, center: Vec2, half: f32, by: f32) -> bool {
    (point - center).abs().max_element() < half - by
}

/// A cube straight ahead is outlined round the square it makes on the screen and nowhere else:
/// along its front face's four sides, each of its parts pointing away from the middle, and not
/// across the face where its two triangles meet.
#[test]
fn a_cube_ahead_is_outlined_round_the_square_it_makes() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));

    let edges = outline(&world, &[cube], &ahead());
    let half = reach(0.5, 4.5);
    let center = Vec2::splat(100.0);

    assert!(!edges.is_empty());
    assert!((length(&edges) - 8.0 * half).abs() < 2.0, "{} of {}", length(&edges), 8.0 * half);

    for edge in &edges {
        assert_eq!(edge.child, 0);
        for point in [edge.from, edge.to] {
            assert!(off_square(Vec2::from(point), center, half) < 1.0, "{edge:?}");
        }

        assert!(Vec2::from(edge.outward).dot(middle(edge) - center) > 0.0, "{edge:?}");
        assert!((Vec2::from(edge.outward).length() - 1.0).abs() < 1e-5, "{edge:?}");
    }
}

/// Seen from a corner, a cube shows three faces, and the outline goes round the six-sided shape
/// they make together, not along the three sides between them.
#[test]
fn faces_that_meet_are_outlined_only_where_they_meet_what_is_behind() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, Transform::IDENTITY);
    let from = Transform::from_xyz(3.0, 2.5, 4.0).looking_at(Vec3::ZERO, Vec3::Y);
    let lens = lens(from);

    // The corners on the screen, and the six-sided shape round them.
    let view = View::new(&lens).unwrap();
    let corners: Vec<Vec2> = (0..8)
        .map(|i| {
            let corner = Vec3::new(
                if i & 1 == 0 { -0.5 } else { 0.5 },
                if i & 2 == 0 { -0.5 } else { 0.5 },
                if i & 4 == 0 { -0.5 } else { 0.5 },
            );
            view.to_screen(view.to_view(corner))
        })
        .collect();
    let hull = hull(&corners);
    assert_eq!(hull.len(), 6, "{hull:?}");

    let perimeter: f32 = (0..6).map(|i| hull[i].distance(hull[(i + 1) % 6])).sum();
    let edges = outline(&world, &[cube], &lens);

    assert!((length(&edges) - perimeter).abs() < 3.0, "{} of {perimeter}", length(&edges));
    for edge in &edges {
        assert!(from_boundary(middle(edge), &hull) < 1.0, "{edge:?} inside");
    }
}

/// In a view twice as wide as it is tall, a square facing the camera up and to the right of the
/// middle is outlined round the square it makes there, as wide as it is tall; picked twice, it is
/// outlined once.
#[test]
fn a_square_is_outlined_where_a_wide_view_draws_it() {
    let mut world = world();
    let square = put(&mut world, Primitive::Quad, at(1.0, 0.5, -4.5));
    let lens = Lens { width: 400.0, ..ahead() };

    // A unit at four and a half ahead is as many pixels across as down: the field of view is
    // from top to bottom, and the view's width is what it is in pixels.
    let half = reach(0.5, 4.5);
    let center = Vec2::new(200.0 + 2.0 * half, 100.0 - half);

    let edges = outline(&world, &[square], &lens);
    assert!((length(&edges) - 8.0 * half).abs() < 2.0, "{} of {}", length(&edges), 8.0 * half);
    for edge in &edges {
        assert!(off_square(middle(edge), center, half) < 1.0, "{edge:?}");
    }

    assert_eq!(outline(&world, &[square, square], &lens), edges);
}

/// A sphere is outlined round the circle it makes on the screen, where its faces turn from the
/// camera, and nowhere across it, its seam included.
#[test]
fn a_sphere_is_outlined_round_the_circle_it_makes() {
    let mut world = world();
    let sphere = put(&mut world, Primitive::Sphere, at(0.0, 0.0, -5.0));

    // How far from the middle a ray from the camera that grazes it reaches across the screen.
    let grazing = (0.5f32 / 5.0).asin().tan() / (core::f32::consts::FRAC_PI_8).tan() * 100.0;
    let edges = outline(&world, &[sphere], &ahead());

    assert!(!edges.is_empty());
    for edge in &edges {
        let from_middle = middle(edge).distance(Vec2::splat(100.0));
        assert!(from_middle > grazing - 1.5 && from_middle < grazing + 0.5, "{edge:?}");
    }

    let round = 2.0 * core::f32::consts::PI * grazing;
    assert!(length(&edges) > round * 0.97 && length(&edges) < round * 1.03, "{}", length(&edges));
}

/// A cube drawn from both sides is outlined round the same square, its faces' insides meeting each
/// other where its outsides do.
#[test]
fn a_cube_drawn_from_both_sides_is_outlined_round_its_shape() {
    let mut world = world();
    let cube = put_drawn(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0), None);

    let edges = outline(&world, &[cube], &ahead());
    let half = reach(0.5, 4.5);

    assert!(length(&edges) >= 8.0 * half - 2.0, "{}", length(&edges));
    for edge in &edges {
        assert!(off_square(middle(edge), Vec2::splat(100.0), half) < 1.0, "{edge:?}");
    }
}

/// Two cubes picked together, one partly in front of the other on the screen, are outlined as one
/// shape: neither's sides where the other covers them. Picked apart - the far one under the near
/// one, and not picked itself - each is outlined whole, the far one as what is under.
#[test]
fn what_is_picked_together_is_outlined_as_one_shape() {
    let mut world = world();
    let near = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    let far = put(&mut world, Primitive::Cube, at(0.5, 0.5, -7.0));

    let near_half = reach(0.5, 4.5);
    let far_half = reach(0.5, 6.5);
    let near_center = Vec2::splat(100.0);
    let far_center = Vec2::new(100.0 + reach(0.5, 6.5), 100.0 - reach(0.5, 6.5));

    let edges = outline(&world, &[near, far], &ahead());
    assert!(edges.iter().all(|edge| edge.child == 0));
    for edge in &edges {
        assert!(!inside_square(middle(edge), near_center, near_half, 1.5), "{edge:?}");
        assert!(!inside_square(middle(edge), far_center, far_half, 1.5), "{edge:?}");
    }

    world.entity_mut(far).insert(ChildOf(near));
    let edges = outline(&world, &[near], &ahead());
    let (picked, under): (Vec<OutlineEdge>, Vec<OutlineEdge>) =
        edges.iter().partition(|edge| edge.child == 0);

    assert!((length(&picked) - 8.0 * near_half).abs() < 2.0, "{}", length(&picked));
    assert!((length(&under) - 8.0 * far_half).abs() < 2.0, "{}", length(&under));
    assert!(under.iter().all(|edge| edge.child == 1));
}

/// What is under what is picked, however far down, is outlined as what is under, unless it is picked
/// itself; an empty entity picked outlines only what is under it.
#[test]
fn what_is_under_what_is_picked_is_outlined_however_far_down() {
    let mut world = world();
    let top = world.spawn(GlobalTransform::IDENTITY).id();
    let between = world.spawn((GlobalTransform::IDENTITY, ChildOf(top))).id();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(cube).insert(ChildOf(between));
    let beside = put(&mut world, Primitive::Cube, at(3.0, 0.0, -20.0));

    let edges = outline(&world, &[top], &ahead());
    assert!(!edges.is_empty());
    assert!(edges.iter().all(|edge| edge.child == 1), "under, two levels down");

    let edges = outline(&world, &[top, cube], &ahead());
    assert!(!edges.is_empty());
    assert!(edges.iter().all(|edge| edge.child == 0), "picked itself");

    let edges = outline(&world, &[beside], &ahead());
    assert!(edges.iter().all(|edge| edge.child == 0));
    assert!(edges.iter().all(|edge| middle_x(edge) > 100.0), "only what is picked");
}

/// What is under what is picked is outlined in the order the hierarchy lists it, whatever entities
/// it is: two cubes under a parent, made the other way round and listed the same way, give the
/// same outline, edge for edge.
#[test]
fn what_is_under_is_outlined_in_the_order_it_is_listed() {
    let listed = |made_first_last: bool| {
        let mut world = world();
        let parent = world.spawn(GlobalTransform::IDENTITY).id();
        let (left, right) = if made_first_last {
            let right = put(&mut world, Primitive::Cube, at(0.6, 0.0, -6.0));
            (put(&mut world, Primitive::Cube, at(-0.3, 0.2, -5.0)), right)
        } else {
            let left = put(&mut world, Primitive::Cube, at(-0.3, 0.2, -5.0));
            (left, put(&mut world, Primitive::Cube, at(0.6, 0.0, -6.0)))
        };

        world.entity_mut(left).insert(ChildOf(parent));
        world.entity_mut(right).insert(ChildOf(parent));
        outline(&world, &[parent], &ahead())
    };

    let edges = listed(false);
    assert!(!edges.is_empty());
    assert_eq!(listed(true), edges);
}

fn middle_x(edge: &OutlineEdge) -> f32 {
    middle(edge).x
}

/// Nothing is outlined that is not drawn: hidden, itself or by what it is under, switched off, on a
/// layer the engine's camera does not see, or gone.
#[test]
fn what_is_not_drawn_is_not_outlined() {
    let mut world = world();
    let parent = world.spawn((GlobalTransform::IDENTITY, Visibility::Inherited)).id();

    let hidden = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(hidden).insert((ChildOf(parent), Visibility::Hidden));
    let off = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(off).insert((ChildOf(parent), Disabled));
    let layered = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(layered).insert((ChildOf(parent), RenderLayers::layer(1)));

    assert!(outline(&world, &[parent], &ahead()).is_empty());
    assert!(outline(&world, &[hidden, off, layered], &ahead()).is_empty());

    let shown = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    world.entity_mut(shown).insert(ChildOf(hidden));
    world.entity_mut(hidden).insert(Visibility::Inherited);
    world.entity_mut(parent).insert(Visibility::Hidden);
    assert!(outline(&world, &[parent], &ahead()).is_empty(), "under something hidden");

    world.entity_mut(shown).insert(Visibility::Visible);
    assert!(!outline(&world, &[parent], &ahead()).is_empty(), "shown whatever is above");

    world.entity_mut(shown).despawn();
    assert!(outline(&world, &[shown], &ahead()).is_empty(), "gone");
}

/// A side its material does not draw is not outlined: the back of a one-sided quad, or the front of
/// one culling its front; a mirroring transform turns its winding over, and the renderer draws the
/// side it drew all the same, which is what is outlined; a double-sided one is outlined from either
/// side.
#[test]
fn only_a_side_that_is_drawn_is_outlined() {
    let front = lens(at(0.0, 0.0, 5.0));
    let behind =
        lens(at(0.0, 0.0, -5.0).with_rotation(Quat::from_rotation_y(core::f32::consts::PI)));
    let mirror = Transform::from_scale(Vec3::new(-1.0, 1.0, 1.0));

    for (cull, transform, from_front, from_behind) in [
        (Some(Face::Back), Transform::IDENTITY, true, false),
        (Some(Face::Front), Transform::IDENTITY, false, true),
        (Some(Face::Back), mirror, true, false),
        (Some(Face::Front), mirror, false, true),
        (None, Transform::IDENTITY, true, true),
    ] {
        let mut world = world();
        let quad = put_drawn(&mut world, Primitive::Quad, transform, cull);

        assert_eq!(
            !outline(&world, &[quad], &front).is_empty(),
            from_front,
            "{cull:?} {transform:?}"
        );
        assert_eq!(
            !outline(&world, &[quad], &behind).is_empty(),
            from_behind,
            "{cull:?} {transform:?} behind"
        );
    }
}

/// A mesh drawn with no material of Bevy's is outlined from either side.
#[test]
fn a_mesh_with_another_material_is_outlined_from_either_side() {
    let mut world = world();
    let handle = mesh(&mut world, Primitive::Quad.mesh());
    let quad = world.spawn((Mesh3d(handle), GlobalTransform::IDENTITY)).id();

    let behind =
        lens(at(0.0, 0.0, -5.0).with_rotation(Quat::from_rotation_y(core::f32::consts::PI)));
    assert!(!outline(&world, &[quad], &lens(at(0.0, 0.0, 5.0))).is_empty());
    assert!(!outline(&world, &[quad], &behind).is_empty());
}

/// What is left of a triangle in front of the near plane: all of it, with every side the mesh's; a
/// corner cut off, leaving four, the side along the plane not the mesh's; two cut off, leaving
/// three; and nothing, where all of it is behind.
#[test]
fn the_near_plane_cuts_a_triangle_without_making_an_edge() {
    let near = 1.0;
    let whole = clip_near(
        [Vec3::new(0.0, 0.0, -2.0), Vec3::new(1.0, 0.0, -2.0), Vec3::new(0.0, 1.0, -2.0)],
        near,
    )
    .unwrap();
    assert_eq!(whole.count, 3);
    assert_eq!(whole.sides[..3], [Some(0), Some(1), Some(2)]);

    let one = clip_near(
        [Vec3::new(0.0, 0.0, -2.0), Vec3::new(1.0, 0.0, -2.0), Vec3::new(0.0, 0.0, 0.0)],
        near,
    )
    .unwrap();
    assert_eq!(one.count, 4);
    assert_eq!(one.sides, [Some(0), Some(1), None, Some(2)]);
    assert_eq!(one.corners[2], Vec3::new(0.5, 0.0, -1.0));
    assert_eq!(one.corners[3], Vec3::new(0.0, 0.0, -1.0));

    let two = clip_near(
        [Vec3::new(0.0, 0.0, -3.0), Vec3::new(1.0, 0.0, 1.0), Vec3::new(-1.0, 0.0, 1.0)],
        near,
    )
    .unwrap();
    assert_eq!(two.count, 3);
    assert_eq!(two.sides, [Some(0), None, Some(2), None]);
    assert!(two.corners[..3].iter().skip(1).all(|corner| corner.z == -near));

    assert!(
        clip_near([Vec3::ZERO, Vec3::X, Vec3::Y], near).is_none(),
        "all of it behind the plane"
    );
}

/// The pixels a span covers are those whose middles are in it: from the first middle at or past its
/// start to the last at or before its end, none where no middle is, kept inside the picture, and
/// none for a span that is not a number.
#[test]
fn a_span_is_the_pixels_whose_middles_are_in_it() {
    assert_eq!(span(2.4, 5.6, 100), Some((2, 5)));
    assert_eq!(span(2.5, 5.5, 100), Some((2, 5)));
    assert_eq!(span(2.6, 5.4, 100), Some((3, 4)));
    assert_eq!(span(2.6, 3.4, 100), None);
    assert_eq!(span(-50.0, 500.0, 10), Some((0, 9)));
    assert_eq!(span(f32::NAN, 5.0, 10), None);
    assert_eq!(span(2.0, f32::NAN, 10), None);
    assert_eq!(span(f32::INFINITY, f32::NEG_INFINITY, 10), None);
}

/// A shape of four corners, what the near plane leaves of a triangle, covers every pixel inside it,
/// and a triangle only those whose middles are inside it, in the bit asked for.
#[test]
fn a_shape_covers_every_pixel_inside_it() {
    let mut picture = Picture::new(Vec2::new(40.0, 40.0));
    let square = Shape {
        corners: [
            Vec2::new(10.0, 10.0),
            Vec2::new(30.0, 10.0),
            Vec2::new(30.0, 30.0),
            Vec2::new(10.0, 30.0),
        ],
        sides: [Some(0), Some(1), None, Some(2)],
        inside: [false; 3],
        count: 4,
    };

    picture.fill(&square, 2);
    assert_eq!(picture.pixels.iter().filter(|&&pixel| pixel == 2).count(), 400);
    assert!(picture.has(Vec2::new(10.5, 29.5), 2) && picture.has(Vec2::new(29.5, 10.5), 2));
    assert!(!picture.has(Vec2::new(10.5, 29.5), 1));
    assert!(!picture.has(Vec2::new(9.5, 20.0), 2) && !picture.has(Vec2::new(20.0, 30.5), 2));

    let mut picture = Picture::new(Vec2::new(40.0, 40.0));
    let half = Shape { count: 3, ..square };
    picture.fill(&half, 1);
    assert_eq!(picture.pixels.iter().filter(|&&pixel| pixel == 1).count(), 210);
}

/// A mesh the near plane cuts is outlined where its own sides are, and not where it is cut.
#[test]
fn a_mesh_the_near_plane_cuts_is_outlined_where_it_is_its_own() {
    // A wall standing along the way the lens looks, a fiftieth of a unit to its right and facing
    // it, from a unit behind the lens to three ahead, a unit above it and below.
    let mut world = world();
    let wall = put(
        &mut world,
        Primitive::Quad,
        at(0.02, 0.0, -1.0)
            .with_rotation(Quat::from_rotation_y(-core::f32::consts::FRAC_PI_2))
            .with_scale(Vec3::new(4.0, 2.0, 1.0)),
    );

    // On the screen, the wall is from its far side to where the near plane cuts it, which is
    // further right; there the screen has nothing of it either.
    let view = View::new(&ahead()).unwrap();
    let far = view.to_screen(Vec3::new(0.02, 0.0, -3.0)).x;
    let cut = view.to_screen(Vec3::new(0.02, 0.0, -0.1)).x;
    assert!(far < 102.0 && cut > 140.0 && cut < 190.0, "{far} {cut}");

    let edges = outline(&world, &[wall], &ahead());
    assert!(edges.iter().any(|edge| (middle_x(edge) - far).abs() < 1.0), "{edges:?}");
    assert!(edges.iter().all(|edge| (middle_x(edge) - cut).abs() > 1.0), "{edges:?}");

    // Its long sides run out of the view, and are outlined only as far as its edge.
    let inside = |point: [f32; 2]| point.iter().all(|each| (-0.01..=200.01).contains(each));
    assert!(edges.iter().all(|edge| inside(edge.from) && inside(edge.to)), "{edges:?}");
    assert!(edges.iter().any(|edge| edge.from[1].min(edge.to[1]) < 1.0), "{edges:?}");
}

/// A lens that sees nothing outlines nothing: a view with no width or no height, or too big to
/// picture, a field of view that is not one, a near plane at or behind the camera, a rotation of no
/// length, and anything not a finite number.
#[test]
fn a_lens_that_sees_nothing_outlines_nothing() {
    let mut world = world();
    let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, -5.0));
    assert!(!outline(&world, &[cube], &ahead()).is_empty());

    for lens in [
        Lens { width: 0.0, ..ahead() },
        Lens { height: 0.5, ..ahead() },
        Lens { width: 20_000.0, ..ahead() },
        Lens { fov: 0.0, ..ahead() },
        Lens { fov: core::f32::consts::PI, ..ahead() },
        Lens { fov: 4.0, ..ahead() },
        Lens { near: 0.0, ..ahead() },
        Lens { near: f32::INFINITY, ..ahead() },
        Lens { rotation: [0.0; 4], ..ahead() },
        Lens { position: [f32::NAN, 0.0, 0.0], ..ahead() },
        Lens { rotation: [f32::NAN, 0.0, 0.0, 1.0], ..ahead() },
    ] {
        assert!(outline(&world, &[cube], &lens).is_empty(), "{lens:?}");
    }
}

/// Every light and camera is marked: where it is, which way it faces, a light's color in sRGB and
/// how far it reaches, and how a camera projects.
#[test]
fn every_light_and_camera_is_marked_as_it_is() {
    let mut world = world();
    let turned = Transform::from_xyz(1.0, 2.0, 3.0).with_rotation(Quat::from_rotation_x(-0.5));

    let sun = world
        .spawn((
            DirectionalLight { color: Color::srgb(1.0, 0.5, 0.25), ..DirectionalLight::default() },
            GlobalTransform::from(turned),
        ))
        .id();
    let bulb = world
        .spawn((
            PointLight {
                color: Color::linear_rgb(0.214_041, 0.214_041, 0.214_041),
                range: 7.0,
                ..PointLight::default()
            },
            GlobalTransform::from(at(4.0, 0.0, 0.0)),
        ))
        .id();
    let spot = world
        .spawn((
            SpotLight { range: 9.0, outer_angle: 0.6, inner_angle: 0.2, ..SpotLight::default() },
            GlobalTransform::from(at(0.0, 5.0, 0.0)),
        ))
        .id();
    let camera = world
        .spawn((
            Camera::default(),
            Projection::Perspective(PerspectiveProjection {
                fov: 1.0,
                aspect_ratio: 1.5,
                near: 0.3,
                far: 50.0,
                ..PerspectiveProjection::default()
            }),
            GlobalTransform::from(turned),
        ))
        .id();
    let flat = world
        .spawn((
            Camera::default(),
            Projection::Orthographic(OrthographicProjection {
                near: 0.5,
                far: 80.0,
                area: Rect::new(-2.0, -1.0, 2.0, 1.0),
                ..OrthographicProjection::default_3d()
            }),
            GlobalTransform::IDENTITY,
        ))
        .id();
    let other = world.spawn((Camera::default(), GlobalTransform::IDENTITY)).id();

    let markers = scene_markers(&mut world);
    assert_eq!(
        markers
            .iter()
            .map(|marker| (Entity::from_bits(marker.entity), marker.kind))
            .collect::<Vec<_>>(),
        [
            (sun, MARKER_DIRECTIONAL_LIGHT),
            (bulb, MARKER_POINT_LIGHT),
            (spot, MARKER_SPOT_LIGHT),
            (camera, MARKER_CAMERA),
            (flat, MARKER_CAMERA),
            (other, MARKER_CAMERA),
        ]
    );

    let [sun, bulb, spot, camera, flat, other] = markers[..] else {
        unreachable!();
    };

    let tilted = Quat::from_rotation_x(-0.5);
    assert_eq!(sun.position, [1.0, 2.0, 3.0]);
    assert!(Quat::from_array(sun.rotation).abs_diff_eq(tilted, 1e-6), "{sun:?}");
    assert_eq!(sun.color, [1.0, 0.5, 0.25, 1.0]);
    assert_eq!((sun.range, sun.angle, sun.projection), (0.0, 0.0, 0));

    assert_eq!(bulb.position, [4.0, 0.0, 0.0]);
    assert!(bulb.color[..3].iter().all(|channel| (channel - 0.5).abs() < 1e-3), "{bulb:?}");
    assert_eq!(bulb.range, 7.0);

    assert_eq!((spot.range, spot.angle), (9.0, 0.6));
    assert!(
        spot.color.iter().all(|channel| (channel - 1.0).abs() < 1e-6),
        "Bevy's white: {spot:?}"
    );

    assert_eq!(camera.projection, PROJECTION_PERSPECTIVE);
    assert_eq!((camera.angle, camera.aspect, camera.near, camera.far), (1.0, 1.5, 0.3, 50.0));
    assert!(Quat::from_array(camera.rotation).abs_diff_eq(tilted, 1e-6), "{camera:?}");
    assert_eq!(camera.color, [0.0; 4]);

    assert_eq!(flat.projection, PROJECTION_ORTHOGRAPHIC);
    assert_eq!((flat.near, flat.far, flat.area), (0.5, 80.0, [-2.0, -1.0, 2.0, 1.0]));

    assert_eq!(other.projection, PROJECTION_OTHER, "no projection of its own");
}

/// An entity that is a light and a camera both has a row for each, the light's first.
#[test]
fn a_light_that_is_a_camera_too_is_marked_as_both() {
    let mut world = world();
    let both =
        world.spawn((Camera::default(), PointLight::default(), GlobalTransform::IDENTITY)).id();

    let markers = scene_markers(&mut world);
    assert_eq!(
        markers
            .iter()
            .map(|marker| (Entity::from_bits(marker.entity), marker.kind))
            .collect::<Vec<_>>(),
        [(both, MARKER_POINT_LIGHT), (both, MARKER_CAMERA)]
    );
}

/// What the Scene panel does not show is not marked: the engine's own camera and light, what is
/// hidden, itself or by what it is under, and what is switched off; though what is shown whatever
/// is above it is.
#[test]
fn what_the_scene_panel_does_not_show_is_not_marked() {
    let mut world = world();
    world.spawn((Camera::default(), EngineOwned, GlobalTransform::IDENTITY));
    world.spawn((DirectionalLight::default(), EngineOwned, GlobalTransform::IDENTITY));
    world.spawn((PointLight::default(), Visibility::Hidden, GlobalTransform::IDENTITY));
    world.spawn((SpotLight::default(), Disabled, GlobalTransform::IDENTITY));

    let parent = world.spawn(Visibility::Hidden).id();
    world.spawn((PointLight::default(), ChildOf(parent), GlobalTransform::IDENTITY));
    let insists = world
        .spawn((
            PointLight::default(),
            ChildOf(parent),
            Visibility::Visible,
            GlobalTransform::IDENTITY,
        ))
        .id();

    let markers = scene_markers(&mut world);
    assert_eq!(
        markers.iter().map(|marker| Entity::from_bits(marker.entity)).collect::<Vec<_>>(),
        [insists]
    );
}

/// A Particle Emitter is marked by the shape its particles come from, its numbers in its shape's
/// order and its entity's scale beside them, and whether it is drawn flat; every row has its
/// entity's scale.
#[test]
fn an_emitter_is_marked_by_its_shape() {
    use crate::particles::{ParticleEmitter, ParticleShape};

    let mut world = world();
    let placed = Transform::from_xyz(1.0, 2.0, 3.0).with_scale(Vec3::new(2.0, 3.0, 4.0));
    let shapes = [
        (
            ParticleShape::Cone { angle: 30.0, radius: 2.0, thickness: 0.5 },
            SHAPE_CONE,
            [30.0, 2.0, 0.5, 0.0],
        ),
        (
            ParticleShape::Sphere { radius: 3.0, thickness: 0.25 },
            SHAPE_SPHERE,
            [3.0, 0.25, 0.0, 0.0],
        ),
        (
            ParticleShape::Hemisphere { radius: 4.0, thickness: 0.75 },
            SHAPE_HEMISPHERE,
            [4.0, 0.75, 0.0, 0.0],
        ),
        (
            ParticleShape::Box { width: 1.0, height: 2.0, depth: 3.0 },
            SHAPE_BOX,
            [1.0, 2.0, 3.0, 0.0],
        ),
        (
            ParticleShape::Circle { radius: 5.0, thickness: 0.1, arc: 90.0 },
            SHAPE_CIRCLE,
            [5.0, 0.1, 90.0, 0.0],
        ),
        (ParticleShape::Edge { length: 6.0 }, SHAPE_EDGE, [6.0, 0.0, 0.0, 0.0]),
    ];

    let emitters: Vec<Entity> = shapes
        .iter()
        .enumerate()
        .map(|(index, (shape, ..))| {
            let emitter =
                ParticleEmitter { shape: *shape, flat: index == 4, ..ParticleEmitter::default() };
            world.spawn((emitter, placed, GlobalTransform::from(placed))).id()
        })
        .collect();
    let bulb = world.spawn((PointLight::default(), placed, GlobalTransform::from(placed))).id();

    let markers = scene_markers(&mut world);
    for (index, (entity, (_, shape, area))) in emitters.iter().zip(shapes).enumerate() {
        let marker = markers.iter().find(|marker| marker.entity == entity.to_bits()).unwrap();
        assert_eq!(marker.kind, MARKER_PARTICLE_EMITTER);
        assert_eq!((marker.shape, marker.area), (shape, area), "{index}");
        assert_eq!(marker.flat, u32::from(index == 4), "{index}");
        assert_eq!((marker.position, marker.scale), ([1.0, 2.0, 3.0], [2.0, 3.0, 4.0]));
    }

    let bulb = markers.iter().find(|marker| marker.entity == bulb.to_bits()).unwrap();
    assert_eq!((bulb.scale, bulb.shape, bulb.flat), ([2.0, 3.0, 4.0], 0, 0));

    world.entity_mut(emitters[0]).insert(Visibility::Hidden);
    assert!(scene_markers(&mut world).iter().all(|marker| marker.entity != emitters[0].to_bits()));
}

/// While the game is edited, a Camera Shot is marked where it would put a camera as play starts,
/// seeing as much as its field of view and as wide as the first director's camera; a Third Person
/// shot with its pivot and its distance. While the game plays it is marked where it is.
#[test]
fn a_camera_shot_is_marked_where_play_would_start_it() {
    use crate::camera_shots::{FirstPerson, ThirdPerson};
    use crate::game::{GameMode, set_mode};

    let mut world = world();
    set_mode(&mut world, GameMode::Editing);
    world.spawn((
        Camera::default(),
        CameraDirector,
        Projection::Perspective(PerspectiveProjection {
            aspect_ratio: 1.5,
            ..PerspectiveProjection::default()
        }),
        GlobalTransform::IDENTITY,
    ));
    let player = world.spawn((at(0.0, 0.0, 5.0), GlobalTransform::from(at(0.0, 0.0, 5.0)))).id();
    let eyes = world
        .spawn((
            CameraShot { field_of_view: 40.0, ..CameraShot::default() },
            FirstPerson { target: player.to_bits(), ..FirstPerson::default() },
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
        ))
        .id();
    let orbiting = world
        .spawn((
            CameraShot::default(),
            ThirdPerson { target: player.to_bits(), ..ThirdPerson::default() },
            Transform::IDENTITY,
            GlobalTransform::IDENTITY,
        ))
        .id();
    let shots = |world: &mut World| {
        scene_markers(world)
            .into_iter()
            .filter(|marker| marker.kind == MARKER_CAMERA_SHOT)
            .collect::<Vec<_>>()
    };

    let marked = shots(&mut world);
    let [first, third] = marked[..] else {
        panic!("{marked:?}");
    };
    assert_eq!(
        (Entity::from_bits(first.entity), Entity::from_bits(third.entity)),
        (eyes, orbiting)
    );
    assert!(Vec3::from_array(first.position).abs_diff_eq(Vec3::new(0.0, 1.6, 5.0), 1e-5));
    assert_eq!(first.projection, PROJECTION_PERSPECTIVE);
    assert!((first.angle - 40f32.to_radians()).abs() < 1e-6);
    assert_eq!((first.aspect, first.range, first.area), (1.5, 0.0, [0.0; 4]));
    assert!(
        Vec3::from_array(third.position).abs_diff_eq(Vec3::new(0.0, 1.5, 9.0), 1e-5),
        "{third:?}"
    );
    assert_eq!((third.range, third.area), (4.0, [0.0, 1.5, 5.0, 0.0]), "its pivot and distance");

    set_mode(&mut world, GameMode::Playing);
    let marked = shots(&mut world);
    assert_eq!(marked[0].position, [0.0; 3], "where it is");
}

/// A camera the editor has look through a shot is marked where it says it is, not where it is
/// drawn from.
#[test]
fn a_camera_looking_through_a_shot_is_marked_where_it_says() {
    use crate::camera_shots::{look_through, preview};
    use crate::game::{GameMode, set_mode};

    let mut world = world();
    set_mode(&mut world, GameMode::Editing);
    let placed = at(0.0, 0.0, -3.0);
    let camera = world
        .spawn((
            Camera::default(),
            CameraDirector,
            Projection::Perspective(PerspectiveProjection::default()),
            placed,
            GlobalTransform::from(placed),
        ))
        .id();
    let away = at(4.0, 0.0, 0.0);
    let shot = world.spawn((CameraShot::default(), away, GlobalTransform::from(away))).id();
    look_through(&mut world, Some(shot));
    preview(&mut world);
    assert_eq!(world.get::<GlobalTransform>(camera).unwrap().translation(), Vec3::X * 4.0);

    let marked = scene_markers(&mut world);
    let camera_marked =
        marked.iter().find(|marker| marker.kind == MARKER_CAMERA).expect("the camera is marked");
    assert_eq!(camera_marked.position, [0.0, 0.0, -3.0]);
}

/// The rows are laid out as C# reads them.
#[test]
fn rows_are_laid_out_as_csharp_reads_them() {
    assert_eq!(core::mem::size_of::<SceneMarker>(), 120);
    assert_eq!(core::mem::offset_of!(SceneMarker, kind), 8);
    assert_eq!(core::mem::offset_of!(SceneMarker, projection), 12);
    assert_eq!(core::mem::offset_of!(SceneMarker, color), 16);
    assert_eq!(core::mem::offset_of!(SceneMarker, position), 32);
    assert_eq!(core::mem::offset_of!(SceneMarker, range), 44);
    assert_eq!(core::mem::offset_of!(SceneMarker, rotation), 48);
    assert_eq!(core::mem::offset_of!(SceneMarker, angle), 64);
    assert_eq!(core::mem::offset_of!(SceneMarker, aspect), 68);
    assert_eq!(core::mem::offset_of!(SceneMarker, near), 72);
    assert_eq!(core::mem::offset_of!(SceneMarker, far), 76);
    assert_eq!(core::mem::offset_of!(SceneMarker, area), 80);
    assert_eq!(core::mem::offset_of!(SceneMarker, scale), 96);
    assert_eq!(core::mem::offset_of!(SceneMarker, shape), 108);
    assert_eq!(core::mem::offset_of!(SceneMarker, flat), 112);
    assert_eq!(core::mem::offset_of!(SceneMarker, reserved), 116);

    assert_eq!(core::mem::size_of::<SceneBone>(), 48);
    assert_eq!(core::mem::offset_of!(SceneBone, parent), 8);
    assert_eq!(core::mem::offset_of!(SceneBone, position), 16);
    assert_eq!(core::mem::offset_of!(SceneBone, rotation), 28);
    assert_eq!(core::mem::offset_of!(SceneBone, reserved), 44);

    assert_eq!(core::mem::size_of::<Lens>(), 48);
    assert_eq!(core::mem::offset_of!(Lens, rotation), 12);
    assert_eq!(core::mem::offset_of!(Lens, fov), 28);
    assert_eq!(core::mem::offset_of!(Lens, width), 36);
    assert_eq!(core::mem::offset_of!(Lens, half_height), 44);

    assert_eq!(core::mem::size_of::<OutlineEdge>(), 28);
    assert_eq!(core::mem::offset_of!(OutlineEdge, outward), 16);
    assert_eq!(core::mem::offset_of!(OutlineEdge, child), 24);
}

/// The smallest convex shape round `points`, by Andrew's monotone chain.
fn hull(points: &[Vec2]) -> Vec<Vec2> {
    let mut sorted = points.to_vec();
    sorted.sort_by(|a, b| a.x.total_cmp(&b.x).then(a.y.total_cmp(&b.y)));

    let turn = |o: Vec2, a: Vec2, b: Vec2| (a - o).perp_dot(b - o);
    let mut lower: Vec<Vec2> = Vec::new();
    for &point in &sorted {
        while lower.len() >= 2 && turn(lower[lower.len() - 2], lower[lower.len() - 1], point) <= 0.0
        {
            lower.pop();
        }
        lower.push(point);
    }

    let mut upper: Vec<Vec2> = Vec::new();
    for &point in sorted.iter().rev() {
        while upper.len() >= 2 && turn(upper[upper.len() - 2], upper[upper.len() - 1], point) <= 0.0
        {
            upper.pop();
        }
        upper.push(point);
    }

    lower.pop();
    upper.pop();
    lower.extend(upper);
    lower
}

/// How far `point` is from the nearest side of `shape`.
fn from_boundary(point: Vec2, shape: &[Vec2]) -> f32 {
    (0..shape.len())
        .map(|i| {
            let (a, b) = (shape[i], shape[(i + 1) % shape.len()]);
            let t = ((point - a).dot(b - a) / (b - a).length_squared()).clamp(0.0, 1.0);
            point.distance(a + (b - a) * t)
        })
        .fold(f32::INFINITY, f32::min)
}

/// An orthographic lens at `transform`, looking along its `-Z`, its 200-by-200 view taking in four
/// units of the world from its top to its bottom, and its near plane far behind it.
fn flat(transform: Transform) -> Lens {
    Lens { fov: 0.0, near: -1000.0, half_height: 2.0, ..lens(transform) }
}

/// Orthographic, a cube is outlined round the same square near or far, a unit across fifty of the
/// two hundred pixels that take in four units, whatever its depth; and one behind the camera too,
/// its near plane behind it.
#[test]
fn an_orthographic_lens_outlines_a_cube_as_large_at_any_depth() {
    for depth in [-5.0, -60.0, 3.0] {
        let mut world = world();
        let cube = put(&mut world, Primitive::Cube, at(0.0, 0.0, depth));

        let edges = outline(&world, &[cube], &flat(Transform::IDENTITY));
        assert!((length(&edges) - 8.0 * 25.0).abs() < 2.0, "at {depth}: {}", length(&edges));
        for edge in &edges {
            for point in [edge.from, edge.to] {
                let off = off_square(Vec2::from(point), Vec2::splat(100.0), 25.0);
                assert!(off < 1.0, "at {depth}: {edge:?}");
            }
        }
    }
}

/// Orthographic, a face is drawn by which way it faces against where the camera looks, not toward
/// the camera: a quad off to the left, turned a little past side-on, shows its front to a camera
/// in perspective beside it and its back, culled, to an orthographic one.
#[test]
fn an_orthographic_lens_sees_a_face_by_where_it_looks() {
    let mut world = world();
    let turned = Transform::from_xyz(-1.5, 0.0, -5.0).with_rotation(Quat::from_rotation_y(1.7));
    let quad = put_drawn(&mut world, Primitive::Quad, turned, Some(Face::Back));

    assert!(!outline(&world, &[quad], &ahead()).is_empty(), "its front, in perspective");
    assert!(outline(&world, &[quad], &flat(Transform::IDENTITY)).is_empty(), "its back");
}

/// What an orthographic lens is, or none where it sees nothing: no height of the world, or one
/// that is not a number. Its near plane may be behind it.
#[test]
fn an_orthographic_lens_needs_a_height_of_the_world() {
    assert!(View::new(&flat(Transform::IDENTITY)).is_some());
    assert!(View::new(&Lens { half_height: 0.0, ..flat(Transform::IDENTITY) }).is_none());
    assert!(View::new(&Lens { half_height: f32::NAN, ..flat(Transform::IDENTITY) }).is_none());
    assert!(View::new(&Lens { near: -1000.0, ..ahead() }).is_none(), "in perspective, it may not");

    let view = View::new(&flat(Transform::IDENTITY)).unwrap();
    assert_eq!(view.to_screen(Vec3::new(1.0, 1.0, -7.0)), Vec2::new(150.0, 50.0));
    assert!(view.nearness(Vec3::new(0.0, 0.0, -2.0)) > view.nearness(Vec3::new(0.0, 0.0, -9.0)));
}

/// A skinned mesh is outlined where its joints have bent it: its right half lifted half a unit,
/// the top of its outline as high as that corner now is, a unit up and five ahead, where unbent its
/// top is half a unit up; its own entity, far off along X, takes no part.
#[test]
fn a_skinned_mesh_is_outlined_where_its_joints_have_bent_it() {
    for (lift, top) in [(0.0, 0.5), (0.5, 1.0)] {
        let mut world = world();
        let quad = crate::pick::skinned_quad(&mut world, lift);
        let edges = outline(&world, &[quad], &lens(at(0.0, 0.0, 5.0)));
        assert!(!edges.is_empty(), "lifted {lift}");

        let highest =
            edges.iter().flat_map(|edge| [edge.from[1], edge.to[1]]).fold(f32::MAX, f32::min);
        let want = 100.0 - reach(top, 5.0);
        assert!((highest - want).abs() < 1.5, "lifted {lift}: its top at {highest}, not {want}");
    }
}

/// A joint of a skin, `under` what it is put under, where `transform` puts it.
fn joint(world: &mut World, under: Option<Entity>, transform: Transform) -> Entity {
    let joint = world.spawn((transform, GlobalTransform::from(transform))).id();
    if let Some(parent) = under {
        world.entity_mut(joint).insert(ChildOf(parent));
    }
    joint
}

/// A skin over `joints`, its mesh nothing.
fn skin(world: &mut World, joints: Vec<Entity>) -> Entity {
    world
        .spawn((
            SkinnedMesh { inverse_bindposes: Handle::default(), joints },
            GlobalTransform::IDENTITY,
        ))
        .id()
}

/// Every skin's joints are listed once each, however many skins share them, in the order they
/// were made, each where it is and turned as it is, with the nearest joint above it: past what is
/// between them that is no joint, and none for a joint under nothing but what is no joint.
#[test]
fn every_skins_joints_are_listed_once_with_the_joint_above_each() {
    let mut world = world();
    let armature = world.spawn(GlobalTransform::IDENTITY).id();
    let hips = joint(&mut world, Some(armature), at(0.0, 1.0, 0.0));
    let turned = Quat::from_rotation_z(0.5);
    let spine =
        joint(&mut world, Some(hips), Transform::from_xyz(0.0, 2.0, 0.0).with_rotation(turned));
    let between = world.spawn((GlobalTransform::IDENTITY, ChildOf(spine))).id();
    let head = joint(&mut world, Some(between), at(0.0, 3.0, 0.0));
    let loose = joint(&mut world, None, at(5.0, 0.0, 0.0));

    skin(&mut world, vec![spine, hips]);
    skin(&mut world, vec![head, spine, loose]);

    let bones = scene_bones(&mut world);
    let listed: Vec<_> = bones
        .iter()
        .map(|bone| {
            (
                Entity::from_bits(bone.entity),
                (bone.parent != 0).then(|| Entity::from_bits(bone.parent)),
            )
        })
        .collect();
    assert_eq!(listed, [(hips, None), (spine, Some(hips)), (head, Some(spine)), (loose, None)]);

    assert_eq!(bones[1].position, [0.0, 2.0, 0.0]);
    assert!(Quat::from_array(bones[1].rotation).abs_diff_eq(turned, 1e-6), "{:?}", bones[1]);
    assert_eq!(bones[2].position, [0.0, 3.0, 0.0]);
    assert_eq!(bones[0].reserved, 0);
}

/// The bones of a skin the Scene panel does not show are not listed: the engine's own, one hidden,
/// itself or by what it is under, and one switched off; though a joint they share with one it
/// shows is.
#[test]
fn the_bones_of_a_skin_the_scene_panel_does_not_show_are_not_listed() {
    let mut world = world();
    let [a, b, c, d, shared] =
        core::array::from_fn(|x| joint(&mut world, None, at(x as f32, 0.0, 0.0)));

    let owned = skin(&mut world, vec![a, shared]);
    world.entity_mut(owned).insert(EngineOwned);
    let hidden = skin(&mut world, vec![b, shared]);
    world.entity_mut(hidden).insert(Visibility::Hidden);
    let dark = world.spawn(Visibility::Hidden).id();
    let under = skin(&mut world, vec![c]);
    world.entity_mut(under).insert(ChildOf(dark));
    let off = skin(&mut world, vec![d]);
    world.entity_mut(off).insert(Disabled);
    skin(&mut world, vec![shared]);

    let bones = scene_bones(&mut world);
    assert_eq!(
        bones.iter().map(|bone| Entity::from_bits(bone.entity)).collect::<Vec<_>>(),
        [shared]
    );
}

/// A circle sprite where `transform` puts it, two units across where that does not scale it.
fn sprite(world: &mut World, transform: Transform) -> Entity {
    world.init_resource::<Assets<bevy_image::Image>>();
    let image =
        world.resource_mut::<Assets<bevy_image::Image>>().add(crate::sprite::Shape::Circle.image());
    crate::sprite::a_unit_a_pixel(world, &image);
    let transform = transform.with_scale(transform.scale / 64.0);
    world.spawn((Sprite::from_image(image), GlobalTransform::from(transform))).id()
}

/// A sprite is outlined round what shows of it, from either side: a circle round the circle, every
/// edge on its rim and pointing out of it, and nothing across its middle or its clear corners; and
/// one drawn Sliced, round its rectangle.
#[test]
fn a_sprite_is_outlined_round_what_shows_of_it() {
    let behind = Transform::from_xyz(0.0, 0.0, -20.0)
        .with_rotation(Quat::from_rotation_y(core::f32::consts::PI));
    let center = Vec2::splat(100.0);

    for (name, lens) in [("ahead", flat(Transform::IDENTITY)), ("behind", flat(behind))] {
        let mut world = world();
        let circle = sprite(&mut world, at(0.0, 0.0, -10.0));

        // Two units across, fifty pixels a unit, its tenth a little beyond.
        let edges = outline(&world, &[circle], &lens);
        let rim = core::f32::consts::TAU * 50.3;
        assert!((length(&edges) - rim).abs() < rim * 0.03, "{name}: {} of {rim}", length(&edges));
        for edge in &edges {
            assert_eq!(edge.child, 0);
            for point in [edge.from, edge.to] {
                let off = Vec2::from(point).distance(center) - 50.3;
                assert!(off.abs() < 1.0, "{name}: {edge:?}");
            }
            assert!(Vec2::from(edge.outward).dot(middle(edge) - center) > 0.0, "{name}: {edge:?}");
        }

        world.get_mut::<Sprite>(circle).unwrap().image_mode =
            bevy_sprite::SpriteImageMode::Sliced(bevy_sprite::TextureSlicer::default());
        let edges = outline(&world, &[circle], &lens);
        assert!((length(&edges) - 8.0 * 50.0).abs() < 2.0, "{name}: {}", length(&edges));
        for edge in &edges {
            for point in [edge.from, edge.to] {
                assert!(off_square(Vec2::from(point), center, 50.0) < 1.0, "{name}: {edge:?}");
            }
        }
    }
}

/// A sprite under what is picked is outlined as what is under; one that is hidden is not outlined.
#[test]
fn a_sprite_under_what_is_picked_is_outlined_as_under() {
    let mut world = world();
    let top = world.spawn(GlobalTransform::IDENTITY).id();
    let circle = sprite(&mut world, at(0.0, 0.0, -10.0));
    world.entity_mut(circle).insert(ChildOf(top));

    let edges = outline(&world, &[top], &flat(Transform::IDENTITY));
    assert!(!edges.is_empty());
    assert!(edges.iter().all(|edge| edge.child == 1));

    world.entity_mut(circle).insert(Visibility::Hidden);
    assert!(outline(&world, &[top, circle], &flat(Transform::IDENTITY)).is_empty());
}

/// A Point Light 2D is marked with its color, its radius, and its inner radius and angles in
/// degrees; a Global Light 2D with its color.
#[test]
fn a_2d_light_is_marked_with_its_reach_and_its_cone() {
    use crate::light2d::{GlobalLight2D, PointLight2D};

    let mut world = world();
    let spot = world
        .spawn((
            PointLight2D {
                color: Color::srgb(1.0, 0.5, 0.25),
                radius: 6.0,
                inner_radius: 1.0,
                outer_angle: 90.0,
                inner_angle: 60.0,
                ..PointLight2D::default()
            },
            GlobalTransform::from(at(1.0, 2.0, 0.0)),
        ))
        .id();
    let global = world
        .spawn((
            GlobalLight2D { color: Color::srgb(0.2, 0.4, 0.8), intensity: 0.3 },
            GlobalTransform::default(),
        ))
        .id();

    let markers = scene_markers(&mut world);
    let marked = markers.iter().find(|marker| marker.entity == spot.to_bits()).unwrap();
    assert_eq!(marked.kind, MARKER_POINT_LIGHT_2D);
    assert_eq!((marked.range, marked.area), (6.0, [1.0, 90.0, 60.0, 0.0]));
    assert_eq!(marked.position, [1.0, 2.0, 0.0]);
    assert_eq!(marked.color, [1.0, 0.5, 0.25, 1.0]);

    let marked = markers.iter().find(|marker| marker.entity == global.to_bits()).unwrap();
    assert_eq!(marked.kind, MARKER_GLOBAL_LIGHT_2D);
    assert_eq!(marked.color, [0.2, 0.4, 0.8, 1.0]);
}

/// A Camera Bounds 2D is marked by its box about where it is, its entity's scale with it, turned
/// nowhere, as a following camera keeps to it.
#[test]
fn a_camera_bounds_is_marked_by_its_box() {
    let mut world = world();
    let room = world
        .spawn((
            crate::camera_follow::CameraBounds2D { size: Vec2::new(20.0, 12.0) },
            GlobalTransform::from(
                Transform::from_xyz(5.0, 1.0, 0.0)
                    .with_scale(Vec3::new(2.0, -1.0, 1.0))
                    .with_rotation(Quat::from_rotation_z(0.3)),
            ),
        ))
        .id();

    let markers = scene_markers(&mut world);
    let marked = markers.iter().find(|marker| marker.entity == room.to_bits()).unwrap();
    assert_eq!(marked.kind, MARKER_CAMERA_BOUNDS_2D);
    assert!((Vec3::from_array(marked.position) - Vec3::new(5.0, 1.0, 0.0)).length() < 1e-5);
    assert_eq!(marked.rotation, Quat::IDENTITY.to_array());
    let area = Vec4::from_array(marked.area);
    assert!((area - Vec4::new(-20.0, -6.0, 20.0, 6.0)).length() < 1e-4, "{area}");
}

/// A Fog Volume is marked where it is, turned as it is, its box sized by its scale in the world; one
/// switched off is not.
#[test]
fn a_fog_volume_is_marked_by_its_box() {
    let mut world = world();
    let turn = Quat::from_rotation_y(0.4);
    let place = Transform::from_xyz(3.0, 2.0, -4.0)
        .with_scale(Vec3::new(10.0, 4.0, 6.0))
        .with_rotation(turn);
    let mist =
        world.spawn((bevy_light::FogVolume::default(), place, GlobalTransform::from(place))).id();

    let markers = scene_markers(&mut world);
    let marked = markers.iter().find(|marker| marker.entity == mist.to_bits()).unwrap();
    assert_eq!(marked.kind, MARKER_FOG_VOLUME);
    assert!((Vec3::from_array(marked.position) - Vec3::new(3.0, 2.0, -4.0)).length() < 1e-5);
    assert!((Vec3::from_array(marked.scale) - Vec3::new(10.0, 4.0, 6.0)).length() < 1e-4);
    assert!(Quat::from_array(marked.rotation).abs_diff_eq(turn, 1e-5), "{:?}", marked.rotation);

    world.entity_mut(mist).insert(bevy_camera::visibility::Visibility::Hidden);
    assert!(
        scene_markers(&mut world).iter().all(|marker| marker.entity != mist.to_bits()),
        "hidden, not marked"
    );
}
