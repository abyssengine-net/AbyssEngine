//! Which of a camera's elements with a backdrop filter show the interface under them, and the
//! pictures they read it from.
//!
//! # Only where the interface is under it
//!
//! An element whose filter shows everything behind it, as CSS's does
//! ([`super::BackdropSource::All`]), shows the camera's picture with the interface drawn under it
//! so far. That picture is taken while the interface is drawn: what is drawn before the element
//! is drawn, the area the element reads copied and halved into a chain of its own, and the rest
//! drawn after. It costs a copy, so it is made only where it shows something the camera's own
//! chain does not: where something of the interface that draws (a color, a border, text, an image,
//! a shadow, a gradient, a material, an outline or another such element) is drawn before the element
//! within the area it reads ([`reach`], [`under`]). An element with nothing under it reads the
//! camera's chain, as one showing the scene alone ([`super::BackdropSource::Scene`]) always does.
//!
//! # One copy for several
//!
//! Elements share a copy where they can ([`plan`]): one whose interface under it was all drawn before
//! an earlier element's copy was taken reads that copy, its area added to it. Siblings over the same
//! panel - a row of glass buttons - make one copy between them.
//!
//! # The area, not the screen
//!
//! What is copied is the area each element reads, grown by as far as its rim bends a read and its
//! blur reaches, in the camera's picture's pixels: a small element over a panel copies a small
//! part of the screen.

use bevy_math::{Affine2, Rect, Vec2};

/// The corners of an element's rectangle, from its middle, in its own size.
const CORNERS: [Vec2; 4] =
    [Vec2::new(-0.5, -0.5), Vec2::new(0.5, -0.5), Vec2::new(0.5, 0.5), Vec2::new(-0.5, 0.5)];

/// Where an element is on the screen: the smallest rectangle holding its box as it is placed,
/// turned and scaled, in the screen's pixels.
pub(crate) fn placed(transform: Affine2, size: Vec2) -> Rect {
    let corners = CORNERS.map(|corner| transform.transform_point2(corner * size));
    corners
        .iter()
        .skip(1)
        .fold(Rect::from_corners(corners[0], corners[0]), |area, &corner| area.union_point(corner))
}

/// The area an element reads the picture behind it in: where it is, grown by as far as its rim
/// bends a read (`glass.wesl`'s `bent`: at most a few times the rim's width) and its blur reaches
/// (two texels of the chain's picture `level` reads, each `2^level` pixels wide).
pub(crate) fn reach(transform: Affine2, size: Vec2, level: f32, rim: f32) -> Rect {
    let blur = 2f32.powf(level.max(0.0).ceil());
    placed(transform, size).inflate(4.0 * rim + 6.0 * blur + 2.0)
}

/// Something of the interface that draws, as an element showing what is under it reads it: the
/// camera that draws it, its place in the order the interface is drawn in, and where it is.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct Drawn<C> {
    pub(crate) camera: C,
    pub(crate) stack: u32,
    pub(crate) area: Rect,
}

/// The last thing of the interface drawn before an element at `stack` within the area it reads,
/// by the same camera, by its place in the order; none where nothing is, and it reads the camera's
/// own chain.
pub(crate) fn under<C: PartialEq>(
    camera: &C,
    stack: u32,
    area: Rect,
    drawn: &[Drawn<C>],
) -> Option<u32> {
    drawn
        .iter()
        .filter(|drawn| drawn.camera == *camera && drawn.stack < stack)
        .filter(|drawn| !drawn.area.intersect(area).is_empty())
        .map(|drawn| drawn.stack)
        .max()
}

/// A copy of the camera's picture, taken as the interface is drawn: just before the element at
/// `stack` is drawn, of `area`.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct Layer {
    pub(crate) stack: u32,
    pub(crate) area: Rect,
}

/// The copies a camera's elements need, in the order they are taken, and which each element reads:
/// none for one with nothing under it, which reads the camera's chain. `elements` are each one's
/// place in the order, the last thing drawn under it ([`under`]), and the area it reads, in any
/// order.
///
/// An element whose interface under it was all drawn before the last copy was taken reads that
/// copy, its area added to it; any other takes a copy of its own, just before it is drawn.
pub(crate) fn plan(elements: &[(u32, Option<u32>, Rect)]) -> (Vec<Layer>, Vec<Option<usize>>) {
    let mut order: Vec<usize> = (0..elements.len()).collect();
    order.sort_by_key(|&at| elements[at].0);
    let mut layers: Vec<Layer> = Vec::new();
    let mut reads = vec![None; elements.len()];
    for at in order {
        let (stack, under, area) = elements[at];
        let Some(under) = under else {
            continue;
        };
        match layers.last_mut() {
            Some(last) if under < last.stack => {
                last.area = last.area.union(area);
            }
            _ => layers.push(Layer { stack, area }),
        }
        reads[at] = Some(layers.len() - 1);
    }
    (layers, reads)
}

#[cfg(test)]
mod tests;
