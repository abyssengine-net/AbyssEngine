//! What a video's picture is drawn into.

use bevy_render::render_resource::TextureUsages;

use super::first_level;

/// A render texture is drawn into at its first level alone, as a render attachment is one level,
/// whether it has mipmaps or not; a picture that is no render attachment is not drawn into.
#[test]
fn a_video_draws_into_the_first_level_of_what_it_can_draw_into() {
    let level = first_level(TextureUsages::RENDER_ATTACHMENT | TextureUsages::STORAGE_BINDING)
        .expect("a render texture with mipmaps");
    assert_eq!((level.base_mip_level, level.mip_level_count), (0, Some(1)));
    assert!(first_level(TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST).is_none());
}
