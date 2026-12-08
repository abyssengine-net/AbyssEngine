use bevy_math::{Affine2, Rect, Vec2};

use super::*;

fn area(min: (f32, f32), max: (f32, f32)) -> Rect {
    Rect::new(min.0, min.1, max.0, max.1)
}

/// An element's place is its box as it is placed, turned and scaled; the area it reads is that
/// grown by its rim's and its blur's reach, more as either grows.
#[test]
fn an_element_reads_its_box_grown_by_its_rim_and_its_blur() {
    let at = Affine2::from_translation(Vec2::new(100.0, 50.0));
    assert_eq!(placed(at, Vec2::new(40.0, 20.0)), area((80.0, 40.0), (120.0, 60.0)));

    let turned = Affine2::from_angle_translation(std::f32::consts::FRAC_PI_2, Vec2::ZERO);
    let box_turned = placed(turned, Vec2::new(40.0, 20.0));
    assert!((box_turned.width() - 20.0).abs() < 1e-4 && (box_turned.height() - 40.0).abs() < 1e-4);

    let plain = reach(at, Vec2::new(40.0, 20.0), 0.0, 0.0);
    assert!(plain.contains(Vec2::new(80.0, 40.0)) && plain.width() > 40.0);
    let rimmed = reach(at, Vec2::new(40.0, 20.0), 0.0, 20.0);
    let blurred = reach(at, Vec2::new(40.0, 20.0), 4.0, 0.0);
    assert!(rimmed.width() > plain.width() + 100.0, "a 20-pixel rim bends reads 80 pixels out");
    assert!(blurred.width() > plain.width() + 150.0, "picture 4 of the chain, 16 pixels a texel");
}

/// What is under an element is what of its camera's interface is drawn before it within the area
/// it reads: the last of it, by its place in the order; nothing drawn after it, beside it or by
/// another camera.
#[test]
fn what_is_under_an_element_is_drawn_before_it_where_it_reads() {
    let reads = area((100.0, 100.0), (200.0, 200.0));
    let drawn = [
        Drawn { camera: 1, stack: 2, area: area((0.0, 0.0), (1000.0, 1000.0)) },
        Drawn { camera: 1, stack: 5, area: area((150.0, 150.0), (180.0, 180.0)) },
        Drawn { camera: 1, stack: 6, area: area((300.0, 300.0), (400.0, 400.0)) },
        Drawn { camera: 1, stack: 9, area: area((100.0, 100.0), (200.0, 200.0)) },
        Drawn { camera: 2, stack: 7, area: area((100.0, 100.0), (200.0, 200.0)) },
    ];
    assert_eq!(under(&1, 8, reads, &drawn), Some(5), "the last before it, where it reads");
    assert_eq!(under(&1, 3, reads, &drawn), Some(2));
    assert_eq!(under(&1, 2, reads, &drawn), None, "nothing before the first");
    assert_eq!(under(&2, 8, reads, &drawn), Some(7), "its own camera's alone");
    assert_eq!(under(&3, 8, reads, &drawn), None);
}

/// An element with nothing under it reads the camera's chain and takes no copy; one with something
/// under it takes a copy just before it, of the area it reads; one whose interface under it was all
/// drawn before an earlier copy reads that copy, its area added to it, and one with something under
/// it drawn since takes its own. The elements can come in any order.
#[test]
fn elements_take_a_copy_only_where_they_must_and_share_where_they_can() {
    let left = area((0.0, 0.0), (10.0, 10.0));
    let right = area((20.0, 0.0), (30.0, 10.0));
    let below = area((0.0, 20.0), (10.0, 30.0));

    // A dock over the scene alone: nothing copied.
    assert_eq!(plan(&[(4, None, left)]), (vec![], vec![None]));

    // Two buttons on one panel drawn at 3: one copy, before the first, of both.
    let (layers, reads) = plan(&[(9, Some(3), right), (8, Some(3), left)]);
    assert_eq!(layers, [Layer { stack: 8, area: left.union(right) }]);
    assert_eq!(reads, [Some(0), Some(0)]);

    // A knob over its own glass track, drawn at 8: the track reads the copy before it, and the
    // knob, under which the track is, a copy of its own.
    let (layers, reads) = plan(&[(8, Some(3), left), (10, Some(8), left)]);
    assert_eq!(layers, [Layer { stack: 8, area: left }, Layer { stack: 10, area: left }]);
    assert_eq!(reads, [Some(0), Some(1)]);

    // Something drawn between two copies under the second, which shares nothing.
    let (layers, reads) = plan(&[(8, Some(3), left), (12, Some(9), below), (15, None, right)]);
    assert_eq!(layers.len(), 2);
    assert_eq!(reads, [Some(0), Some(1), None]);
}
