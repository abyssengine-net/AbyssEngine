//! Tests for [`crate::paint`].
//!
//! Almost all of them run on [`plan`], which needs no world, no device and no window - a frame of
//! triangles is four lines in a test. The handful that do build a world are about the two ends:
//! that a texture really becomes an image, and that a frame really reaches a mesh.

use super::*;

/// White, fully opaque, as every immediate-mode library packs it.
const WHITE: u32 = 0xffff_ffff;

/// A surface with numbers that make the arithmetic obvious.
const SURFACE: (f32, f32) = (100.0, 100.0);

/// A rectangle that clips nothing on [`SURFACE`].
fn everything() -> PaintBatch {
    PaintBatch {
        clip_min_x: 0.0,
        clip_min_y: 0.0,
        clip_max_x: 100.0,
        clip_max_y: 100.0,
        index_offset: 0,
        index_count: 3,
        texture: WHITE_TEXTURE,
        reserved: 0,
    }
}

/// One triangle filling the top-left quarter of the surface.
fn triangle() -> (Vec<PaintVertex>, Vec<u32>) {
    let corner = |x: f32, y: f32| PaintVertex { x, y, u: 0.0, v: 0.0, color: WHITE };

    (vec![corner(0.0, 0.0), corner(50.0, 0.0), corner(0.0, 50.0)], vec![0, 1, 2])
}

/// The plainest thing this module does: a triangle inside its rectangle comes out unchanged.
#[test]
fn a_triangle_inside_its_rectangle_is_left_alone() {
    let (vertices, indices) = triangle();

    let runs = plan(&vertices, &indices, &[everything()], SURFACE).expect("a valid frame");

    assert_eq!(runs.len(), 1, "one texture is one run");
    assert_eq!(runs[0].triangles(), 1);
    assert_eq!(runs[0].positions.len(), 3, "clipping added no corners");
}

/// Positions arrive in logical pixels from the top left and are drawn in clip space.
///
/// The y axis flips, which is the half of this conversion that is easy to get backwards and
/// impossible to see in a test that only counts triangles.
#[test]
fn logical_pixels_become_clip_space_with_y_pointing_the_other_way() {
    let corner = |x: f32, y: f32| PaintVertex { x, y, u: 0.0, v: 0.0, color: WHITE };
    let vertices = vec![corner(0.0, 0.0), corner(100.0, 0.0), corner(0.0, 100.0)];

    let runs = plan(&vertices, &[0, 1, 2], &[everything()], SURFACE).expect("a valid frame");

    // The top-left pixel of the surface is the top-left corner of clip space.
    assert_eq!(runs[0].positions[0], [-1.0, 1.0, 0.0]);
    // The right edge.
    assert_eq!(runs[0].positions[1], [1.0, 1.0, 0.0]);
    // The bottom edge, which is where the sign flips.
    assert_eq!(runs[0].positions[2], [-1.0, -1.0, 0.0]);
}

/// A triangle entirely outside its rectangle draws nothing at all.
#[test]
fn a_triangle_outside_its_rectangle_is_dropped() {
    let (vertices, indices) = triangle();
    let batch = PaintBatch {
        clip_min_x: 80.0,
        clip_min_y: 80.0,
        clip_max_x: 100.0,
        clip_max_y: 100.0,
        ..everything()
    };

    let runs = plan(&vertices, &indices, &[batch], SURFACE).expect("a valid frame");

    assert!(runs.is_empty(), "a run that drew nothing is not a run");
}

/// Clipping a corner off a triangle turns it into a quadrilateral, which is two triangles.
///
/// This is the whole reason the count that comes back out of [`submit`] is not the count that went
/// in, and the reason a caller cannot predict it.
#[test]
fn clipping_a_corner_off_a_triangle_produces_more_triangles_than_it_started_with() {
    let (vertices, indices) = triangle();

    // Cuts the far corner away, leaving two of the three corners inside and a new edge
    // across the two sides that met at the third.
    let batch = PaintBatch { clip_max_x: 25.0, ..everything() };

    let runs = plan(&vertices, &indices, &[batch], SURFACE).expect("a valid frame");

    assert_eq!(runs[0].positions.len(), 4, "a cut across two edges leaves four corners");
    assert_eq!(runs[0].triangles(), 2, "and four corners are two triangles");
}

/// The rectangle is honored exactly: nothing outside it survives.
#[test]
fn no_vertex_survives_outside_the_rectangle() {
    let corner = |x: f32, y: f32| PaintVertex { x, y, u: 0.0, v: 0.0, color: WHITE };
    let vertices = vec![corner(0.0, 0.0), corner(100.0, 0.0), corner(0.0, 100.0)];

    let batch = PaintBatch {
        clip_min_x: 20.0,
        clip_min_y: 20.0,
        clip_max_x: 60.0,
        clip_max_y: 60.0,
        ..everything()
    };

    let runs = plan(&vertices, &[0, 1, 2], &[batch], SURFACE).expect("a valid frame");

    // Back out of clip space, with a tolerance for the two divisions the round trip costs.
    for position in &runs[0].positions {
        let x = (position[0] + 1.0) / 2.0 * 100.0;
        let y = (1.0 - position[1]) / 2.0 * 100.0;

        assert!((19.99..=60.01).contains(&x), "x of {x} left the rectangle");
        assert!((19.99..=60.01).contains(&y), "y of {y} left the rectangle");
    }
}

/// A cut edge gets the texture coordinate the unclipped triangle would have had there.
///
/// Without this a clipped glyph is drawn with the wrong part of the font atlas, which looks like
/// garbage rather than like clipping and is hard to attribute.
#[test]
fn a_cut_edge_interpolates_its_texture_coordinate() {
    let vertices = vec![
        PaintVertex { x: 0.0, y: 0.0, u: 0.0, v: 0.0, color: WHITE },
        PaintVertex { x: 100.0, y: 0.0, u: 1.0, v: 0.0, color: WHITE },
        PaintVertex { x: 0.0, y: 100.0, u: 0.0, v: 1.0, color: WHITE },
    ];

    // Halfway along the horizontal edge.
    let batch = PaintBatch { clip_max_x: 50.0, ..everything() };

    let runs = plan(&vertices, &[0, 1, 2], &[batch], SURFACE).expect("a valid frame");

    let halfway = runs[0]
        .uvs
        .iter()
        .find(|uv| (uv[0] - 0.5).abs() < 0.001)
        .expect("the cut lands halfway along the u axis");

    assert_eq!(halfway[1], 0.0, "and nowhere along the v axis");
}

/// A cut edge gets the color the unclipped triangle would have had there.
#[test]
fn a_cut_edge_interpolates_its_color() {
    let black = 0xff00_0000;
    let vertices = vec![
        PaintVertex { x: 0.0, y: 0.0, u: 0.0, v: 0.0, color: black },
        PaintVertex { x: 100.0, y: 0.0, u: 0.0, v: 0.0, color: WHITE },
        PaintVertex { x: 0.0, y: 100.0, u: 0.0, v: 0.0, color: black },
    ];

    let batch = PaintBatch { clip_max_x: 50.0, ..everything() };

    let runs = plan(&vertices, &[0, 1, 2], &[batch], SURFACE).expect("a valid frame");

    let red: Vec<f32> = runs[0].colors.iter().map(|color| color[0]).collect();

    assert!(
        red.iter().any(|value| *value > 0.01 && *value < 0.99),
        "a cut halfway between black and white is neither, and got {red:?}",
    );
}

/// The color is four bytes with red first, and it is converted out of sRGB on the way in.
#[test]
fn a_packed_color_is_unpacked_red_first_and_converted() {
    // Opaque red, as IM_COL32(255, 0, 0, 255) packs it.
    let red = 0xff00_00ff;
    let vertices = vec![
        PaintVertex { x: 0.0, y: 0.0, u: 0.0, v: 0.0, color: red },
        PaintVertex { x: 50.0, y: 0.0, u: 0.0, v: 0.0, color: red },
        PaintVertex { x: 0.0, y: 50.0, u: 0.0, v: 0.0, color: red },
    ];

    let runs = plan(&vertices, &[0, 1, 2], &[everything()], SURFACE).expect("a valid frame");

    assert_eq!(runs[0].colors[0], [1.0, 0.0, 0.0, 1.0], "the low byte is red");
}

/// Mid-gray written in sRGB is much darker in linear, and alpha is not a color.
#[test]
fn colors_are_converted_out_of_srgb_and_alpha_is_not() {
    // Half alpha over a mid-gray: the color moves and the coverage does not.
    let gray = 0x8080_8080;
    let vertices = vec![
        PaintVertex { x: 0.0, y: 0.0, u: 0.0, v: 0.0, color: gray },
        PaintVertex { x: 50.0, y: 0.0, u: 0.0, v: 0.0, color: gray },
        PaintVertex { x: 0.0, y: 50.0, u: 0.0, v: 0.0, color: gray },
    ];

    let runs = plan(&vertices, &[0, 1, 2], &[everything()], SURFACE).expect("a valid frame");
    let color = runs[0].colors[0];

    assert!(color[0] < 0.25, "the color channels go through the transfer function");
    assert!((color[3] - 128.0 / 255.0).abs() < 0.001, "alpha does not");
}

/// Consecutive batches that share a texture become one mesh, and therefore one draw call.
#[test]
fn batches_sharing_a_texture_merge_into_one_run() {
    let (vertices, mut indices) = triangle();
    indices.extend_from_slice(&[0, 1, 2]);

    let second = PaintBatch { index_offset: 3, ..everything() };
    let runs = plan(&vertices, &indices, &[everything(), second], SURFACE).expect("a valid frame");

    assert_eq!(runs.len(), 1);
    assert_eq!(runs[0].triangles(), 2, "both batches are in it");
}

/// A different texture starts a new run, and the order the batches arrived in is kept.
///
/// That order is the whole of an immediate-mode interface's z ordering: a menu is over the thing
/// it covers because it was drawn later.
#[test]
fn a_different_texture_starts_a_new_run_in_submission_order() {
    let (vertices, mut indices) = triangle();
    indices.extend_from_slice(&[0, 1, 2]);
    indices.extend_from_slice(&[0, 1, 2]);

    let batches = [
        PaintBatch { texture: 7, ..everything() },
        PaintBatch { texture: 9, index_offset: 3, ..everything() },
        PaintBatch { texture: 7, index_offset: 6, ..everything() },
    ];

    let runs = plan(&vertices, &indices, &batches, SURFACE).expect("a valid frame");

    let textures: Vec<u32> = runs.iter().map(|run| run.texture).collect();
    assert_eq!(textures, vec![7, 9, 7], "a texture coming back does not rejoin its first run");
}

/// An empty or inverted rectangle means nothing is visible, which an interface says constantly.
#[test]
fn an_inverted_rectangle_draws_nothing_and_is_not_an_error() {
    let (vertices, indices) = triangle();
    let batch = PaintBatch { clip_max_x: 0.0, clip_max_y: 0.0, ..everything() };

    let runs = plan(&vertices, &indices, &[batch], SURFACE).expect("a collapsed panel is normal");

    assert!(runs.is_empty());
}

/// A frame with nothing in it is a frame, not a failure.
#[test]
fn an_empty_frame_is_allowed() {
    let runs = plan(&[], &[], &[], SURFACE).expect("an interface may draw nothing");

    assert!(runs.is_empty());
}

/// A batch reaching past the indices it was given is refused rather than read.
#[test]
fn a_batch_past_the_end_of_the_indices_is_refused() {
    let (vertices, indices) = triangle();
    let batch = PaintBatch { index_count: 6, ..everything() };

    let error = plan(&vertices, &indices, &[batch], SURFACE).expect_err("that would read past it");

    assert!(matches!(error, AbyssError::InvalidPaintFrame(_)), "got {error:?}");
}

/// An index naming a vertex that is not there is refused rather than read.
///
/// The buffers are filled on the other side of an ABI, so this is the check standing between a
/// managed bug and an out-of-bounds read.
#[test]
fn an_index_past_the_end_of_the_vertices_is_refused() {
    let (vertices, _) = triangle();

    let error =
        plan(&vertices, &[0, 1, 9], &[everything()], SURFACE).expect_err("vertex 9 is not there");

    let AbyssError::InvalidPaintFrame(why) = error else {
        panic!("wrong error");
    };
    assert!(why.contains('9'), "the message should name it: {why}");
}

/// An index count that is not a whole number of triangles is refused.
#[test]
fn a_batch_that_is_not_whole_triangles_is_refused() {
    let (vertices, indices) = triangle();
    let batch = PaintBatch { index_count: 2, ..everything() };

    let error = plan(&vertices, &indices, &[batch], SURFACE).expect_err("two is not three");

    assert!(matches!(error, AbyssError::InvalidPaintFrame(_)), "got {error:?}");
}

/// A surface with no pixels in it is refused rather than divided by.
#[test]
fn a_surface_with_no_size_is_refused() {
    let (vertices, indices) = triangle();

    let error = plan(&vertices, &indices, &[everything()], (0.0, 720.0))
        .expect_err("dividing by that would produce infinities in a vertex buffer");

    assert!(matches!(error, AbyssError::InvalidPaintFrame(_)), "got {error:?}");
}

// ---------------------------------------------------------------------------------------------
// The two ends, which need a world
// ---------------------------------------------------------------------------------------------

/// A world with the asset collections and nothing else.
fn headless() -> crate::AbyssWorld {
    crate::AbyssWorld::with(&crate::WorldSetup::assets(None)).expect("assets need no GPU")
}

/// Enabling adds the camera and the white texture every caller can name.
#[test]
fn enabling_provides_a_texture_to_draw_untextured_triangles_with() {
    let mut world = headless();

    assert!(!world.has_paint_texture(WHITE_TEXTURE));
    world.enable_painting().expect("assets are enabled");
    assert!(world.has_paint_texture(WHITE_TEXTURE), "a caller can always name white");
}

/// A texture asked to be drawn as squares is sampled at its nearest texel, however large it is
/// drawn; any other as Bevy samples by default.
#[test]
fn a_texture_is_drawn_as_squares_when_asked() {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    let mut runtime = PaintRuntime::default();

    set_texture_sampled(&mut world, &mut runtime, 7, 1, 1, &[255; 4], true).unwrap();
    set_texture_sampled(&mut world, &mut runtime, 8, 1, 1, &[255; 4], false).unwrap();
    set_texture(&mut world, &mut runtime, 9, 1, 1, &[255; 4]).unwrap();

    let images = world.resource::<Assets<Image>>();
    let sampler = |id: u32| images.get(&runtime.textures[&id]).unwrap().sampler.clone();
    assert!(
        matches!(sampler(7), bevy_image::ImageSampler::Descriptor(ref drawn) if drawn.mag_filter == bevy_image::ImageFilterMode::Nearest),
        "{:?}",
        sampler(7)
    );
    assert!(matches!(sampler(8), bevy_image::ImageSampler::Default));
    assert!(matches!(sampler(9), bevy_image::ImageSampler::Default));
}

/// Enabling twice is the same as enabling once.
#[test]
fn enabling_twice_returns_the_same_camera() {
    let mut world = headless();

    let first = world.enable_painting().expect("assets are enabled");
    let second = world.enable_painting().expect("assets are enabled");

    assert_eq!(first, second);
}

/// Painting before enabling says so rather than doing nothing quietly.
#[test]
fn painting_before_enabling_is_refused() {
    let mut world = headless();
    let (vertices, indices) = triangle();

    let error = world.paint(&vertices, &indices, &[everything()]).expect_err("nowhere to draw");

    assert!(matches!(error, AbyssError::PaintNotEnabled), "got {error:?}");
}

/// A frame reaches a mesh, and the count that comes back is what reached it.
#[test]
fn a_frame_reaches_a_mesh() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    let drawn = world.paint(&vertices, &indices, &[everything()]).expect("a valid frame");

    assert_eq!(drawn, 1);
    assert_eq!(world.painted_triangles(), 1);
    assert_eq!(world.paint_draw_calls(), 1);
}

/// A window with no pixels draws nothing, and says so rather than failing.
///
/// **This is a minimized window, which is an ordinary state and not a mistake.** Reporting it as a
/// failure makes every caller that draws an interface special-case the taskbar, and the one that
/// does not falls over the first time somebody uses it - which is exactly what the editor did.
///
/// What was on screen is taken down as well, so that restoring the window cannot show the frame
/// from before it was minimized.
#[test]
fn a_window_with_no_pixels_draws_nothing() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    world.paint(&vertices, &indices, &[everything()]).expect("a valid frame");
    assert_eq!(world.painted_triangles(), 1);

    minimize(&mut world);

    let drawn = world.paint(&vertices, &indices, &[everything()]).expect("not a failure");

    assert_eq!(drawn, 0, "nothing was drawn");
    assert_eq!(world.painted_triangles(), 0, "and nothing is left over from before");
}

/// Restoring the window draws again, from the same runtime.
///
/// The other half of the claim above: nothing about taking the interface down is one-way, so the
/// frame after a window comes back is an ordinary frame.
#[test]
fn a_window_that_comes_back_draws_again() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    let window = minimize(&mut world);
    world.paint(&vertices, &indices, &[everything()]).expect("not a failure");

    world.bevy_world_mut().entity_mut(window).insert(bevy_window::Window {
        resolution: bevy_window::WindowResolution::new(1280, 720),
        ..Default::default()
    });

    let drawn = world.paint(&vertices, &indices, &[everything()]).expect("a valid frame");

    assert_eq!(drawn, 1);
    assert_eq!(world.paint_draw_calls(), 1);
}

/// Gives the world a primary window of zero by zero, which is what minimizing one looks like.
fn minimize(world: &mut crate::AbyssWorld) -> bevy_ecs::entity::Entity {
    world
        .bevy_world_mut()
        .spawn((
            bevy_window::Window {
                resolution: bevy_window::WindowResolution::new(0, 0),
                ..Default::default()
            },
            bevy_window::PrimaryWindow,
        ))
        .id()
}

/// A texture nobody set is refused, and the frame that named it changes nothing.
#[test]
fn a_frame_naming_an_unknown_texture_is_refused_before_anything_is_drawn() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    world.paint(&vertices, &indices, &[everything()]).expect("the first frame is fine");

    let batch = PaintBatch { texture: 42, ..everything() };
    let error = world.paint(&vertices, &indices, &[batch]).expect_err("42 was never set");

    assert!(matches!(error, AbyssError::InvalidPaintFrame(_)), "got {error:?}");
    assert_eq!(world.painted_triangles(), 1, "the previous frame is still what is on screen");
}

/// A texture arrives, and replacing it at a different size is allowed.
///
/// That is what a font atlas rebuilt for a larger interface does, and nothing else is supposed to
/// notice: the handle stays, so the material and every mesh already drawn with it stay valid.
#[test]
fn a_texture_can_be_replaced_at_a_different_size() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    world.set_paint_texture_sampled(1, 2, 2, &[0xff; 16], false).expect("four white pixels");
    assert!(world.has_paint_texture(1));

    world
        .set_paint_texture_sampled(1, 4, 1, &[0x80; 16], false)
        .expect("the same bytes, a different shape");
    assert!(world.has_paint_texture(1));
}

/// A texture replaced has the material painting it written through, so it is bound again to the
/// texture the image is now: one replaced at another size is a texture of its own, and a material
/// left alone went on painting the first - a preview stuck on the picture it opened with.
#[test]
fn a_texture_replaced_binds_its_material_again() {
    use bevy_ecs::change_detection::DetectChanges;

    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<StandardMaterial>>();
    let mut runtime = PaintRuntime::default();

    set_texture(&mut world, &mut runtime, 3, 2, 2, &[0xff; 16]).expect("four white pixels");
    material_for(&mut world, &runtime.textures, &mut runtime.materials, 3).expect("paintable");
    world.clear_trackers();
    assert!(!world.resource_ref::<Assets<StandardMaterial>>().is_changed());

    set_texture(&mut world, &mut runtime, 3, 4, 1, &[0x80; 16]).expect("another shape");
    assert!(
        world.resource_ref::<Assets<StandardMaterial>>().is_changed(),
        "the material painting it was written through"
    );
}

/// A texture a camera draws into is an image the renderer can target and a material can sample,
/// with no bytes of its own; the same size again is nothing, and another size is the same image.
///
/// That is an editor's Game view: the panel's size is said at every frame.
#[test]
fn a_texture_a_camera_draws_into_keeps_its_handle_as_it_is_resized() {
    use bevy_render::render_resource::TextureUsages;

    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<StandardMaterial>>();
    let mut runtime = PaintRuntime::default();

    let first = set_view_texture(&mut world, &mut runtime, 2, 64, 32).expect("a size");
    let shape = |world: &World| {
        let image = world.resource::<Assets<Image>>().get(&first).expect("kept").clone();
        (image.texture_descriptor.size.width, image.texture_descriptor.size.height, image)
    };

    let (wide, tall, image) = shape(&world);
    assert_eq!((wide, tall), (64, 32));
    assert!(image.texture_descriptor.usage.contains(TextureUsages::RENDER_ATTACHMENT));
    assert!(image.texture_descriptor.usage.contains(TextureUsages::TEXTURE_BINDING));
    assert!(image.data.is_none(), "a camera writes every pixel, so nothing is uploaded");
    assert!(
        !image.copy_on_resize,
        "nor copied when it is resized: the copy needs a usage a target does not have, and wgpu \
         refusing it ended the editor",
    );
    assert!(runtime.has_texture(2), "and it is painted like any other texture");

    material_for(&mut world, &runtime.textures, &mut runtime.materials, 2).expect("paintable");

    let again = set_view_texture(&mut world, &mut runtime, 2, 64, 32).expect("a size");
    assert_eq!(again, first);

    let resized = set_view_texture(&mut world, &mut runtime, 2, 100, 50).expect("a size");
    assert_eq!(resized, first, "the material and every mesh keep the handle");
    assert_eq!((shape(&world).0, shape(&world).1), (100, 50));

    // A texture that held pixels becomes one a camera can draw into.
    set_texture(&mut world, &mut runtime, 3, 1, 1, &[0xff; 4]).expect("one pixel");
    let taken = set_view_texture(&mut world, &mut runtime, 3, 1, 1).expect("a size");
    let image = world.resource::<Assets<Image>>().get(&taken).expect("kept");
    assert!(image.texture_descriptor.usage.contains(TextureUsages::RENDER_ATTACHMENT));

    assert!(set_view_texture(&mut world, &mut runtime, 2, 0, 50).is_err());
    assert!(set_view_texture(&mut world, &mut runtime, NOTHING, 8, 8).is_err());
}

/// What a camera draws is painted whole, whatever alpha its shaders left in it, as a window shows
/// it, and an interface's images by their alpha; a texture changing from one to the other changes
/// how its material lays it.
///
/// A game's shader lighting a far leaf left its mipmap's 0.81 in the pixel's alpha, and the Game
/// view, laying it over the panel's dark background by that, showed a speck on every distant tree.
#[test]
fn what_a_camera_draws_is_painted_whole() {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<StandardMaterial>>();
    let mut runtime = PaintRuntime::default();
    let laid = |world: &World, material: &Handle<StandardMaterial>| {
        world.resource::<Assets<StandardMaterial>>().get(material).expect("kept").alpha_mode
    };

    set_view_texture(&mut world, &mut runtime, 2, 64, 32).expect("a size");
    let view =
        material_for(&mut world, &runtime.textures, &mut runtime.materials, 2).expect("paintable");
    assert_eq!(laid(&world, &view), AlphaMode::Opaque);

    set_texture(&mut world, &mut runtime, 3, 1, 1, &[0xff, 0xff, 0xff, 0x80]).expect("one pixel");
    let icon =
        material_for(&mut world, &runtime.textures, &mut runtime.materials, 3).expect("paintable");
    assert_eq!(laid(&world, &icon), AlphaMode::Blend, "an icon's edge lies over what is behind it");

    set_view_texture(&mut world, &mut runtime, 3, 8, 8).expect("a size");
    assert_eq!(laid(&world, &icon), AlphaMode::Opaque, "painted whole from now on");

    set_texture(&mut world, &mut runtime, 3, 1, 1, &[0xff; 4]).expect("pixels again");
    assert_eq!(laid(&world, &icon), AlphaMode::Blend);
}

/// Pixels that do not describe an image of that size are refused rather than read.
#[test]
fn a_texture_whose_pixels_do_not_match_its_size_is_refused() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let error =
        world.set_paint_texture_sampled(1, 2, 2, &[0xff; 4], false).expect_err("that is one pixel");

    let AbyssError::InvalidPaintFrame(why) = error else {
        panic!("wrong error");
    };
    assert!(why.contains("16"), "the message should say how many bytes it wanted: {why}");
}

/// A frame with fewer draw calls than the last one hides what it is not using.
///
/// Hidden rather than despawned, because despawning is a structural change and an interface's
/// draw-call count moves between frames.
#[test]
fn a_smaller_frame_hides_the_layers_it_no_longer_needs() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");
    world.set_paint_texture_sampled(1, 1, 1, &[0xff; 4], false).expect("one white pixel");

    let (vertices, mut indices) = triangle();
    indices.extend_from_slice(&[0, 1, 2]);

    let two = [everything(), PaintBatch { texture: 1, index_offset: 3, ..everything() }];
    world.paint(&vertices, &indices, &two).expect("a valid frame");
    assert_eq!(world.paint_draw_calls(), 2);

    world.paint(&vertices, &indices[..3], &[everything()]).expect("a valid frame");
    assert_eq!(world.paint_draw_calls(), 1, "the second layer is hidden, not drawing white");
}

/// Painted geometry is not counted as the scene's.
///
/// Without this the editor's own interface would be the largest thing in the readout that is meant
/// to say how much of the game is on screen - which is the same mistake `UiSurface` exists to
/// prevent, made again.
#[test]
fn painted_geometry_is_not_counted_as_something_the_game_drew() {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    world.paint(&vertices, &indices, &[everything()]).expect("a valid frame");

    assert_eq!(world.visible_count(), 0, "an interface is not geometry");
}

// ---------------------------------------------------------------------------------------------
// Windows besides the primary
// ---------------------------------------------------------------------------------------------

/// A world painting into its primary window, with one more window beside it.
fn with_a_second_window() -> (crate::AbyssWorld, u64) {
    let mut world = headless();
    world.enable_painting().expect("assets are enabled");

    let window = world
        .spawn_window((100, 100), (400, 300), 0, 0xff20_1a17, "Inspector")
        .expect("a window with pixels in it");

    (world, window)
}

/// The interface camera drawing into a window, if there is one.
fn camera_of(world: &mut crate::AbyssWorld, window: u64) -> Option<Entity> {
    let target = Entity::from_bits(window);
    let bevy = world.bevy_world_mut();

    let mut cameras = bevy.query::<(Entity, &bevy_camera::RenderTarget)>();
    cameras
        .iter(bevy)
        .find(|(_, drawn)| {
            matches!(drawn, bevy_camera::RenderTarget::Window(bevy_window::WindowRef::Entity(to))
                if *to == target)
        })
        .map(|(camera, _)| camera)
}

/// How many painted entities are on a render layer, and how many of those are showing.
fn painted_on(world: &mut crate::AbyssWorld, layer: usize) -> (usize, usize) {
    let bevy = world.bevy_world_mut();
    let mut painted = bevy
        .query_filtered::<(&RenderLayers, &Visibility), bevy_ecs::prelude::With<PaintSurface>>();

    let on: Vec<Visibility> = painted
        .iter(bevy)
        .filter(|(layers, _)| layers.intersects(&RenderLayers::layer(layer)))
        .map(|(_, visibility)| *visibility)
        .collect();

    (on.len(), on.iter().filter(|visibility| **visibility != Visibility::Hidden).count())
}

/// The render layer a camera draws.
fn layer_of(world: &mut crate::AbyssWorld, camera: Entity) -> usize {
    let layers = world.bevy_world().get::<RenderLayers>(camera).expect("a painting camera");
    layers.iter().next().expect("one layer")
}

/// A second window is drawn by a camera of its own, on a layer nobody else's camera looks at.
///
/// **The layer is the point.** Every painting camera draws whatever is on its layer, so two
/// windows sharing one would each draw both windows' panels - the inspector twice, once where it
/// was torn off and once in the window it was torn from.
#[test]
fn a_second_window_is_drawn_by_a_camera_of_its_own() {
    let (mut world, window) = with_a_second_window();

    let camera = camera_of(&mut world, window).expect("the window has an interface camera");
    let layer = layer_of(&mut world, camera);

    assert!(layer >= FIRST_WINDOW_LAYER);
    assert_ne!(layer, PAINT_RENDER_LAYER);

    let (vertices, indices) = triangle();
    let drawn = world
        .paint_window(window, &vertices, &indices, &[everything()], (400.0, 300.0))
        .expect("a valid frame");

    assert_eq!(drawn, 1);
    assert_eq!(painted_on(&mut world, layer), (1, 1), "one entity, showing, on the window's layer");
    assert_eq!(painted_on(&mut world, PAINT_RENDER_LAYER), (0, 0), "and none in the primary's");
}

/// Windows take layers of their own up to the project's first, which a window's camera would
/// otherwise draw; one more is refused, and its window taken away, while those open stay.
#[test]
fn windows_take_layers_below_the_projects() {
    let (mut world, _) = with_a_second_window();
    let room = crate::render_layers::FIRST_PROJECT - FIRST_WINDOW_LAYER;
    let mut layers = Vec::new();
    for _ in 1..room {
        let window = world
            .spawn_window((100, 100), (400, 300), 0, 0xff20_1a17, "Inspector")
            .expect("a layer of its own");
        let camera = camera_of(&mut world, window).expect("an interface camera");
        layers.push(layer_of(&mut world, camera));
    }
    assert!(layers.iter().all(|layer| *layer < crate::render_layers::FIRST_PROJECT));

    let windows =
        world.bevy_world_mut().query::<&bevy_window::Window>().iter(world.bevy_world()).count();
    assert!(world.spawn_window((100, 100), (400, 300), 0, 0xff20_1a17, "One more").is_err());
    let after =
        world.bevy_world_mut().query::<&bevy_window::Window>().iter(world.bevy_world()).count();
    assert_eq!(after, windows, "the one refused taken away, the others kept");
}

/// A frame for one window leaves every other window's alone.
#[test]
fn a_frame_in_one_window_does_not_touch_another() {
    let (mut world, window) = with_a_second_window();
    let (vertices, indices) = triangle();

    world.paint(&vertices, &indices, &[everything()]).expect("a valid frame");
    world.paint_window(window, &vertices, &indices, &[], (400.0, 300.0)).expect("an empty frame");

    assert_eq!(world.painted_triangles(), 1, "the primary still shows its triangle");
    assert_eq!(world.paint_draw_calls(), 1);

    world
        .paint_window(window, &vertices, &indices, &[everything()], (400.0, 300.0))
        .expect("a valid frame");

    assert_eq!(world.paint_draw_calls(), 2, "draw calls are counted across every window");
}

/// Two windows have two layers, and a closed window's layer goes to the next one opened.
///
/// Lowest-free rather than always-the-next, so an editor that tears panels off and puts them back
/// all afternoon keeps using the same handful of layers.
#[test]
fn a_closed_windows_layer_is_the_next_ones() {
    let (mut world, first) = with_a_second_window();
    let second = world.spawn_window((0, 0), (200, 200), 0, 0, "").expect("a real size");

    let first_camera = camera_of(&mut world, first).expect("a camera");
    let second_camera = camera_of(&mut world, second).expect("a camera");
    let first_layer = layer_of(&mut world, first_camera);
    let second_layer = layer_of(&mut world, second_camera);
    assert_ne!(first_layer, second_layer);

    world.despawn_window(first).expect("a secondary window");
    let third = world.spawn_window((0, 0), (200, 200), 0, 0, "").expect("a real size");

    let third_camera = camera_of(&mut world, third).expect("a camera");
    assert_eq!(layer_of(&mut world, third_camera), first_layer);
}

/// Closing a window takes down its camera and everything that drew into it.
#[test]
fn closing_a_window_takes_down_what_drew_into_it() {
    let (mut world, window) = with_a_second_window();
    let camera = camera_of(&mut world, window).expect("a camera");
    let layer = layer_of(&mut world, camera);

    let (vertices, indices) = triangle();
    world
        .paint_window(window, &vertices, &indices, &[everything()], (400.0, 300.0))
        .expect("a valid frame");

    world.despawn_window(window).expect("a secondary window");

    assert!(world.bevy_world().get_entity(camera).is_err(), "the camera is gone");
    assert_eq!(painted_on(&mut world, layer), (0, 0), "and so is its pool");
    assert!(world.bevy_world().get_entity(Entity::from_bits(window)).is_err(), "and the window");

    assert!(matches!(
        world.paint_window(window, &vertices, &indices, &[everything()], (400.0, 300.0)),
        Err(AbyssError::WindowNotFound(_))
    ));
}

/// A window nobody opened cannot be painted into, and neither can the primary through this door.
#[test]
fn painting_into_a_window_nobody_opened_is_refused() {
    let (mut world, _) = with_a_second_window();
    let (vertices, indices) = triangle();

    for id in [0, 12_345] {
        assert!(matches!(
            world.paint_window(id, &vertices, &indices, &[everything()], (400.0, 300.0)),
            Err(AbyssError::WindowNotFound(_))
        ));
    }
}

/// A frame laid out across nothing draws nothing, in a second window as in the first.
#[test]
fn a_second_window_with_no_pixels_draws_nothing() {
    let (mut world, window) = with_a_second_window();
    let (vertices, indices) = triangle();

    world
        .paint_window(window, &vertices, &indices, &[everything()], (400.0, 300.0))
        .expect("a valid frame");

    let drawn = world
        .paint_window(window, &vertices, &indices, &[everything()], (0.0, 0.0))
        .expect("not a failure");

    assert_eq!(drawn, 0);
    assert_eq!(world.paint_draw_calls(), 0, "and last frame's triangle is taken down");
}

/// A window opened before painting was enabled has no surface, and says so when painted into.
///
/// Rather than growing one on first use: a surface is a camera and a color to clear to, and the
/// color was only ever given when the window was opened.
#[test]
fn a_window_opened_before_painting_has_no_surface() {
    let mut world = headless();
    let window = world.spawn_window((0, 0), (200, 200), 0, 0, "").expect("a real size");
    world.enable_painting().expect("assets are enabled");

    let (vertices, indices) = triangle();
    assert!(matches!(
        world.paint_window(window, &vertices, &indices, &[everything()], (200.0, 200.0)),
        Err(AbyssError::WindowNotFound(_))
    ));
}

/// The interface clears every window the game is not drawn in, and only those.
///
/// **The rule the Scene panel depends on.** In the window the game is drawn in, its camera renders
/// first and the interface composites over it, so clearing there would erase the scene. Everywhere
/// else nothing renders before the interface, so it must clear - including the primary, once the
/// Scene panel has been dragged out of it and taken the game with it.
#[test]
fn the_interface_clears_every_window_the_game_is_not_in() {
    let mut world = headless();
    let bevy = world.bevy_world_mut();
    let mut runtime = PaintRuntime::default();

    let primary = enable(bevy, &mut runtime).expect("assets are enabled");
    let window =
        crate::window::spawn_secondary(bevy, (0, 0), (100, 100), 0, "").expect("a real size");
    attach(bevy, &mut runtime, window, 0xff00_0000).expect("painting is enabled");
    let panel = runtime.windows[&window].camera;

    let clear =
        |bevy: &World, camera: Entity| bevy.get::<Camera>(camera).expect("a camera").clear_color;

    assert!(matches!(clear(bevy, primary), ClearColorConfig::None), "the game clears the primary");
    assert!(matches!(clear(bevy, panel), ClearColorConfig::Custom(_)), "nothing else clears this");

    host_scene(bevy, &mut runtime, Some(window));

    assert!(matches!(clear(bevy, primary), ClearColorConfig::Default));
    assert!(matches!(clear(bevy, panel), ClearColorConfig::None));

    // Closing the window the game was in hands clearing back to the game in the primary.
    detach(bevy, &mut runtime, window);

    assert!(matches!(clear(bevy, primary), ClearColorConfig::None));
    assert_eq!(runtime.scene_window(), None);
}

/// A game that is not drawn anywhere leaves every window's interface to clear it, the window it
/// was drawing into included, and switching it back on puts it back where it was.
///
/// **What closing the Scene panel needs.** The game's camera is switched off rather than drawn
/// into nothing, so the window it was pointed at has nothing underneath its interface any more -
/// and an interface that went on not clearing would show whatever the last frame left there.
#[test]
fn a_hidden_game_leaves_every_window_clearing() {
    let mut world = headless();
    let bevy = world.bevy_world_mut();
    let mut runtime = PaintRuntime::default();

    let primary = enable(bevy, &mut runtime).expect("assets are enabled");
    let window =
        crate::window::spawn_secondary(bevy, (0, 0), (100, 100), 0, "").expect("a real size");
    attach(bevy, &mut runtime, window, 0xff00_0000).expect("painting is enabled");
    let panel = runtime.windows[&window].camera;

    let clear =
        |bevy: &World, camera: Entity| bevy.get::<Camera>(camera).expect("a camera").clear_color;

    host_scene(bevy, &mut runtime, Some(window));
    show_scene(bevy, &mut runtime, false);

    assert!(!runtime.scene_shown());
    assert!(matches!(clear(bevy, primary), ClearColorConfig::Default));
    assert!(matches!(clear(bevy, panel), ClearColorConfig::Custom(_)), "nothing is under it now");
    assert_eq!(runtime.scene_window(), Some(window), "where it was pointed is kept");

    show_scene(bevy, &mut runtime, true);

    assert!(matches!(clear(bevy, panel), ClearColorConfig::None), "back where it was");
    assert!(matches!(clear(bevy, primary), ClearColorConfig::Default));
}

/// A texture showing an image of the world's paints that image, as it is at each frame: its
/// material is pointed at it, whole where the GPU fills it, and at another image as it is shown
/// one; the id kept for nothing is refused.
#[test]
fn a_texture_showing_an_image_paints_it_whole() {
    let mut world = World::new();
    world.init_resource::<Assets<Image>>();
    world.init_resource::<Assets<StandardMaterial>>();
    let mut runtime = PaintRuntime::default();
    let file = crate::render_texture::RenderTextureFile {
        mipmaps: true,
        ..crate::render_texture::RenderTextureFile::default()
    };
    let size = bevy_math::UVec2::new(64, 64);
    let (picture, other) = {
        let mut images = world.resource_mut::<Assets<Image>>();
        (
            images.add(crate::render_texture::picture(&file, size)),
            images.add(Image::new_fill(
                Extent3d { width: 1, height: 1, depth_or_array_layers: 1 },
                TextureDimension::D2,
                &[255; 4],
                TextureFormat::Rgba8UnormSrgb,
                RenderAssetUsages::default(),
            )),
        )
    };

    show_image(&mut world, &mut runtime, 4, picture.clone()).expect("shown");
    assert!(runtime.has_texture(4));
    let material = material_for(&mut world, &runtime.textures, &mut runtime.materials, 4).unwrap();
    let shown = |world: &World| {
        let materials = world.resource::<Assets<StandardMaterial>>();
        let shown = materials.get(&material).expect("kept");
        (shown.base_color_texture.clone(), shown.alpha_mode)
    };
    assert_eq!(shown(&world), (Some(picture.clone()), AlphaMode::Opaque), "filled on the GPU");

    show_image(&mut world, &mut runtime, 4, other.clone()).expect("shown");
    assert_eq!(shown(&world), (Some(other), AlphaMode::Blend), "an image of pixels");
    assert!(show_image(&mut world, &mut runtime, NOTHING, picture).is_err());
}
