//! Which picture of a camera's chain an element's blur reads, and how many pictures a chain holds.

use super::*;

/// No blur reads the camera's own picture; up to the first half's spread, a mix of it and the
/// first half; each picture alone at its own spread, and one picture more each time the spread
/// doubles past the last.
#[test]
fn a_blur_reads_the_picture_its_spread_falls_in() {
    assert_eq!(level(0.0), 0.0);
    assert_eq!(level(SPREADS[1] * 0.5), 0.5);
    for (n, &spread) in SPREADS.iter().enumerate() {
        assert!((level(spread) - n as f32).abs() < 1e-5, "picture {n} alone at its own spread");
    }
    assert!((level(SPREADS[LEVELS - 1] * 2.0) - LEVELS as f32).abs() < 1e-5);
    assert_eq!(level(-4.0), 0.0, "no blur below none");
    let mut before = level(0.0);
    for tenth in 1..2000 {
        let now = level(tenth as f32 * 0.1);
        assert!(now > before, "more blur reads further down the chain, with no jump back");
        before = now;
    }
}

/// How wide a picture [`Row`] reckons the chain of: wide enough that its last half is 64 across.
const WIDE: usize = 8192;

/// The chain's math along one row of a picture of a step from black to white, as `chain.wesl`
/// halves a picture and `glass.wesl` reads one back: the step is the same down every row, so one
/// row is the whole of it.
struct Row {
    chain: Vec<Vec<f64>>,
}

impl Row {
    fn step() -> Self {
        let first: Vec<f64> = (0..WIDE).map(|x| if x >= WIDE / 2 { 1.0 } else { 0.0 }).collect();
        let mut chain = vec![first];
        while chain.len() < LEVELS {
            let halved = halved(chain.last().expect("the copy is there"));
            chain.push(halved);
        }
        Self { chain }
    }

    /// Picture `level` at screen pixel `x`, as `smoothed` reads it: through a cubic B-spline, the
    /// copy as it is.
    fn smoothed(&self, level: usize, x: usize) -> f64 {
        let picture = &self.chain[level];
        if level == 0 {
            return picture[x];
        }
        let at = (x as f64 + 0.5) / WIDE as f64 * picture.len() as f64 - 0.5;
        let corner = at.floor();
        let weights = spline(at - corner);
        let corner = corner as i64;
        (0..4).map(|each| weights[each] * texel(picture, corner - 1 + each as i64)).sum()
    }

    /// What an element blurred to `level` shows at screen pixel `x`, as `behind` mixes two pictures.
    fn behind(&self, x: usize, level: f32) -> f64 {
        let level = level.clamp(0.0, (LEVELS - 1) as f32);
        let below = level.floor();
        let low = self.smoothed(below as usize, x);
        let between = f64::from(level - below);
        if between <= 0.0 {
            return low;
        }
        low * (1.0 - between) + self.smoothed(below as usize + 1, x) * between
    }

    /// Half the distance between where the step drawn at `level` is 15.87% and 84.13% of the way
    /// up: a Gaussian's standard deviation, in screen pixels.
    fn spread(&self, level: f32) -> f64 {
        let cross = |wanted: f64| {
            (1..WIDE)
                .find_map(|x| {
                    let (before, here) = (self.behind(x - 1, level), self.behind(x, level));
                    (before < wanted && here >= wanted)
                        .then(|| (x - 1) as f64 + (wanted - before) / (here - before))
                })
                .expect("the step crosses every height")
        };
        (cross(0.8413) - cross(0.1587)) / 2.0
    }
}

/// The texel `index` of a row, the edge's for one past it, as the chain's sampler clamps.
fn texel(row: &[f64], index: i64) -> f64 {
    row[index.clamp(0, row.len() as i64 - 1) as usize]
}

/// A row read at `at` texels from its start, blending the two texels whose middles it falls
/// between, as the chain's linear sampler does.
fn bilinear(row: &[f64], at: f64) -> f64 {
    let from = at - 0.5;
    let left = from.floor();
    let past = from - left;
    texel(row, left as i64) * (1.0 - past) + texel(row, left as i64 + 1) * past
}

/// A row at half its size, as `halve`'s thirteen reads make it: along a row they fall in five
/// columns, two texels and one either side of the new texel's middle and on it.
fn halved(row: &[f64]) -> Vec<f64> {
    const READS: [(f64, f64); 5] =
        [(-2.0, 0.125), (-1.0, 0.25), (0.0, 0.25), (1.0, 0.25), (2.0, 0.125)];
    (0..row.len() / 2)
        .map(|half| {
            let middle = 2.0 * half as f64 + 1.0;
            READS.iter().map(|&(off, weight)| weight * bilinear(row, middle + off)).sum()
        })
        .collect()
}

/// `glass.wesl`'s `spline`: a cubic B-spline's four weights for a point `past` the texel before it.
fn spline(past: f64) -> [f64; 4] {
    let cube = |each: f64| (each - past).powi(3);
    let (one, two, three) = (cube(1.0), cube(2.0), cube(3.0));
    let x = one;
    let y = two - 4.0 * one;
    let z = three - 4.0 * two + 6.0 * one;
    [x / 6.0, y / 6.0, z / 6.0, (6.0 - x - y - z) / 6.0]
}

/// A blur spreads what is behind as far as a browser's `blur()` of the same length does: CSS names
/// a Gaussian's standard deviation, and Edge measured 4.28, 15.63 and 46.77 pixels for `blur(4px)`,
/// `blur(16px)` and `blur(48px)` over a step. Through the chain's own math, each picture spreads as
/// far as [`SPREADS`] says, and a blur from 2 pixels up within 2% of its length (the chain once
/// spread every one about 30% further).
#[test]
fn a_blur_spreads_as_far_as_a_browsers() {
    let row = Row::step();
    for (n, &spread) in SPREADS.iter().enumerate().skip(1) {
        let measured = row.spread(n as f32);
        assert!(
            (measured / f64::from(spread) - 1.0).abs() < 0.005,
            "picture {n} spreads {measured}, not {spread}"
        );
    }

    for blur in [2.0, 3.0, 4.0, 6.0, 10.0, 12.0, 16.0, 20.0, 24.0, 28.0, 40.0, 48.0, 64.0, 100.0] {
        let measured = row.spread(level(blur));
        assert!(
            (measured / f64::from(blur) - 1.0).abs() < 0.02,
            "blur({blur}px) spreads {measured}"
        );
    }
}

/// A chain holds the picture past the one a blur reads, so it can mix the two; the copy alone for
/// none, and no more than [`LEVELS`].
#[test]
fn a_chain_holds_one_past_what_its_blur_reads() {
    assert_eq!(needed(0.0), 1, "the copy alone, for a filter with no blur");
    assert_eq!(needed(0.5), 2);
    assert_eq!(needed(1.0), 2);
    assert_eq!(needed(4.2), 6);
    assert_eq!(needed(40.0), LEVELS);
}

/// A module of a package, as WESL names one.
fn module(package: &str, path: &[&str]) -> wesl::syntax::ModulePath {
    wesl::syntax::ModulePath::new(
        wesl::syntax::PathOrigin::Package(package.to_owned()),
        path.iter().map(|part| (*part).to_owned()).collect(),
    )
}

/// Modules by their package's name alone, as Bevy's shader cache finds them: WESL names a package
/// imported from inside another by both, `bevy_ui_render/bevy_render` (bevy_shader 0.20.1,
/// `src/shader_cache.rs:509-522`).
struct ByPackage<'a>(wesl::resolver::VirtualResolver<'a>);

impl wesl::Resolver for ByPackage<'_> {
    fn resolve_source<'a>(
        &'a self,
        path: &wesl::syntax::ModulePath,
    ) -> Result<std::borrow::Cow<'a, str>, wesl::error::ResolveError> {
        self.0.resolve_source(&self.canonical_path(path))
    }

    fn canonical_path(&self, path: &wesl::syntax::ModulePath) -> wesl::syntax::ModulePath {
        match &path.origin {
            wesl::syntax::PathOrigin::Package(package) if package.contains('/') => module(
                package.rsplit('/').next().unwrap_or(package),
                &path.components.iter().map(String::as_str).collect::<Vec<_>>(),
            ),
            _ => path.clone(),
        }
    }
}

/// Parses and validates `source`, saying where it fails, and returns its entry points' names.
fn valid(source: &str, label: &str) -> Vec<String> {
    let module = naga::front::wgsl::parse_str(source)
        .unwrap_or_else(|error| panic!("{label}: {}", error.emit_to_string(source)));
    naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::empty(),
    )
    .validate(&module)
    .unwrap_or_else(|error| panic!("{label}: {error:?}"));
    module.entry_points.iter().map(|point| point.name.clone()).collect()
}

/// Both shaders are valid WGSL as Bevy's pipelines compile them, the glass's import of the
/// interface's rounded box resolved to the engine's own, with the entry points the pipelines name.
#[test]
fn the_backdrop_shaders_are_valid() {
    let chain = valid(include_str!("../chain.wesl"), "chain.wesl");
    assert_eq!(chain, ["over", "copy", "halve"]);

    let mut resolver = wesl::resolver::VirtualResolver::new();
    resolver.add_module(
        module("abyss_core", &["backdrop_glass"]),
        include_str!("../glass.wesl").into(),
    );
    resolver.add_module(
        module("bevy_ui_render", &["ui"]),
        include_str!("../../shaders/ui.wesl").into(),
    );
    resolver.add_module(
        module("bevy_render", &["view"]),
        "struct View { clip_from_world: mat4x4<f32> }".into(),
    );
    resolver.add_module(module("bevy_render", &["globals"]), "struct Globals { time: f32 }".into());
    let options = wesl::CompileOptions {
        imports: true,
        condcomp: true,
        visibility: false,
        ..Default::default()
    };
    let glass =
        wesl::compile(&module("abyss_core", &["backdrop_glass"]), &options, &ByPackage(resolver))
            .unwrap_or_else(|error| panic!("glass.wesl: {error}"))
            .to_string();
    assert_eq!(valid(&glass, "glass.wesl"), ["glass_vertex", "glass_fragment"]);
}

/// The interface is cut for a copy before its element's first item, its shadow where it has one;
/// a cut that would fall inside a batch moves on past it, as Bevy draws a batch from its first
/// item alone; cuts never go back, and one past everything is at the end.
#[test]
fn the_interface_is_cut_before_each_copys_element_and_never_inside_a_batch() {
    let items = [
        (0.0, 0..1),
        // A batch of two: the elements at 1 and 2.
        (1.0, 1..3),
        (2.0, 2..2),
        // The element at 3: its shadow, its glass, its background.
        (3.0 + stack_z_offsets::BOX_SHADOW, 3..4),
        (3.0 + SORT, 4..5),
        (3.0, 5..6),
        (4.0 + SORT, 6..7),
        (4.0, 7..8),
    ];
    assert_eq!(cuts(&items, &[3]), [3], "before its shadow");
    assert_eq!(cuts(&items, &[4]), [6], "before its glass, with no shadow");
    assert_eq!(cuts(&items, &[2]), [3], "past the batch the element at 2 is drawn in");
    assert_eq!(cuts(&items, &[3, 4]), [3, 6]);
    assert_eq!(cuts(&items, &[4, 3]), [6, 6], "never back");
    assert_eq!(cuts(&items, &[9]), [items.len()]);
    assert_eq!(cuts(&[], &[1]), [0]);
}

/// Each picture of a copy's chain is made over its area halved as often as the picture is, two
/// pixels more each way, rounded out, and within the picture.
#[test]
fn a_copys_chain_is_made_over_its_area_alone() {
    let area = URect::new(100, 50, 301, 151);
    let size = UVec2::new(1920, 1080);
    assert_eq!(shrunk(area, 0, size), URect::new(98, 48, 303, 153));
    assert_eq!(shrunk(area, 2, size >> 2), URect::new(23, 10, 78, 40));
    assert_eq!(shrunk(URect::new(0, 0, 1920, 1080), 3, size >> 3), URect::new(0, 0, 240, 135));
    assert!(shrunk(URect::new(1000, 0, 1100, 10), 1, UVec2::new(400, 400)).is_empty());
}

/// What a clip leaves of an area: all of it with no clip, none of it fully clipped.
#[test]
fn an_area_is_clipped_as_bevy_clips_what_it_draws() {
    let area = Rect::new(10.0, 20.0, 50.0, 60.0);
    assert_eq!(clipped(area, None), Some(area));
    assert_eq!(clipped(area, Some(&CalculatedClip::FullyClipped)), None);
    assert_eq!(clipped(area, Some(&CalculatedClip::default())), Some(area));
}

/// What is under a glass element is what of the interface draws there before it: a panel's color,
/// not an empty box; nothing hidden, faded out or clipped away.
#[test]
fn what_is_under_glass_is_what_draws_there_not_an_empty_box() {
    use bevy_camera::visibility::Visibility;
    use bevy_camera::{Camera, Camera2d};
    use bevy_color::Color;
    use bevy_ui::{Node, Overflow, PositionType, Val};

    use crate::world::{AbyssWorld, WorldSetup};

    let mut abyss = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    abyss.app_mut().unwrap().add_plugins(bevy_camera::CameraPlugin);
    let bevy = abyss.bevy_world_mut();
    let window = bevy_window::Window::default();
    let size = Vec2::new(window.resolution.width(), window.resolution.height());
    bevy.spawn((window, bevy_window::PrimaryWindow));
    let mut camera = Camera::default();
    camera.computed.target_info =
        Some(bevy_camera::RenderTargetInfo { physical_size: size.as_uvec2(), scale_factor: 1.0 });
    bevy.spawn((Camera2d, camera));
    let at = |left: f32, top: f32, width: f32, height: f32| Node {
        position_type: PositionType::Absolute,
        left: Val::Px(left),
        top: Val::Px(top),
        width: Val::Px(width),
        height: Val::Px(height),
        ..Node::default()
    };
    let white = BackgroundColor(Color::WHITE);
    let root = bevy
        .spawn(Node { width: Val::Percent(100.0), height: Val::Percent(100.0), ..Node::default() })
        .id();
    let panel = bevy.spawn((at(0.0, 0.0, 200.0, 200.0), white, ChildOf(root))).id();
    bevy.spawn((at(300.0, 0.0, 200.0, 200.0), ChildOf(root)));
    bevy.spawn((at(600.0, 0.0, 200.0, 200.0), white, Visibility::Hidden, ChildOf(root)));
    let scroller = bevy
        .spawn((Node { overflow: Overflow::clip(), ..at(0.0, 300.0, 100.0, 100.0) }, ChildOf(root)))
        .id();
    bevy.spawn((at(200.0, 0.0, 100.0, 100.0), white, ChildOf(scroller)));
    let glass = BackdropFilter { liquid: 20.0, ..BackdropFilter::default() };
    let over_panel = bevy.spawn((at(50.0, 50.0, 40.0, 40.0), glass, ChildOf(root))).id();
    let over_empty = bevy.spawn((at(350.0, 50.0, 40.0, 40.0), glass, ChildOf(root))).id();
    let over_hidden = bevy.spawn((at(650.0, 50.0, 40.0, 40.0), glass, ChildOf(root))).id();
    let over_clipped = bevy.spawn((at(220.0, 320.0, 40.0, 40.0), glass, ChildOf(root))).id();
    for _ in 0..3 {
        abyss.update_bevy().unwrap();
    }

    let bevy = abyss.bevy_world_mut();
    let mut state = bevy.query::<Drawing>();
    let drawn = drawing_of(&state.query(bevy), &|_| 1.0);
    let faded = drawing_of(&state.query(bevy), &|entity| if entity == panel { 0.0 } else { 1.0 });
    let mut places = bevy.query::<(
        &ComputedNode,
        &ComputedStackIndex,
        &UiGlobalTransform,
        &ComputedUiTargetCamera,
    )>();
    let mut under_of = |element: Entity, drawn: &[Drawn<Entity>]| {
        let (node, stack, transform, camera) = places.get(bevy, element).unwrap();
        let shown = layers::placed(Affine2::from(transform), node.size());
        layers::under(&camera.get().unwrap(), stack.0, shown, drawn)
    };
    let panel_stack = bevy.get::<ComputedStackIndex>(panel).unwrap().0;
    assert_eq!(under_of(over_panel, &drawn), Some(panel_stack));
    assert_eq!(under_of(over_empty, &drawn), None, "an empty box draws nothing");
    assert_eq!(under_of(over_hidden, &drawn), None, "nothing hidden");
    assert_eq!(under_of(over_clipped, &drawn), None, "nothing clipped away");
    assert_eq!(under_of(over_panel, &faded), None, "nothing faded out");
}

/// A chain stops halving before a half would be smaller than two pixels either way.
#[test]
fn a_chain_halves_while_a_half_is_two_pixels_across() {
    assert_eq!(fits(1920, 1080), LEVELS);
    assert_eq!(fits(8, 8), 3, "8, then 4, then 2");
    assert_eq!(fits(64, 3), 1, "a half of 3 pixels down would be 1");
    assert_eq!(fits(1, 1), 1);
}
