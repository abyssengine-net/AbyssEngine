//! The studio: lighter above than below, brightest toward its soft lights; and its light two cube
//! textures, the specular one mipmapped for every roughness.

use super::{KEY, RIM, STUDIO_SIDE, light, room};
use crate::texture::is_cube;

/// Above is lighter than the horizon, the horizon than the floor, and the soft lights the
/// brightest of all, the main one more than the one behind.
#[test]
fn the_studio_is_light_above_dark_below_and_brightest_at_its_lights() {
    let (up, ahead, down) = (room([0.0, 1.0, 0.0]), room([0.0, 0.0, -1.0]), room([0.0, -1.0, 0.0]));
    assert!(up > ahead && ahead > down, "{up} > {ahead} > {down}");
    assert!(down > 0.0, "the floor is dark, not black");
    let (key, rim) = (room(KEY), room(RIM));
    assert!(key > rim && rim > up, "{key} > {rim} > {up}");
}

/// Its light is a diffuse cube and a specular one, the specular as large as the studio's faces
/// and mipmapped down to one texel.
#[test]
fn the_studio_s_light_is_two_cubes() {
    let [diffuse, specular] = light().unwrap();
    assert!(is_cube(&diffuse) && is_cube(&specular));
    assert_eq!(specular.width(), STUDIO_SIDE);
    assert_eq!(specular.texture_descriptor.mip_level_count, STUDIO_SIDE.ilog2() + 1);
    assert_eq!(diffuse.texture_descriptor.mip_level_count, 1);
}
