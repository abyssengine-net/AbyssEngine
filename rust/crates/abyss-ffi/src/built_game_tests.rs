//! What a game's executable has of the entry points only the editor calls: each there, failing as
//! `NotInBuiltGame` says and naming itself, and reading nothing it is given, as every pointer here
//! is null. `cargo test -p abyss-ffi --no-default-features` runs these alone.

use super::*;

/// What the last call on this thread said went wrong.
fn said() -> String {
    let mut buffer = [0u8; 512];
    // SAFETY: the buffer holds what it is said to.
    let length = unsafe { abyss_last_error_message(buffer.as_mut_ptr(), 512) };
    String::from_utf8_lossy(&buffer[..(length as usize).min(512)]).into_owned()
}

/// Each of the editor's entry points refuses, by the code and with its name.
#[test]
fn the_editors_entry_points_refuse_in_a_built_game() {
    let refused = AbyssError::NotInBuiltGame("").code();
    let check = |entry: &str, code: i32| {
        assert_eq!(code, refused, "{entry} refuses");
        let message = said();
        assert!(message.contains(entry), "{entry} names itself: {message}");
        assert!(message.contains("built game"), "{entry} says why: {message}");
    };
    let (none, nothing) = (ptr::null::<c_void>, ptr::null_mut::<c_void>);

    // SAFETY: a refusing entry point reads none of what it is given.
    unsafe {
        check(
            "abyss_texture_import",
            abyss_texture_import(none(), none(), none(), none(), nothing()),
        );
        check(
            "abyss_texture_import_packed",
            abyss_texture_import_packed(none(), none(), none(), none(), none(), nothing()),
        );
        check(
            "abyss_texture_preview",
            abyss_texture_preview(none(), 0, 0, 1, 1, nothing(), 0, nothing(), nothing()),
        );
        check(
            "abyss_texture_source",
            abyss_texture_source(
                none(),
                1,
                nothing(),
                0,
                nothing(),
                nothing(),
                nothing(),
                nothing(),
            ),
        );
        check(
            "abyss_texture_source_packed",
            abyss_texture_source_packed(
                none(),
                none(),
                1,
                nothing(),
                0,
                nothing(),
                nothing(),
                nothing(),
                nothing(),
            ),
        );
        check(
            "abyss_model_import",
            abyss_model_import(none(), none(), none(), none(), none(), nothing()),
        );
        check(
            "abyss_model_extract_images",
            abyss_model_extract_images(none(), none(), none(), nothing()),
        );
        check(
            "abyss_model_import_textures",
            abyss_model_import_textures(none(), none(), none(), none(), nothing(), nothing()),
        );
        check("abyss_audio_import", abyss_audio_import(none(), none(), none(), nothing()));
        check("abyss_audio_peaks", abyss_audio_peaks(none(), 1, nothing(), 0, nothing()));
        check("abyss_audio_load_file", abyss_audio_load_file(nothing(), none(), nothing()));
        check(
            "abyss_video_preview_open",
            abyss_video_preview_open(nothing(), 1, none(), nothing()),
        );
        check("abyss_video_preview_control", abyss_video_preview_control(nothing(), 1, 0, 0.0));
        check("abyss_video_preview_status", abyss_video_preview_status(nothing(), 1, nothing()));
        check("abyss_trash_put", abyss_trash_put(none(), 0));
        check("abyss_icon_png", abyss_icon_png(none(), 16, nothing(), 0, nothing()));
        check("abyss_icon_pixels", abyss_icon_pixels(none(), 16, nothing(), 0));
        check(
            "abyss_icon_mac_png",
            abyss_icon_mac_png(none(), 0, none(), 16, nothing(), 0, nothing()),
        );
        check("abyss_icon_mac_pixels", abyss_icon_mac_pixels(none(), 0, none(), 16, nothing(), 0));
        check(
            "abyss_icon_mac_layer_png",
            abyss_icon_mac_layer_png(none(), 16, 0, nothing(), 0, nothing()),
        );
        check(
            "abyss_icon_ios_png",
            abyss_icon_ios_png(none(), 0, none(), 16, nothing(), 0, nothing()),
        );
        check("abyss_icon_ios_pixels", abyss_icon_ios_pixels(none(), 0, none(), 16, nothing(), 0));
        check(
            "abyss_icon_android_layer_png",
            abyss_icon_android_layer_png(none(), 16, 0, nothing(), 0, nothing()),
        );
        check(
            "abyss_icon_android_pixels",
            abyss_icon_android_pixels(none(), 0, 0, none(), 16, nothing(), 0),
        );
        check("abyss_preview_show", abyss_preview_show(nothing(), 0, 1, 1, 1, 1.0));
        check("abyss_preview_hide", abyss_preview_hide(nothing(), 0));
        check("abyss_preview_adopt", abyss_preview_adopt(nothing(), 0, 0));
        check("abyss_preview_orbit", abyss_preview_orbit(nothing(), 0, 0.0, 0.0, 1.0));
        check("abyss_preview_light", abyss_preview_light(nothing(), 0, 1));
        check("abyss_preview_reframe", abyss_preview_reframe(nothing(), 0));
        check("abyss_thumbnail_take", abyss_thumbnail_take(nothing(), 0, none()));
        check(
            "abyss_thumbnail_finished",
            abyss_thumbnail_finished(nothing(), nothing(), nothing(), nothing()),
        );
        check(
            "abyss_sprite_islands",
            abyss_sprite_islands(none(), 1, nothing(), 0, nothing(), nothing(), nothing()),
        );
        check(
            "abyss_sprite_trace",
            abyss_sprite_trace(
                nothing(),
                nothing(),
                nothing(),
                1.0,
                nothing(),
                0,
                nothing(),
                0,
                nothing(),
                nothing(),
            ),
        );
        check(
            "abyss_world_seen_in",
            abyss_world_seen_in(
                nothing(),
                none(),
                0.0,
                0.0,
                1.0,
                1.0,
                nothing(),
                0,
                nothing(),
                nothing(),
            ),
        );
        check("abyss_world_set_scene_draw", abyss_world_set_scene_draw(nothing(), 0, nothing()));
        check("abyss_world_set_scene_grid", abyss_world_set_scene_grid(nothing(), 1, 0));
        check("abyss_world_set_scene_lighting", abyss_world_set_scene_lighting(nothing(), 1));
        check("abyss_world_set_scene_sky", abyss_world_set_scene_sky(nothing(), 1));
        check(
            "abyss_world_scene_markers",
            abyss_world_scene_markers(nothing(), nothing(), 0, nothing(), nothing()),
        );
        check(
            "abyss_world_scene_bones",
            abyss_world_scene_bones(nothing(), nothing(), 0, nothing(), nothing()),
        );
        check(
            "abyss_world_outline",
            abyss_world_outline(nothing(), none(), 0, none(), nothing(), 0, nothing(), nothing()),
        );
        check(
            "abyss_pack_writer_create",
            abyss_pack_writer_create(none(), 1, ptr::null_mut::<*mut c_void>()),
        );
        check(
            "abyss_pack_writer_add",
            abyss_pack_writer_add(nothing(), none(), 0, 5, none(), none(), 0, none(), 0),
        );
        check(
            "abyss_pack_writer_add_file",
            abyss_pack_writer_add_file(nothing(), none(), 0, 23, none(), none()),
        );
        check(
            "abyss_pack_writer_add_image",
            abyss_pack_writer_add_image(nothing(), none(), 0, none(), none(), none(), 0),
        );
        check(
            "abyss_pack_writer_add_audio",
            abyss_pack_writer_add_audio(nothing(), none(), none(), none(), none(), 0),
        );
        check(
            "abyss_pack_writer_add_variant",
            abyss_pack_writer_add_variant(nothing(), none(), 1, none(), 0, none(), none(), 0),
        );
        check(
            "abyss_pack_writer_finish",
            abyss_pack_writer_finish(nothing(), nothing(), nothing(), nothing()),
        );
        // No writer is ever made, so none is ever let go of but null.
        abyss_pack_writer_destroy(ptr::null_mut());
    }
}

/// What a game's code draws over the editor's Scene panel, as a package's editing tools do, is
/// nothing in a built game, which has no Scene panel: each entry point succeeds, reading none of
/// what it is given.
#[test]
fn the_scene_panels_drawings_are_nothing_in_a_built_game() {
    let (none, nothing) = (ptr::null::<c_void>, ptr::null_mut::<c_void>);

    // SAFETY: an entry point that does nothing reads none of what it is given.
    unsafe {
        assert_eq!(
            abyss_world_set_scene_drawing(nothing(), none(), none(), 3, none(), none(), 2, none()),
            0,
            "{}",
            said()
        );
        assert_eq!(
            abyss_world_set_scene_drawing_2d(
                nothing(),
                none(),
                none(),
                3,
                none(),
                none(),
                2,
                none(),
                1.0,
            ),
            0,
            "{}",
            said()
        );
        assert_eq!(abyss_world_forget_scene_drawing(nothing(), none()), 0, "{}", said());
    }
}

/// A game built without the Profiler, as its build profile asks unless told, has the Profiler's
/// entry points to link against, each refusing by the code of a module left out, naming itself and
/// what put the Profiler in.
#[test]
fn the_profilers_entry_points_refuse_in_a_build_without_it() {
    let refused = AbyssError::LeftOutOfBuild("", "").code();
    let check = |entry: &str, code: i32| {
        assert_eq!(code, refused, "{entry} refuses");
        let message = said();
        assert!(message.contains(entry), "{entry} names itself: {message}");
        assert!(message.contains("build profile"), "{entry} says why: {message}");
    };
    let (none, nothing) = (ptr::null::<c_void>, ptr::null_mut::<c_void>);

    // SAFETY: a refusing entry point reads none of what it is given.
    unsafe {
        check("abyss_profile_record", abyss_profile_record(nothing(), 1));
        check("abyss_profile_gpu", abyss_profile_gpu(nothing(), 1));
        check(
            "abyss_profile_frame",
            abyss_profile_frame(nothing(), nothing(), nothing(), nothing()),
        );
        check(
            "abyss_profile_take",
            abyss_profile_take(nothing(), nothing(), 0, nothing(), nothing()),
        );
        check("abyss_profile_push", abyss_profile_push(nothing(), 1, none(), 0));
    }
}

/// What a game plays with is there as ever: a world is made, counted and let go of.
#[test]
fn a_built_game_still_makes_worlds() {
    // SAFETY: a world made here is let go of here, once.
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let mut count = u32::MAX;
        assert_eq!(abyss_world_entity_count(world, &mut count), ABYSS_OK);
        assert_eq!(count, 0, "a new world holds none of somebody's entities");
        abyss_world_destroy(world);
    }
}

/// A game built with none of the engine's modules plays as ever: a world with a renderer - with no
/// GPU, as one made for a computer with none is, its systems run all the same - plays frame after
/// frame, nothing of a module it left out asked for. `cargo test -p abyss-ffi
/// --no-default-features` builds it so (`tools/build.ps1`).
#[test]
fn a_built_game_without_the_engines_modules_plays() {
    let setup = AbyssWorldSetup {
        title: ptr::null(),
        asset_root: ptr::null(),
        clear_color: [0.0; 4],
        parts: ABYSS_SETUP_ASSETS | ABYSS_SETUP_RENDERING | ABYSS_SETUP_NO_GPU,
        width: 0,
        height: 0,
        x: 0,
        y: 0,
        camera_msaa: 0,
    };
    // SAFETY: a world made here is let go of here, once, from a setup with no strings.
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(&setup, &mut world), ABYSS_OK, "{}", said());
        // Bevy's frames, every system of the world run in each.
        for frame in 0..5 {
            let mut ran = 0;
            assert_eq!(abyss_bevy_update(world, &mut ran), ABYSS_OK, "frame {frame}: {}", said());
            assert_eq!(abyss_world_tick(world), ABYSS_OK, "frame {frame}: {}", said());
        }
        abyss_world_destroy(world);
    }
}

/// What puts a prefab's instance where it was asked to be is a game's too, as much as the
/// handles': an entity's placement read, and the entity moved.
#[test]
fn a_built_game_places_what_it_makes() {
    use abyss_core::engine::Transform;
    use abyss_core::handle::{Placed, Placement};
    use bevy_ecs::entity::Entity;

    // SAFETY: a world made here is let go of here, once, and each buffer holds what it is said
    // to.
    unsafe {
        let mut world = ptr::null_mut();
        assert_eq!(abyss_world_create(ptr::null(), &mut world), ABYSS_OK);
        let spawned = (*world).world.bevy_world_mut().spawn(Transform::from_xyz(1.0, 2.0, 3.0));
        let entity = spawned.id().to_bits();

        let mut placed = [core::mem::zeroed::<Placement>()];
        let (mut written, mut total) = (0, 0);
        assert_eq!(
            abyss_world_placements(
                world,
                &entity,
                1,
                placed.as_mut_ptr(),
                1,
                &mut written,
                &mut total
            ),
            ABYSS_OK
        );
        assert_eq!((written, total, placed[0].translation), (1, 1, [1.0, 2.0, 3.0]));

        let moved = Placed {
            entity,
            translation: [4.0, 5.0, 6.0],
            rotation: [0.0, 0.0, 0.0, 1.0],
            scale: [1.0; 3],
        };
        assert_eq!(abyss_world_place(world, &moved, 1), ABYSS_OK);
        let now = (*world).world.bevy_world().get::<Transform>(Entity::from_bits(entity));
        assert_eq!(now.map(|transform| transform.translation.to_array()), Some([4.0, 5.0, 6.0]));
        abyss_world_destroy(world);
    }
}
