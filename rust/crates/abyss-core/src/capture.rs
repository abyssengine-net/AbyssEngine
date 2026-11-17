//! A screenshot of the game as an editor's Game view draws it: saved as a PNG or a JPEG, put on
//! the clipboard, or both. Only the editor takes them, so a game's executable is built without it.
//!
//! **At the Game view's own size** a screenshot is a copy of the image the panel shows
//! ([`crate::render::GameView`]), as the frame after it was asked for leaves it.
//!
//! **At a size of its own, or supersampled,** the game's cameras draw into an image of its own
//! instead, for [`SETTLE_FRAMES`] frames before the picture is taken, so a game's interface is laid
//! out and its text set for that size first; the panel shows its last frame meanwhile, as nothing
//! draws into it. Supersampled `n` times, that image is `n` times as wide and as high at `n` times
//! the scale, so the game is laid out and framed as it is at the size asked for — a camera's
//! projection is worked out from its logical size (bevy_render 0.19.1, `src/camera.rs:425-429`) —
//! and drawn with `n` by `n` pixels for each of the picture's, which are averaged in linear light
//! as it is scaled down. The camera's own anti-aliasing is kept: the picture is the game's.
//!
//! **Taken by Bevy's `Screenshot`** (bevy_render 0.19.1, `src/view/window/screenshot.rs`), which
//! copies an image to the CPU a frame or two after it is drawn. Scaling it down, writing the PNG
//! and setting the clipboard are done on a thread of their own, and [`take_finished`] says which
//! screenshots have been, and whether each was kept; why one was not is in the log.

use std::collections::VecDeque;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex, PoisonError};

use bevy_app::App;
use bevy_asset::Assets;
use bevy_camera::{ImageRenderTarget, RenderTarget};
use bevy_ecs::entity::Entity;
use bevy_ecs::observer::On;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::ResMut;
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_math::UVec2;
use bevy_render::render_resource::TextureFormat;
use bevy_render::view::screenshot::{Screenshot, ScreenshotCaptured};

use crate::error::{AbyssError, AbyssResult};
use crate::render::GameView;

/// The frames the game's cameras draw into a screenshot's own image before it is taken: one for
/// the cameras to be pointed at it and the interface laid out for its size, and two more for what
/// is worked out a frame after what it follows, as a Pixel Perfect Camera's picture is.
pub const SETTLE_FRAMES: u32 = 3;

/// The most a screenshot is supersampled: 4 by 4 pixels drawn for each of its own.
pub const MOST_SUPERSAMPLED: u32 = 4;

/// The quality a screenshot saved as a JPEG is encoded at, of 100: what a store page's pictures are
/// kept at, its blocks not seen at the size it is shown.
pub const JPEG_QUALITY: u8 = 92;

/// The widest and highest image most GPUs draw into, which is what one that says none is taken to.
const DEFAULT_LIMIT: u32 = 8192;

/// A screenshot that has been taken, and whether it was kept: saved, copied, or both, as asked.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Finished {
    /// The number [`take`] gave it.
    pub id: u32,
    /// Whether it was saved and copied as asked; why not is in the log.
    pub kept: bool,
}

/// Where a screenshot goes once it is taken.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Keeping {
    /// The file it is saved as, a PNG or a JPEG by its extension, its folder made where it is not
    /// there; none for one only copied.
    pub path: Option<PathBuf>,
    /// Whether it is put on the clipboard.
    pub copy: bool,
}

/// The screenshots asked for and not yet taken, in order, and those taken since they were last
/// asked about.
#[derive(Resource, Default)]
pub struct Captures {
    next: u32,
    waiting: VecDeque<Waiting>,
    finished: Arc<Mutex<VecDeque<Finished>>>,
}

/// A screenshot asked for: where it is drawn, how long until it is taken, and where it goes.
struct Waiting {
    id: u32,
    /// The image it is taken of and the scale it is drawn at: the panel's, or one of its own.
    target: ImageRenderTarget,
    /// Whether the game's cameras are pointed at an image made for it.
    own: bool,
    supersample: u32,
    frames: u32,
    /// The entity asking Bevy for the picture, once it has.
    shot: Option<Entity>,
    keeping: Keeping,
}

/// Has what takes screenshots run in an app that draws.
pub fn install_rendering(app: &mut App) {
    app.init_resource::<Captures>();
    // Before the game's cameras are pointed where the Game view says, in `PostUpdate`
    // (`crate::render`).
    app.add_systems(bevy_app::PreUpdate, advance);
}

/// Asks for a screenshot of the game, `width` by `height` pixels — the Game view's own size and
/// scale where either is zero — drawn `supersample` times as wide and as high and scaled down, and
/// kept as `keeping` says; and gives the number [`take_finished`] will say it by.
///
/// # Errors
///
/// [`AbyssError::InvalidScreenshot`] with no Game view, with no camera of the game's drawing, for
/// a supersample outside 1 to [`MOST_SUPERSAMPLED`], for nowhere to keep it, and for an image
/// wider or higher than the GPU draws.
pub fn take(
    world: &mut World,
    width: u32,
    height: u32,
    supersample: u32,
    keeping: Keeping,
) -> AbyssResult<u32> {
    let refused = |why: String| AbyssError::InvalidScreenshot(why);

    if keeping.path.is_none() && !keeping.copy {
        return Err(refused(
            "a screenshot needs a file to be saved as or the clipboard to go to".into(),
        ));
    }
    if let Some(path) = &keeping.path
        && format_of(path).is_none()
    {
        return Err(refused(format!(
            "a screenshot is saved as a PNG or a JPEG, which {} is not",
            path.display()
        )));
    }
    if !(1..=MOST_SUPERSAMPLED).contains(&supersample) {
        return Err(refused(format!(
            "a screenshot is supersampled 1 to {MOST_SUPERSAMPLED} times, not {supersample}"
        )));
    }

    let shown = world
        .get_resource::<GameView>()
        .and_then(GameView::shown)
        .cloned()
        .ok_or_else(|| refused("there is no Game view to take a picture of".into()))?;
    if crate::render::game_cameras(world) == 0 {
        return Err(refused(
            "no camera of the game's is drawing, so there is nothing to take a picture of".into(),
        ));
    }

    let automatic = width == 0 || height == 0;
    let (size, scale) = if automatic {
        let images = world.get_resource::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let image = images
            .get(&shown.handle)
            .ok_or_else(|| refused("the Game view has not been drawn yet".into()))?;
        (image.size(), shown.scale_factor)
    } else {
        (UVec2::new(width, height), 1.0)
    };

    let drawn = size * supersample;
    let limit = world
        .get_resource::<bevy_render::renderer::RenderDevice>()
        .map_or(DEFAULT_LIMIT, |device| device.limits().max_texture_dimension_2d);
    if drawn.x > limit || drawn.y > limit {
        return Err(refused(format!(
            "a {} × {} screenshot supersampled {supersample} times is drawn {} × {}, past the {limit} \
             pixels across this GPU draws: supersample it less, or take it smaller",
            size.x, size.y, drawn.x, drawn.y
        )));
    }

    let own = !automatic || supersample > 1;
    let target = if own {
        let mut images =
            world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
        let handle = images.add(crate::paint::view_image(drawn.x, drawn.y));
        ImageRenderTarget { handle, scale_factor: scale * supersample as f32 }
    } else {
        shown
    };

    let mut captures = world.get_resource_or_init::<Captures>();
    captures.next += 1;
    let id = captures.next;
    captures.waiting.push_back(Waiting {
        id,
        target,
        own,
        supersample,
        frames: if own { SETTLE_FRAMES } else { 0 },
        shot: None,
        keeping,
    });

    Ok(id)
}

/// The oldest screenshot taken since this was last asked, or `None` where none has been.
pub fn take_finished(world: &World) -> Option<Finished> {
    let captures = world.get_resource::<Captures>()?;
    captures.finished.lock().unwrap_or_else(PoisonError::into_inner).pop_front()
}

/// How many screenshots are asked for and not yet taken.
pub fn waiting(world: &World) -> usize {
    world.get_resource::<Captures>().map_or(0, |captures| captures.waiting.len())
}

/// Moves the oldest screenshot asked for on by a frame: the game's cameras pointed at its own image
/// while it settles, the picture asked of Bevy once it has, and the cameras pointed back at the
/// panel the frame after, when the frame it is taken of has been drawn.
fn advance(world: &mut World) {
    let Some(mut captures) = world.get_resource_mut::<Captures>() else {
        return;
    };
    let Some(front) = captures.waiting.front_mut() else {
        return;
    };

    let (drawn_into, ask) = match front.shot {
        Some(_) => (None, None),
        None if front.frames > 0 => {
            front.frames -= 1;
            (front.own.then(|| front.target.clone()), None)
        }
        None => (front.own.then(|| front.target.clone()), Some((front.id, front.target.clone()))),
    };

    if let Some(mut view) = world.get_resource_mut::<GameView>()
        && view.captured() != drawn_into.as_ref()
    {
        view.capture(drawn_into);
    }

    if let Some((id, target)) = ask {
        let shot = world.spawn(Screenshot(RenderTarget::Image(target))).observe(taken).id();
        if let Some(mut captures) = world.get_resource_mut::<Captures>()
            && let Some(waiting) = captures.waiting.iter_mut().find(|waiting| waiting.id == id)
        {
            waiting.shot = Some(shot);
        }
    }
}

/// Bevy has the picture: the screenshot it was asked for is no longer waiting, and its pixels are
/// scaled down and kept on a thread of their own.
fn taken(
    mut captured: On<ScreenshotCaptured>,
    mut captures: ResMut<Captures>,
    view: Option<ResMut<GameView>>,
) {
    let shot = captured.event().entity;
    let Some(at) = captures.waiting.iter().position(|waiting| waiting.shot == Some(shot)) else {
        return;
    };
    let Some(waiting) = captures.waiting.remove(at) else {
        return;
    };

    // Pointed back already, unless the frame it was taken of came at once.
    if let Some(mut view) = view
        && waiting.own
        && view.captured() == Some(&waiting.target)
    {
        view.capture(None);
    }

    let image = &mut captured.event_mut().image;
    let size = image.size();
    let format = image.texture_descriptor.format;
    let pixels = image.data.take().unwrap_or_default();
    let finished = Arc::clone(&captures.finished);
    let Waiting { id, supersample, keeping, .. } = waiting;

    let work = move || {
        let kept = develop(&pixels, format, size, supersample, &keeping);
        if let Err(why) = &kept {
            bevy_log::warn!("The screenshot was not kept: {why}");
        }
        finished
            .lock()
            .unwrap_or_else(PoisonError::into_inner)
            .push_back(Finished { id, kept: kept.is_ok() });
    };

    if let Err(why) = std::thread::Builder::new().name("abyss-screenshot".into()).spawn(work) {
        bevy_log::warn!("The screenshot was not kept: no thread to keep it on ({why})");
        captures
            .finished
            .lock()
            .unwrap_or_else(PoisonError::into_inner)
            .push_back(Finished { id, kept: false });
    }
}

/// Makes the picture of what was drawn and keeps it: scaled down `supersample` times, saved as a
/// PNG where `keeping` names a file and put on the clipboard where it says so. Says what it did in
/// the log.
fn develop(
    pixels: &[u8],
    format: TextureFormat,
    size: UVec2,
    supersample: u32,
    keeping: &Keeping,
) -> Result<(), String> {
    let rgba = rgba(pixels, format, size)?;
    let (rgba, size) = scaled_down(&rgba, size, supersample);

    if let Some(path) = &keeping.path {
        save(&rgba, size, path)?;
    }
    if keeping.copy {
        crate::clipboard::set_image(size.x, size.y, rgba)
            .map_err(|why| format!("it could not be copied: {why}"))?;
    }

    let said = match (&keeping.path, keeping.copy) {
        (Some(path), true) => format!("saved as {} and copied", path.display()),
        (Some(path), false) => format!("saved as {}", path.display()),
        (None, _) => "copied".to_owned(),
    };
    bevy_log::info!("A {} × {} screenshot {said}", size.x, size.y);
    Ok(())
}

/// Writes the picture as a PNG, its folder made where it is not there, without its alpha: what a
/// camera leaves there is not what a window shows.
fn save(rgba: &[u8], size: UVec2, path: &Path) -> Result<(), String> {
    if let Some(folder) = path.parent().filter(|folder| !folder.as_os_str().is_empty()) {
        std::fs::create_dir_all(folder)
            .map_err(|why| format!("its folder {} could not be made: {why}", folder.display()))?;
    }

    let rgb: Vec<u8> =
        rgba.as_chunks::<4>().0.iter().flat_map(|pixel| [pixel[0], pixel[1], pixel[2]]).collect();
    let written = match format_of(path) {
        Some(image::ImageFormat::Jpeg) => {
            std::fs::File::create(path).map_err(image::ImageError::IoError).and_then(|file| {
                let mut encoder = image::codecs::jpeg::JpegEncoder::new_with_quality(
                    std::io::BufWriter::new(file),
                    JPEG_QUALITY,
                );
                encoder.encode(&rgb, size.x, size.y, image::ExtendedColorType::Rgb8)
            })
        }
        Some(format) => image::save_buffer_with_format(
            path,
            &rgb,
            size.x,
            size.y,
            image::ExtendedColorType::Rgb8,
            format,
        ),
        None => return Err(format!("{} is neither a PNG nor a JPEG", path.display())),
    };
    written.map_err(|why| format!("{} could not be written: {why}", path.display()))
}

/// What a screenshot's file is by its extension: a PNG, a JPEG, or neither.
fn format_of(path: &Path) -> Option<image::ImageFormat> {
    match path.extension()?.to_str()?.to_ascii_lowercase().as_str() {
        "png" => Some(image::ImageFormat::Png),
        "jpg" | "jpeg" => Some(image::ImageFormat::Jpeg),
        _ => None,
    }
}

/// The pixels as RGBA, sRGB, each opaque, from what a camera drew in `format`.
fn rgba(pixels: &[u8], format: TextureFormat, size: UVec2) -> Result<Vec<u8>, String> {
    let count = size.x as usize * size.y as usize;
    if pixels.len() != count * 4 {
        return Err(format!(
            "{} bytes came back for a {} × {} picture",
            pixels.len(),
            size.x,
            size.y
        ));
    }

    let order: [usize; 3] = match format {
        TextureFormat::Rgba8UnormSrgb => [0, 1, 2],
        TextureFormat::Bgra8UnormSrgb => [2, 1, 0],
        other => return Err(format!("a picture drawn as {other:?} cannot be kept")),
    };

    Ok(pixels
        .as_chunks::<4>()
        .0
        .iter()
        .flat_map(|pixel| [pixel[order[0]], pixel[order[1]], pixel[order[2]], u8::MAX])
        .collect())
}

/// The picture `supersample` times narrower and lower, each pixel the average of the `supersample`
/// by `supersample` it stands for, taken in linear light, as light adds up, rather than in sRGB,
/// where an edge averaged comes out darker than it is.
fn scaled_down(rgba: &[u8], size: UVec2, supersample: u32) -> (Vec<u8>, UVec2) {
    if supersample <= 1 {
        return (rgba.to_vec(), size);
    }

    let n = supersample as usize;
    let (width, height) = (size.x as usize, size.y as usize);
    let (small_width, small_height) = (width / n, height / n);
    let linear: [f32; 256] = std::array::from_fn(|value| to_linear(value as f32 / 255.0));
    let samples = (n * n) as f32;

    let mut out = Vec::with_capacity(small_width * small_height * 4);
    for y in 0..small_height {
        for x in 0..small_width {
            let mut sum = [0.0f32; 3];
            for dy in 0..n {
                let row = ((y * n + dy) * width + x * n) * 4;
                for dx in 0..n {
                    let at = row + dx * 4;
                    for (channel, total) in sum.iter_mut().enumerate() {
                        *total += linear[rgba[at + channel] as usize];
                    }
                }
            }
            for total in sum {
                out.push((to_srgb(total / samples) * 255.0).round().clamp(0.0, 255.0) as u8);
            }
            out.push(u8::MAX);
        }
    }

    (out, UVec2::new(small_width as u32, small_height as u32))
}

/// An sRGB value from 0 to 1 as the light it stands for.
fn to_linear(value: f32) -> f32 {
    if value <= 0.04045 { value / 12.92 } else { ((value + 0.055) / 1.055).powf(2.4) }
}

/// Light from 0 to 1 as the sRGB value that stands for it.
fn to_srgb(value: f32) -> f32 {
    if value <= 0.003_130_8 { value * 12.92 } else { 1.055 * value.powf(1.0 / 2.4) - 0.055 }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A world with a Game view of `width` by `height` at `scale` and a camera of the game's, as an
    /// editor's is, but nothing drawing it.
    fn world_with_view(width: u32, height: u32, scale: f32) -> World {
        let mut world = World::new();
        world.init_resource::<Assets<Image>>();
        world.init_resource::<GameView>();
        let handle =
            world.resource_mut::<Assets<Image>>().add(crate::paint::view_image(width, height));
        crate::render::show_game_in(&mut world, handle, scale).expect("a scale of its own");
        world.spawn(bevy_camera::Camera::default());
        world
    }

    fn saved(path: &str) -> Keeping {
        Keeping { path: Some(PathBuf::from(path)), copy: false }
    }

    #[test]
    fn black_and_white_averaged_in_linear_light_is_a_middle_grey_lighter_than_half() {
        // A 2 by 2 block of two black pixels and two white ones, scaled down to one.
        let block = [0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0, 0, 0, 255];
        let (one, size) = scaled_down(&block, UVec2::new(2, 2), 2);
        assert_eq!(size, UVec2::ONE);
        // Half the light is 188 in sRGB; averaging the sRGB values would give 128, an edge too dark.
        assert_eq!(&one, &[188, 188, 188, 255]);
    }

    #[test]
    fn a_color_all_over_is_the_same_color_scaled_down() {
        let pink = [243u8, 223, 232, 255];
        let picture: Vec<u8> = pink.iter().copied().cycle().take(4 * 4 * 4).collect();
        let (small, size) = scaled_down(&picture, UVec2::new(4, 4), 4);
        assert_eq!(size, UVec2::ONE);
        assert_eq!(&small, &pink);
    }

    #[test]
    fn bgra_is_read_as_rgba_and_every_pixel_made_opaque() {
        let drawn = [10, 20, 30, 0, 40, 50, 60, 128];
        assert_eq!(
            rgba(&drawn, TextureFormat::Bgra8UnormSrgb, UVec2::new(2, 1)).unwrap(),
            [30, 20, 10, 255, 60, 50, 40, 255]
        );
        assert_eq!(
            rgba(&drawn, TextureFormat::Rgba8UnormSrgb, UVec2::new(2, 1)).unwrap(),
            [10, 20, 30, 255, 40, 50, 60, 255]
        );
        assert!(rgba(&drawn, TextureFormat::Rgba16Float, UVec2::new(1, 1)).is_err());
        assert!(rgba(&drawn, TextureFormat::Rgba8UnormSrgb, UVec2::new(3, 1)).is_err());
    }

    #[test]
    fn a_png_is_written_in_a_folder_made_for_it_without_alpha() {
        let folder = std::env::temp_dir().join(format!("abyss-screenshot-{}", std::process::id()));
        let path = folder.join("DressUpMe").join("shot.png");
        let _ = std::fs::remove_dir_all(&folder);

        let picture = [255, 0, 0, 7, 0, 255, 0, 7];
        develop(
            &picture,
            TextureFormat::Rgba8UnormSrgb,
            UVec2::new(2, 1),
            1,
            &saved(path.to_str().unwrap()),
        )
        .unwrap();

        let read = image::open(&path).unwrap();
        assert_eq!((read.width(), read.height()), (2, 1));
        assert_eq!(read.color(), image::ColorType::Rgb8);
        assert_eq!(read.to_rgb8().into_raw(), [255, 0, 0, 0, 255, 0]);
        let _ = std::fs::remove_dir_all(&folder);
    }

    #[test]
    fn a_jpeg_is_written_where_its_file_says_one() {
        let folder =
            std::env::temp_dir().join(format!("abyss-screenshot-jpeg-{}", std::process::id()));
        let path = folder.join("shot.JPG");
        let _ = std::fs::remove_dir_all(&folder);

        let pink: Vec<u8> =
            [243u8, 223, 232, 255].iter().copied().cycle().take(16 * 8 * 4).collect();
        develop(
            &pink,
            TextureFormat::Rgba8UnormSrgb,
            UVec2::new(16, 8),
            1,
            &saved(path.to_str().unwrap()),
        )
        .unwrap();

        let read = image::ImageReader::open(&path).unwrap().with_guessed_format().unwrap();
        assert_eq!(read.format(), Some(image::ImageFormat::Jpeg));
        let read = read.decode().unwrap().to_rgb8();
        assert_eq!((read.width(), read.height()), (16, 8));
        // Near the pink it was, as a JPEG keeps a color all over.
        let pixel = read.get_pixel(4, 4).0;
        assert!(
            pixel.iter().zip([243u8, 223, 232]).all(|(got, was)| got.abs_diff(was) <= 3),
            "{pixel:?}"
        );
        let _ = std::fs::remove_dir_all(&folder);
    }

    #[test]
    fn a_screenshot_at_the_views_own_size_is_taken_of_its_image_at_once() {
        let mut world = world_with_view(640, 360, 1.5);
        let shown = world.resource::<GameView>().shown().cloned().unwrap();

        let id = take(&mut world, 0, 0, 1, saved("shot.png")).unwrap();
        assert_eq!(id, 1);
        advance(&mut world);

        // Nothing pointed elsewhere, and Bevy asked for the panel's own picture.
        assert_eq!(world.resource::<GameView>().captured(), None);
        let mut shots = world.query::<&Screenshot>();
        let asked: Vec<_> = shots
            .iter(&world)
            .map(|shot| match &shot.0 {
                RenderTarget::Image(image) => Some(image.clone()),
                _ => None,
            })
            .collect();
        assert_eq!(asked, [Some(shown)]);
    }

    #[test]
    fn one_supersampled_is_drawn_larger_at_a_larger_scale_for_a_few_frames_then_the_cameras_come_back()
     {
        let mut world = world_with_view(640, 360, 1.5);
        take(&mut world, 0, 0, 2, saved("shot.png")).unwrap();

        for _ in 0..SETTLE_FRAMES {
            advance(&mut world);
            let target = world.resource::<GameView>().target().cloned().unwrap();
            let size = world.resource::<Assets<Image>>().get(&target.handle).unwrap().size();
            assert_eq!((size, target.scale_factor), (UVec2::new(1280, 720), 3.0));
            assert_eq!(
                world.query::<&Screenshot>().iter(&world).count(),
                0,
                "taken before it settled"
            );
        }

        // Taken of its own image the frame after, and the panel's drawn into again the frame after that.
        advance(&mut world);
        assert_eq!(world.query::<&Screenshot>().iter(&world).count(), 1);
        assert!(world.resource::<GameView>().captured().is_some());
        advance(&mut world);
        assert_eq!(world.resource::<GameView>().captured(), None);
        assert_eq!(world.resource::<GameView>().target(), world.resource::<GameView>().shown());
        assert_eq!(waiting(&world), 1, "waiting for Bevy's picture");
    }

    #[test]
    fn one_of_a_size_of_its_own_is_laid_out_at_that_size() {
        let mut world = world_with_view(640, 360, 1.5);
        take(&mut world, 1920, 1080, 1, saved("shot.png")).unwrap();
        advance(&mut world);

        let target = world.resource::<GameView>().target().cloned().unwrap();
        let size = world.resource::<Assets<Image>>().get(&target.handle).unwrap().size();
        assert_eq!((size, target.scale_factor), (UVec2::new(1920, 1080), 1.0));
    }

    #[test]
    fn what_cannot_be_taken_is_said() {
        let said = |result: AbyssResult<u32>| match result {
            Err(AbyssError::InvalidScreenshot(why)) => why,
            other => panic!("expected a refusal, got {other:?}"),
        };

        let mut world = World::new();
        world.init_resource::<Assets<Image>>();
        assert!(said(take(&mut world, 0, 0, 1, saved("a.png"))).contains("no Game view"));

        let mut world = world_with_view(640, 360, 1.0);
        assert!(
            said(take(&mut world, 0, 0, 3 + MOST_SUPERSAMPLED, saved("a.png")))
                .contains("1 to 4 times")
        );
        assert!(
            said(take(&mut world, 0, 0, 1, Keeping { path: None, copy: false })).contains("a file")
        );
        assert!(said(take(&mut world, 5000, 3000, 2, saved("a.png"))).contains("10000 × 6000"));
        assert!(said(take(&mut world, 0, 0, 1, saved("a.bmp"))).contains("a PNG or a JPEG"));

        let cameras: Vec<Entity> = world
            .query_filtered::<Entity, bevy_ecs::query::With<bevy_camera::Camera>>()
            .iter(&world)
            .collect();
        for camera in cameras {
            world.despawn(camera);
        }
        assert!(said(take(&mut world, 0, 0, 1, saved("a.png"))).contains("no camera"));
    }
}
