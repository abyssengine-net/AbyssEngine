use super::*;

fn folder(name: &str) -> std::path::PathBuf {
    let root =
        std::env::temp_dir().join(format!("abyss-icon-layers-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    root
}

/// Writes an image `side` square, each pixel what `pixel` says of it.
fn square(path: &Path, side: u32, pixel: impl Fn(u32, u32) -> [u8; 4]) {
    RgbaImage::from_fn(side, side, |x, y| Rgba(pixel(x, y))).save(path).unwrap();
}

/// Whether a pixel is within what scaling rings by of what was painted.
fn near(pixel: [u8; 4], want: [u8; 4]) -> bool {
    pixel.iter().zip(want).all(|(got, want)| got.abs_diff(want) <= 8)
}

fn decoded(bytes: &[u8]) -> RgbaImage {
    image::load_from_memory_with_format(bytes, image::ImageFormat::Png).unwrap().to_rgba8()
}

/// A Mac's icon is the plate in the middle of its canvas, the background filling it to its curve
/// and the foreground over it; outside the curve, at the plate's corners, only its shadow, which
/// lies under it and a little lower; and nothing at the canvas's corners. At a smaller size, the
/// same picture.
#[test]
fn a_mac_icon_is_its_layers_on_the_plate() {
    let root = folder("mac");
    let dot = root.join("dot.png");
    // A red dot in the middle of a clear square: a foreground keeping its own margin.
    square(&dot, 64, |x, y| {
        if (24..40).contains(&x) && (24..40).contains(&y) { [255, 0, 0, 255] } else { [0, 0, 0, 0] }
    });

    let icon = decoded(&mac(Background::Color([30, 40, 70, 255]), Some(&dot), 1024).unwrap());
    assert_eq!((icon.width(), icon.height()), (1024, 1024));
    assert_eq!(icon.get_pixel(512, 512).0, [255, 0, 0, 255], "the foreground in the middle");
    assert_eq!(icon.get_pixel(512, 200).0, [30, 40, 70, 255], "the background around it");
    assert_eq!(icon.get_pixel(10, 10)[3], 0, "nothing at the canvas's corner");

    // Inside the plate's square, outside its curve: no plate, a shadow at most.
    let corner = icon.get_pixel(108, 108);
    assert!(corner[3] < 60 && corner[0] < 10, "{corner:?}");
    // Under the plate's bottom edge, its shadow.
    assert!(icon.get_pixel(512, 930)[3] > 0, "the shadow under it");
    assert_eq!(icon.get_pixel(512, 1010)[3], 0, "and nothing far below");

    let small = decoded(&mac(Background::Color([30, 40, 70, 255]), None, 32).unwrap());
    assert_eq!((small.width(), small.height()), (32, 32));
    assert!(small.get_pixel(16, 6)[3] > 200, "{:?}", small.get_pixel(16, 6));
    let _ = std::fs::remove_dir_all(&root);
}

/// An image as a Mac icon's background fills the plate, its middle kept, a foreground or none.
#[test]
fn a_mac_icons_background_may_be_an_image() {
    let root = folder("mac-image");
    let halves = root.join("halves.png");
    square(&halves, 100, |x, _| if x < 50 { [0, 200, 0, 255] } else { [0, 0, 200, 255] });

    let icon = mac_pixels(Background::Image(&halves), None, 1024).unwrap();
    assert_eq!(icon.get_pixel(300, 512).0, [0, 200, 0, 255]);
    assert_eq!(icon.get_pixel(724, 512).0, [0, 0, 200, 255]);
    let _ = std::fs::remove_dir_all(&root);
}

/// An iOS icon is its layers filling the whole square, corner to corner, with no alpha channel: the
/// foreground over the background, and white where a clear background leaves it clear, as iOS cuts
/// the square itself and App Store Connect refuses an icon with an alpha channel.
#[test]
fn an_ios_icon_is_its_layers_filling_an_opaque_square() {
    let root = folder("ios");
    let dot = root.join("dot.png");
    square(&dot, 64, |x, y| {
        if (24..40).contains(&x) && (24..40).contains(&y) { [255, 0, 0, 255] } else { [0, 0, 0, 0] }
    });
    let clear = root.join("clear.png");
    square(&clear, 8, |x, _| if x < 4 { [0, 0, 200, 128] } else { [0, 0, 0, 0] });

    let icon = decoded(&ios(Background::Color([30, 40, 70, 255]), Some(&dot), 1024).unwrap());
    assert_eq!((icon.width(), icon.height()), (1024, 1024));
    assert_eq!(icon.get_pixel(512, 512).0, [255, 0, 0, 255], "the foreground in the middle");
    assert_eq!(icon.get_pixel(0, 0).0, [30, 40, 70, 255], "the background to the very corner");
    assert_eq!(icon.get_pixel(1023, 1023).0, [30, 40, 70, 255]);

    let png = ios(Background::Image(&clear), None, 64).unwrap();
    let read = image::load_from_memory_with_format(&png, image::ImageFormat::Png).unwrap();
    assert_eq!(read.color(), image::ColorType::Rgb8, "red, green and blue alone");
    let flattened = read.to_rgba8();
    assert!(near(flattened.get_pixel(60, 32).0, [255, 255, 255, 255]), "white under what is clear");
    assert!(near(flattened.get_pixel(4, 32).0, [127, 127, 227, 255]), "half blue over white");
    assert!(ios(Background::Color([0, 0, 0, 255]), None, 0).is_err());
    let _ = std::fs::remove_dir_all(&root);
}

/// The iOS icon the editor shows is the same square cut as a home screen cuts it: clear at its
/// corners, whole in its middle and along the middle of each side.
#[test]
fn an_ios_icon_is_shown_cut_by_its_rounded_shape() {
    let shown = ios_preview(Background::Color([30, 40, 70, 255]), None, 128).unwrap();

    assert_eq!(shown.get_pixel(1, 1)[3], 0, "clear at the corner");
    assert_eq!(shown.get_pixel(64, 64).0, [30, 40, 70, 255]);
    assert_eq!(shown.get_pixel(64, 1)[3], 255, "whole along the side");
    assert_eq!(shown.get_pixel(1, 64)[3], 255);
}

/// A Mac layer of Apple's newer layers is a background's image filling it, stretched to the square
/// as the plate takes it, or a foreground's fitted in it, its shape kept, clear around it.
#[test]
fn a_mac_layer_fills_it_or_is_fitted_in_it() {
    let root = folder("mac-layer");
    let wide = root.join("wide.png");
    RgbaImage::from_pixel(64, 32, Rgba([30, 90, 200, 255])).save(&wide).unwrap();

    let background = decoded(&mac_layer(&wide, 256, false).unwrap());
    assert_eq!((background.width(), background.height()), (256, 256));
    assert!(near(background.get_pixel(128, 4).0, [30, 90, 200, 255]), "filling it to the top");

    let foreground = decoded(&mac_layer(&wide, 256, true).unwrap());
    assert_eq!(foreground.get_pixel(128, 4).0[3], 0, "clear above it");
    assert!(near(foreground.get_pixel(128, 128).0, [30, 90, 200, 255]), "in its middle");
    assert!(near(foreground.get_pixel(2, 128).0, [30, 90, 200, 255]), "as wide as the square");
    let _ = std::fs::remove_dir_all(&root);
}

/// An Android layer is its image filling the layer at a density's size; a game's own square icon,
/// inset, fills the middle 72 dp the launcher shows, its edge carried out to the layer's.
#[test]
fn an_android_layer_fills_it_or_its_shown_middle() {
    let root = folder("android");
    let framed = root.join("framed.png");
    // White inside a yellow frame four pixels wide.
    square(&framed, 64, |x, y| {
        if x < 4 || y < 4 || x >= 60 || y >= 60 { [250, 200, 0, 255] } else { [255, 255, 255, 255] }
    });

    let whole = decoded(&android_layer(&framed, 432, false).unwrap());
    assert_eq!((whole.width(), whole.height()), (432, 432));
    assert_eq!(whole.get_pixel(2, 216).0, [250, 200, 0, 255], "its frame at the layer's edge");

    let inset = decoded(&android_layer(&framed, 432, true).unwrap());
    assert!(near(inset.get_pixel(216, 216).0, [255, 255, 255, 255]), "its middle in the layer's");
    assert_eq!(inset.get_pixel(2, 216).0, [250, 200, 0, 255], "its frame carried out to the edge");
    // Its frame is at the edge of the middle 72 dp, from 72 pixels in at this density, eighteen wide.
    assert!(
        near(inset.get_pixel(80, 216).0, [250, 200, 0, 255]),
        "the frame where the launcher shows it"
    );
    assert!(near(inset.get_pixel(100, 216).0, [255, 255, 255, 255]), "inside it");
    let _ = std::fs::remove_dir_all(&root);
}

/// A preview of an adaptive icon is what a launcher shows: the middle of the layers cut by a circle,
/// the foreground over the background, nothing at its corners.
#[test]
fn an_android_preview_is_its_layers_cut_by_a_circle() {
    let root = folder("preview");
    let dot = root.join("dot.png");
    square(&dot, 108, |x, y| {
        if (44..64).contains(&x) && (44..64).contains(&y) { [255, 0, 0, 255] } else { [0, 0, 0, 0] }
    });

    let shown =
        android_preview(Background::Color([20, 30, 60, 255]), false, Some(&dot), 72).unwrap();
    assert_eq!((shown.width(), shown.height()), (72, 72));
    assert_eq!(shown.get_pixel(36, 36).0, [255, 0, 0, 255]);
    assert_eq!(shown.get_pixel(36, 4).0, [20, 30, 60, 255]);
    assert_eq!(shown.get_pixel(1, 1)[3], 0);
    let _ = std::fs::remove_dir_all(&root);
}

/// A size of nothing or past 1024 and an image that cannot be read are refused, saying so.
#[test]
fn what_is_no_icon_is_refused() {
    assert!(mac(Background::Color([0, 0, 0, 255]), None, 0).is_err());
    assert!(mac(Background::Color([0, 0, 0, 255]), None, 2048).is_err());
    let missing = Path::new("no/such/icon.png");
    let Err(AbyssError::InvalidWindowIcon(why)) = android_layer(missing, 108, false) else {
        panic!("a missing image is no layer");
    };
    assert!(why.contains("icon.png"), "{why}");
}
