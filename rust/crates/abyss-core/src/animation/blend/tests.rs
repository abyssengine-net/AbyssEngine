use super::*;

fn line(points: &[f32], at: f32) -> Vec<f32> {
    let mut out = vec![9.0; points.len()];
    shares_on_line(points, at, &mut out);
    out
}

fn plane(points: &[[f32; 2]], at: [f32; 2]) -> Vec<f32> {
    let mut out = vec![9.0; points.len()];
    shares_on_plane(points, &triangles(points), at, &mut out);
    out
}

fn near(got: &[f32], want: &[f32]) {
    assert_eq!(got.len(), want.len(), "{got:?}");
    for (got_one, want_one) in got.iter().zip(want) {
        assert!((got_one - want_one).abs() < 1e-5, "{got:?}, wanted {want:?}");
    }
}

/// Between two points the nearer has more; before the first and past the last, one alone.
#[test]
fn a_line_shares_a_value_between_the_two_points_round_it() {
    let points = [1.0, 3.0];
    near(&line(&points, 1.5), &[0.75, 0.25]);
    near(&line(&points, 2.0), &[0.5, 0.5]);
    near(&line(&points, 1.0), &[1.0, 0.0]);
    near(&line(&points, 3.0), &[0.0, 1.0]);
    near(&line(&points, -4.0), &[1.0, 0.0]);
    near(&line(&points, 40.0), &[0.0, 1.0]);
}

/// The points are taken in the order of where they are, whatever the list's order.
#[test]
fn a_line_takes_its_points_in_the_order_of_where_they_are() {
    let points = [5.0, 0.0, 2.0];
    near(&line(&points, 1.0), &[0.0, 0.5, 0.5]);
    near(&line(&points, 3.5), &[0.5, 0.0, 0.5]);
    near(&line(&points, 2.0), &[0.0, 0.0, 1.0]);
}

/// Of points at one place, the first in the list plays; a value that is not a number is 0.
#[test]
fn a_line_plays_the_first_of_points_at_one_place() {
    near(&line(&[1.0, 1.0, 2.0], 1.0), &[1.0, 0.0, 0.0]);
    near(&line(&[1.0, 1.0, 2.0], 1.5), &[0.5, 0.0, 0.5]);
    near(&line(&[2.0, 0.0, 2.0], 9.0), &[1.0, 0.0, 0.0]);
    near(&line(&[-1.0, 1.0], f32::NAN), &[0.5, 0.5]);
    near(&line(&[4.0], -7.0), &[1.0]);
    assert!(line(&[], 1.0).is_empty());
}

/// The usual space for walking every way: still in the middle, and a direction at each side.
const ROUND: [[f32; 2]; 5] = [[0.0, 0.0], [0.0, 1.0], [1.0, 0.0], [0.0, -1.0], [-1.0, 0.0]];

/// The middle joined to each pair of sides next to each other, anticlockwise.
#[test]
fn points_round_a_middle_are_joined_into_a_triangle_each_side() {
    let mut made = triangles(&ROUND);
    assert_eq!(made.len(), 4, "{made:?}");
    for triangle in &mut made {
        assert!(triangle.contains(&0), "each has the middle: {made:?}");
        let [a, b, c] = triangle.map(|at| ROUND[at].map(f64::from));
        assert!(turn(a, b, c) > 0.0, "anticlockwise");
        triangle.sort_unstable();
    }
    made.sort_unstable();
    assert_eq!(made, [[0, 1, 2], [0, 1, 4], [0, 2, 3], [0, 3, 4]]);
}

/// No point is inside the circle of any triangle, which is what makes them Delaunay's.
#[test]
fn no_point_is_inside_the_circle_of_a_triangle() {
    let points: Vec<[f32; 2]> = (0..30)
        .map(|at| {
            let at = at as f32;
            [(at * 7.3).sin() * 3.0 + at * 0.01, (at * 3.1).cos() * 2.0]
        })
        .collect();
    let made = triangles(&points);
    assert!(made.len() >= 30, "{}", made.len());
    let place = |at: usize| points[at].map(f64::from);
    for &[a, b, c] in &made {
        for other in (0..points.len()).filter(|other| ![a, b, c].contains(other)) {
            assert!(
                !in_circle(place(a), place(b), place(c), place(other)),
                "{other} in {a} {b} {c}"
            );
        }
    }
}

/// A square is two triangles, cut from its first corner, where either cut would be Delaunay's: a
/// point on a triangle's circle is not inside it. A grid of nine is eight.
#[test]
fn a_square_and_a_grid_are_cut_into_triangles() {
    let mut square = triangles(&[[0.0, 0.0], [1.0, 0.0], [1.0, 1.0], [0.0, 1.0]]);
    for triangle in &mut square {
        triangle.sort_unstable();
    }
    square.sort_unstable();
    assert_eq!(square, [[0, 1, 2], [0, 2, 3]]);
    let grid: Vec<[f32; 2]> =
        (0..9).map(|at| [(at % 3) as f32 - 1.0, (at / 3) as f32 - 1.0]).collect();
    assert_eq!(triangles(&grid).len(), 8);
}

/// Points on one line, too few, or one place twice make none.
#[test]
fn points_on_one_line_make_no_triangles() {
    assert!(triangles(&[[0.0, 0.0], [1.0, 1.0], [3.0, 3.0]]).is_empty());
    assert!(triangles(&[[0.0, 0.0], [1.0, 1.0]]).is_empty());
    assert!(triangles(&[[0.0, 0.0], [1.0, 0.0], [1.0, 0.0]]).is_empty());
    let one = triangles(&[[0.0, 0.0], [1.0, 0.0], [1.0, 0.0], [0.0, 1.0]]);
    assert_eq!(one.len(), 1);
    let mut corners = one[0];
    corners.sort_unstable();
    assert_eq!(corners, [0, 1, 3], "the first of the two at one place");
}

/// Inside a triangle, a value is shared between its corners by how near it is to each.
#[test]
fn a_plane_shares_a_value_between_the_corners_round_it() {
    near(&plane(&ROUND, [0.0, 0.0]), &[1.0, 0.0, 0.0, 0.0, 0.0]);
    near(&plane(&ROUND, [0.0, 1.0]), &[0.0, 1.0, 0.0, 0.0, 0.0]);
    near(&plane(&ROUND, [0.0, 0.5]), &[0.5, 0.5, 0.0, 0.0, 0.0]);
    near(&plane(&ROUND, [0.25, 0.5]), &[0.25, 0.5, 0.25, 0.0, 0.0]);
    near(&plane(&ROUND, [-0.5, -0.25]), &[0.25, 0.0, 0.0, 0.25, 0.5]);
}

/// Outside, a value is moved to the nearest place on an edge, and shared between its ends.
#[test]
fn a_plane_moves_a_value_outside_to_the_nearest_edge() {
    near(&plane(&ROUND, [1.0, 1.0]), &[0.0, 0.5, 0.5, 0.0, 0.0]);
    near(&plane(&ROUND, [3.0, 0.0]), &[0.0, 0.0, 1.0, 0.0, 0.0]);
    near(&plane(&ROUND, [-1.5, -1.0]), &[0.0, 0.0, 0.0, 0.25, 0.75]);
}

/// With no triangles, a plane is mixed as a line along its points; one point plays alone.
#[test]
fn a_plane_without_triangles_mixes_along_its_line() {
    let diagonal = [[0.0, 0.0], [2.0, 2.0], [1.0, 1.0]];
    near(&plane(&diagonal, [0.5, 0.5]), &[0.5, 0.0, 0.5]);
    near(&plane(&diagonal, [2.0, 0.0]), &[0.0, 0.0, 1.0]);
    near(&plane(&diagonal, [9.0, 9.0]), &[0.0, 1.0, 0.0]);
    near(&plane(&[[0.0, 0.0], [0.0, 0.0]], [5.0, 5.0]), &[1.0, 0.0]);
    near(&plane(&[[3.0, 1.0]], [-5.0, 5.0]), &[1.0]);
    near(&plane(&[[0.0, 1.0], [0.0, 3.0]], [f32::NAN, 2.0]), &[0.5, 0.5]);
}

/// Every share is between 0 and 1 and they add up to 1, wherever the value is.
#[test]
fn shares_always_add_up_to_one() {
    let points =
        [[0.0, 0.0], [0.0, 1.0], [1.0, 0.0], [0.0, -1.0], [-1.0, 0.0], [2.0, 2.0], [-1.5, 1.5]];
    let made = triangles(&points);
    let mut out = vec![0.0; points.len()];
    for x in -12..=12 {
        for y in -12..=12 {
            let at = [x as f32 * 0.25, y as f32 * 0.25];
            shares_on_plane(&points, &made, at, &mut out);
            let sum: f32 = out.iter().sum();
            assert!((sum - 1.0).abs() < 1e-5, "{at:?}: {out:?}");
            assert!(out.iter().all(|share| (0.0..=1.0 + 1e-6).contains(share)), "{at:?}: {out:?}");
        }
    }
}
