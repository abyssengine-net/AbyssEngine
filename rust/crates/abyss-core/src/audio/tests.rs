use std::f32::consts::TAU;
use std::path::{Path, PathBuf};

use bevy_transform::components::Transform;

use bevy_ecs::system::RunSystemOnce;

use super::*;
use crate::asset::AssetState;
use crate::world::{AbyssWorld, WorldSetup};

/// A tenth of a second, the time each test frame moves on by.
const FRAME: Duration = Duration::from_millis(100);

/// A WAV of `seconds` of a tone, one channel of 16 bits at 8,000 a second.
fn wav(seconds: f32) -> Vec<u8> {
    let rate = 8_000_u32;
    #[allow(clippy::cast_possible_truncation, clippy::cast_sign_loss)]
    let samples = (seconds * rate as f32) as u32;
    let data = samples * 2;

    let mut bytes = Vec::new();
    bytes.extend_from_slice(b"RIFF");
    bytes.extend_from_slice(&(36 + data).to_le_bytes());
    bytes.extend_from_slice(b"WAVEfmt ");
    bytes.extend_from_slice(&16_u32.to_le_bytes());
    bytes.extend_from_slice(&1_u16.to_le_bytes());
    bytes.extend_from_slice(&1_u16.to_le_bytes());
    bytes.extend_from_slice(&rate.to_le_bytes());
    bytes.extend_from_slice(&(rate * 2).to_le_bytes());
    bytes.extend_from_slice(&2_u16.to_le_bytes());
    bytes.extend_from_slice(&16_u16.to_le_bytes());
    bytes.extend_from_slice(b"data");
    bytes.extend_from_slice(&data.to_le_bytes());
    for at in 0..samples {
        #[allow(clippy::cast_possible_truncation)]
        let sample = ((at as f32 * 440.0 * TAU / rate as f32).sin() * 8_000.0) as i16;
        bytes.extend_from_slice(&sample.to_le_bytes());
    }
    bytes
}

/// A project's assets with `beep.wav`, a quarter of a second, and `long.wav`, three seconds.
fn project(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-audio-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    std::fs::write(root.join("beep.wav"), wav(0.25)).unwrap();
    std::fs::write(root.join("long.wav"), wav(3.0)).unwrap();
    root
}

/// A world with sound, reading `root`, played silently, its clock moving a tenth of a second a
/// frame.
fn world(root: &Path) -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(root.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world
}

/// One frame and its tick.
fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

/// Runs frames until `done`, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&mut AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        frame(world);
        std::thread::sleep(Duration::from_millis(2));
    }
    assert!(done(world), "it never happened");
}

/// A clip loaded, and there.
fn loaded(world: &mut AbyssWorld, path: &str) -> u64 {
    let id = world.load_audio(path).unwrap();
    until(world, |world| world.asset_state(id).unwrap() != AssetState::Loading);
    id
}

fn output(world: &mut AbyssWorld) -> Mut<'_, AudioOutput> {
    world.bevy_world_mut().non_send_mut::<AudioOutput>()
}

fn kept(world: &mut AbyssWorld, id: u64) -> Option<AudioLoadType> {
    let handle = world.assets().audio(id).unwrap();
    world.bevy_world().resource::<Assets<AudioClip>>().get(&handle).and_then(AudioClip::kept)
}

fn near(got: f32, want: f32) {
    assert!((got - want).abs() < 1e-4, "{got} is not {want}");
}

/// Logarithmic rolloff is the minimum distance over the distance: whole within it, and held at
/// what it is at the maximum beyond that.
#[test]
fn logarithmic_rolloff_is_the_minimum_over_the_distance() {
    let log = Rolloff::Logarithmic;
    near(log.gain(0.5, 1.0, 20.0), 1.0);
    near(log.gain(2.0, 1.0, 20.0), 0.5);
    near(log.gain(10.0, 1.0, 20.0), 0.1);
    near(log.gain(40.0, 1.0, 20.0), 0.05);
    near(log.gain(6.0, 3.0, 20.0), 0.5);
}

/// Linear rolloff runs straight from the whole of it at the minimum distance to nothing at the
/// maximum.
#[test]
fn linear_rolloff_runs_from_whole_to_nothing() {
    let linear = Rolloff::Linear;
    near(linear.gain(0.5, 1.0, 21.0), 1.0);
    near(linear.gain(11.0, 1.0, 21.0), 0.5);
    near(linear.gain(16.0, 1.0, 21.0), 0.25);
    near(linear.gain(30.0, 1.0, 21.0), 0.0);
}

/// The spatial blend takes as much of the rolloff as it says, and the whole for the rest.
#[test]
fn the_spatial_blend_takes_that_much_of_the_rolloff() {
    let half = PlayOptions { spatial_blend: 0.5, ..PlayOptions::default() };
    near(heard(&half, 2.0), 0.75);
    near(heard(&PlayOptions { spatial_blend: 0.0, ..half }, 10.0), 1.0);
    near(heard(&PlayOptions::default(), 4.0), 0.25);
}

/// A volume is decibels for Kira: one the clip as it is, a half six down, zero silence.
#[test]
fn a_volume_is_decibels() {
    near(decibels(1.0).0, 0.0);
    assert!((decibels(0.5).0 + 6.0206).abs() < 1e-3, "{:?}", decibels(0.5));
    assert_eq!(decibels(0.0), Decibels::SILENCE);
    assert_eq!(decibels(1e-9), Decibels::SILENCE);
}

/// A clip is kept as its load type says: decoded whole, or as the file's bytes, at its length
/// either way; and what is no sound is said to be none.
#[test]
fn a_clip_is_kept_as_its_load_type_says() {
    let decoded =
        AudioClip::from_bytes("beep", wav(0.25), AudioLoadType::DecompressOnLoad).unwrap();
    assert_eq!(decoded.kept(), Some(AudioLoadType::DecompressOnLoad));
    assert!((decoded.duration() - 0.25).abs() < 1e-3, "{decoded:?}");

    let encoded =
        AudioClip::from_bytes("beep", wav(0.25), AudioLoadType::CompressedInMemory).unwrap();
    assert_eq!(encoded.kept(), Some(AudioLoadType::CompressedInMemory));
    assert!((encoded.duration() - 0.25).abs() < 1e-3, "{encoded:?}");

    let root = project("kept");
    let streamed = AudioClip::streamed(root.join("long.wav")).unwrap();
    assert_eq!(streamed.kept(), Some(AudioLoadType::Streaming));
    assert!((streamed.duration() - 3.0).abs() < 1e-3, "{streamed:?}");

    let Err(AbyssError::InvalidAudio(why)) =
        AudioClip::from_bytes("noise", b"not a sound".to_vec(), AudioLoadType::DecompressOnLoad)
    else {
        panic!("noise was read as sound");
    };
    assert!(why.contains("noise"), "{why}");
}

/// A sound waits for its clip, plays once it has landed, is stopped at once when asked, and is let
/// go of once Kira has stopped it.
#[test]
fn a_sound_plays_once_its_clip_lands_and_stops_when_asked() {
    let root = project("plays");
    let mut world = world(&root);
    let clip = world.load_audio("long.wav").unwrap();
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    assert_eq!(world.sound_state(sound), SoundState::Waiting);

    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);
    assert_eq!(output(&mut world).playing(), 1);
    assert!(!output(&mut world).heard(), "a world made without sound plays it silently");

    world.control_audio(sound, Control::Stop(0.0)).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_state(sound), SoundState::Stopped);
    until(&mut world, |world| output(world).playing() == 0);
}

/// A sound in a file outside the project, as the editor fetches one, is streamed from it and
/// plays; each load is its own id; and one that is not there fails, said in the log.
#[test]
fn a_sound_from_a_file_anywhere_is_streamed_from_it() {
    let root = project("anywhere");
    let elsewhere = std::env::temp_dir().join("abyss-audio-anywhere-elsewhere");
    let _ = std::fs::remove_dir_all(&elsewhere);
    std::fs::create_dir_all(&elsewhere).unwrap();
    let file = elsewhere.join("fetched.wav");
    std::fs::write(&file, wav(3.0)).unwrap();
    let mut world = world(&root);

    let clip = world.load_audio_file(&file).unwrap();
    assert_ne!(world.load_audio_file(&file).unwrap(), clip);
    until(&mut world, |world| world.asset_state(clip).unwrap() != AssetState::Loading);
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Loaded);
    assert_eq!(kept(&mut world, clip), Some(AudioLoadType::Streaming));
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    let gone = world.load_audio_file(&elsewhere.join("gone.wav")).unwrap();
    until(&mut world, |world| world.asset_state(gone).unwrap() != AssetState::Loading);
    assert_eq!(world.asset_state(gone).unwrap(), AssetState::Failed);
}

/// A sound that does not loop is over at its clip's end; one that does plays on past it.
#[test]
fn a_sound_ends_with_its_clip_unless_it_loops() {
    let root = project("loops");
    let mut world = world(&root);
    let clip = loaded(&mut world, "beep.wav");
    let once = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    let looped = world
        .play_audio(clip, Place::Nowhere, PlayOptions { looped: true, ..PlayOptions::default() })
        .unwrap();

    for _ in 0..8 {
        frame(&mut world);
    }
    assert_eq!(world.sound_state(once), SoundState::Stopped);
    assert_eq!(world.sound_state(looped), SoundState::Playing);
}

/// Paused, a sound says so, and resumed it plays again; its volume and pitch change; a sound
/// asked for that is over is asked nothing.
#[test]
fn a_sound_is_paused_resumed_and_changed() {
    let root = project("paused");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    frame(&mut world);

    world.control_audio(sound, Control::Pause(0.0)).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_state(sound), SoundState::Paused);
    assert!(output(&mut world).sounds[&sound].paused);

    world.control_audio(sound, Control::Resume(0.0)).unwrap();
    world.control_audio(sound, Control::Volume(0.25, 0.0)).unwrap();
    world.control_audio(sound, Control::Pitch(2.0, 0.0)).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_state(sound), SoundState::Playing);
    let options = output(&mut world).sounds[&sound].options;
    assert_eq!((options.volume, options.pitch), (0.25, 2.0));

    world.control_audio(Sound(999), Control::Stop(0.0)).unwrap();
    assert_eq!(world.sound_state(Sound(999)), SoundState::Stopped);
}

/// A sound stopped while it waits for its clip never plays.
#[test]
fn a_sound_stopped_while_it_waits_never_plays() {
    let root = project("waits");
    let mut world = world(&root);
    let clip = world.load_audio("long.wav").unwrap();
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    world.control_audio(sound, Control::Stop(0.0)).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_state(sound), SoundState::Stopped);

    until(&mut world, |world| world.asset_state(clip).unwrap() == AssetState::Loaded);
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(output(&mut world).playing(), 0);
}

/// A sound on an entity is heard as its rolloff says from where the entity is, follows it as it
/// moves, and stops when it goes; a 2D sound's track is none.
#[test]
fn a_sound_on_an_entity_follows_it_and_stops_when_it_goes() {
    let root = project("follows");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    let bevy = world.bevy_world_mut();
    bevy.spawn((AudioListener, Transform::default(), GlobalTransform::IDENTITY));
    let engine = bevy.spawn((Transform::from_xyz(10.0, 0.0, 0.0), GlobalTransform::IDENTITY)).id();

    let sound = world.play_audio(clip, Place::On(engine), PlayOptions::default()).unwrap();
    let flat = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    frame(&mut world);
    frame(&mut world);
    near(output(&mut world).track_volume(sound).unwrap(), 0.1);
    assert_eq!(output(&mut world).track_volume(flat), None);

    world.bevy_world_mut().get_mut::<Transform>(engine).unwrap().translation.x = 2.0;
    frame(&mut world);
    near(output(&mut world).track_volume(sound).unwrap(), 0.5);

    world.bevy_world_mut().despawn(engine);
    frame(&mut world);
    assert_eq!(world.sound_state(sound), SoundState::Stopped);
    assert_eq!(world.sound_state(flat), SoundState::Playing);
}

/// A sound at a point is as loud there as its options say: linear, half way between its
/// distances, and with half its spatial blend, three quarters of that.
#[test]
fn a_sound_at_a_point_falls_off_as_its_options_say() {
    let root = project("point");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    world.bevy_world_mut().spawn((AudioListener, GlobalTransform::IDENTITY));

    let options = PlayOptions {
        rolloff: Rolloff::Linear,
        min_distance: 2.0,
        max_distance: 10.0,
        spatial_blend: 0.5,
        ..PlayOptions::default()
    };
    let sound = world.play_audio(clip, Place::At(Vec3::new(0.0, 6.0, 0.0)), options).unwrap();
    frame(&mut world);
    frame(&mut world);
    near(output(&mut world).track_volume(sound).unwrap(), 0.75);
}

/// Sound is heard from the first entity with a listener, and where there is none, from the game's
/// first camera, and never from the engine's own.
#[test]
fn sound_is_heard_from_the_listener_or_the_games_camera() {
    let root = project("listener");
    let mut world = world(&root);
    let bevy = world.bevy_world_mut();
    bevy.spawn((Camera::default(), EngineOwned, Transform::from_xyz(9.0, 9.0, 9.0)));
    bevy.spawn((Camera::default(), Transform::from_xyz(0.0, 0.0, 5.0)));
    frame(&mut world);
    assert_eq!(output(&mut world).heard_from, Vec3::new(0.0, 0.0, 5.0));

    let first = world
        .bevy_world_mut()
        .spawn((AudioListener, GlobalTransform::from_xyz(3.0, 0.0, 0.0)))
        .id();
    world.bevy_world_mut().spawn((AudioListener, GlobalTransform::from_xyz(7.0, 0.0, 0.0)));
    frame(&mut world);
    assert_eq!(output(&mut world).heard_from, Vec3::new(3.0, 0.0, 0.0));

    world.bevy_world_mut().despawn(first);
    frame(&mut world);
    assert_eq!(output(&mut world).heard_from, Vec3::new(7.0, 0.0, 0.0));
}

/// A game's sounds are paused while its play is, but for one it paused itself, which stays paused
/// as play goes on; and every one of them is stopped and forgotten when play stops.
#[test]
fn a_games_sounds_pause_with_its_play_and_stop_with_it() {
    let root = project("play");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    world.set_game_mode(GameMode::Playing).unwrap();
    let looped = PlayOptions { looped: true, ..PlayOptions::default() };
    let playing = world.play_audio(clip, Place::Nowhere, looped).unwrap();
    let held = world.play_audio(clip, Place::Nowhere, looped).unwrap();
    frame(&mut world);
    world.control_audio(held, Control::Pause(0.0)).unwrap();
    frame(&mut world);

    world.set_game_mode(GameMode::Paused).unwrap();
    frame(&mut world);
    frame(&mut world);
    let state = |world: &mut AbyssWorld, sound: Sound| output(world).sounds[&sound].handle.state();
    assert_eq!(state(&mut world, playing), PlaybackState::Paused);

    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    frame(&mut world);
    assert_eq!(state(&mut world, playing), PlaybackState::Playing);
    assert_eq!(state(&mut world, held), PlaybackState::Paused);

    world.set_game_mode(GameMode::Editing).unwrap();
    frame(&mut world);
    assert_eq!(output(&mut world).playing(), 0);
    assert_eq!(world.sound_state(playing), SoundState::Stopped);
    assert_eq!(world.sound_state(held), SoundState::Stopped);
}

/// A sound asked for by its clip's path, as a game's Rust asks, loads the clip and plays once it
/// has landed; a path to nothing is said in the log and its sound given up.
#[test]
fn a_sound_asked_for_by_its_path_loads_its_clip() {
    let root = project("path");
    let mut world = world(&root);
    let requests = || ClipRef::Path("beep.wav".to_owned());
    let sound = world.bevy_world().resource::<AudioRequests>().play(
        requests(),
        Place::Nowhere,
        PlayOptions::default(),
    );
    until(&mut world, |world| world.sound_state(sound) != SoundState::Waiting);
    assert_eq!(world.sound_state(sound), SoundState::Playing);

    let nothing = world.bevy_world().resource::<AudioRequests>().play(
        ClipRef::Path("nothing.wav".to_owned()),
        Place::Nowhere,
        PlayOptions::default(),
    );
    until(&mut world, |world| world.sound_state(nothing) != SoundState::Waiting);
    assert_eq!(world.sound_state(nothing), SoundState::Stopped);
}

/// A sound asked for by its path plays again in the next play of the game: stopping forgets which
/// clip each path loaded, though the clip itself is still held, and asked for again it is found.
#[test]
fn a_sound_asked_for_by_its_path_plays_again_after_play_stops() {
    let root = project("path-again");
    let mut world = world(&root);
    let play = |world: &mut AbyssWorld| {
        world.bevy_world().resource::<AudioRequests>().play(
            ClipRef::Path("beep.wav".to_owned()),
            Place::Nowhere,
            PlayOptions::default(),
        )
    };
    world.set_game_mode(GameMode::Playing).unwrap();
    let first = play(&mut world);
    until(&mut world, |world| world.sound_state(first) != SoundState::Waiting);

    world.set_game_mode(GameMode::Editing).unwrap();
    frame(&mut world);
    world.set_game_mode(GameMode::Playing).unwrap();
    let again = play(&mut world);
    until(&mut world, |world| world.sound_state(again) != SoundState::Waiting);
    assert_eq!(world.sound_state(again), SoundState::Playing);
}

/// A clip whose settings are said after it loaded is read again with them; one that is no file
/// fails.
#[test]
fn a_clip_is_read_again_as_its_settings_change() {
    let root = project("settings");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    assert_eq!(kept(&mut world, clip), Some(AudioLoadType::DecompressOnLoad));

    world
        .use_audio_settings("long.wav", AudioSettings::with_load_type(AudioLoadType::Streaming))
        .unwrap();
    until(&mut world, |world| kept(world, clip) == Some(AudioLoadType::Streaming));

    let other = world
        .use_audio_settings("beep.wav", AudioSettings { load_type: 9, ..AudioSettings::DEFAULT });
    assert!(matches!(other, Err(AbyssError::InvalidAudio(_))), "{other:?}");

    let missing = loaded(&mut world, "missing.wav");
    assert_eq!(world.asset_state(missing).unwrap(), AssetState::Failed);
}

/// A clip in a pack is played with the settings it was packed with, never compressed: one to be
/// streamed is read from where it is in the pack, one to be decoded decoded.
#[test]
fn a_packed_clip_is_played_as_it_was_packed() {
    let root = project("packed");
    let pack = root.join("game.abypack");
    let mut writer = crate::pack::PackWriter::create(&pack, crate::pack::Codec::Lz4).unwrap();
    let silence = {
        let mut sound = wav(1.0);
        let head = 44;
        sound[head..].fill(0);
        sound
    };
    for (at, (name, load_type)) in [
        ("audio/streamed.wav", AudioLoadType::Streaming),
        ("audio/decoded.wav", AudioLoadType::DecompressOnLoad),
    ]
    .into_iter()
    .enumerate()
    {
        #[allow(clippy::cast_possible_truncation)]
        let id = crate::asset::index::FileId([at as u8 + 1; 16]);
        let bytes =
            crate::pack::audio_entry(AudioSettings::with_load_type(load_type), &silence).unwrap();
        writer.add_stored(id, 0, crate::pack::EntryKind::Audio, name, &bytes, &[]).unwrap();
    }
    writer.finish().unwrap();

    let opened = crate::pack::Pack::open(&pack).unwrap();
    let entry = opened.named("audio/streamed.wav").unwrap();
    assert_eq!(entry.codec, crate::pack::Codec::Stored, "silence would have compressed");
    assert!(opened.audio_window(entry).is_some());

    let mut world = world(&root);
    world.mount_pack(&pack).unwrap();
    let streamed = loaded(&mut world, "audio/streamed.wav");
    let decoded = loaded(&mut world, "audio/decoded.wav");
    assert_eq!(kept(&mut world, streamed), Some(AudioLoadType::Streaming));
    assert_eq!(kept(&mut world, decoded), Some(AudioLoadType::DecompressOnLoad));

    let sound = world.play_audio(streamed, Place::Nowhere, PlayOptions::default()).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);
}

/// A sound starts as far into its clip as it is asked, and says how far into it it is as it plays;
/// one that is not playing is nowhere.
#[test]
fn a_sound_starts_where_asked_and_says_where_it_is() {
    let root = project("start");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    let options = PlayOptions { start: 2.0, ..PlayOptions::default() };
    let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);
    frame(&mut world);
    let at = world.sound_position(sound);
    assert!((2.0..2.7).contains(&at), "{at}");
    frame(&mut world);
    assert!(world.sound_position(sound) > at);
    assert_eq!(world.sound_position(Sound(999)), 0.0);
    world.control_audio(sound, Control::Stop(0.0)).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_position(sound), 0.0);
    assert_eq!(PlayOptions::default().start, 0.0);
}

/// A sound told to loop as it plays goes round its clip, and told not to, ends.
#[test]
fn a_sound_loops_when_told_as_it_plays() {
    let root = project("loop-told");
    let mut world = world(&root);
    let clip = loaded(&mut world, "beep.wav");
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    frame(&mut world);
    world.control_audio(sound, Control::Loop(true)).unwrap();
    for _ in 0..6 {
        frame(&mut world);
    }
    assert_eq!(world.sound_state(sound), SoundState::Playing);
    assert!(output(&mut world).sounds[&sound].options.looped);

    world.control_audio(sound, Control::Loop(false)).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Stopped);
}

/// Master, and Music and SFX sending to it.
const MIX: &str = r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Music", "send": 0}, {"id": 2, "name": "SFX", "send": 0}]}"#;

/// The loudest a bus let through since this was last asked, of either channel.
fn level(levels: &[(u64, [f32; 2])], bus: u64) -> f32 {
    levels.iter().find(|(id, _)| *id == bus).map_or(-1.0, |(_, [left, right])| left.max(*right))
}

/// The levels of a frame, the ones before it taken first.
fn heard_over_a_frame(world: &mut AbyssWorld) -> Vec<(u64, [f32; 2])> {
    world.audio_bus_levels();
    frame(world);
    world.audio_bus_levels()
}

/// A sound plays on the bus it is asked to, heard through it and through Master and not through
/// another; a bus muted lets nothing through; and a sound asked for on a bus there is not plays on
/// Master.
#[test]
fn a_sound_plays_on_its_bus() {
    let root = project("buses");
    let mut world = world(&root);
    world.use_audio_mix(MIX).unwrap();
    let clip = loaded(&mut world, "long.wav");
    let options = PlayOptions { bus: 1, looped: true, ..PlayOptions::default() };
    let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    let levels = heard_over_a_frame(&mut world);
    assert!(level(&levels, 1) > 0.1 && level(&levels, 0) > 0.1, "{levels:?}");
    assert_eq!(level(&levels, 2), 0.0);

    world
        .use_audio_mix(&MIX.replace(r#""name": "Music","#, r#""name": "Music", "mute": true,"#))
        .unwrap();
    frame(&mut world);
    let levels = heard_over_a_frame(&mut world);
    assert_eq!((level(&levels, 1), level(&levels, 0)), (0.0, 0.0), "{levels:?}");
    assert_eq!(world.sound_state(sound), SoundState::Playing);

    let stray = PlayOptions { bus: 9, looped: true, ..PlayOptions::default() };
    world.play_audio(clip, Place::Nowhere, stray).unwrap();
    frame(&mut world);
    let levels = heard_over_a_frame(&mut world);
    assert!(level(&levels, 0) > 0.1, "{levels:?}");
}

/// A bus sending to another is heard through it on its way to Master: a sound on Footsteps is in
/// SFX's meter and Master's, not Music's, and SFX muted silences it at Master while Footsteps
/// still lets it through.
#[test]
fn a_bus_is_heard_through_the_bus_it_sends_to() {
    let root = project("bus-route");
    let mut world = world(&root);
    let steps = MIX.replace("]}", r#", {"id": 3, "name": "Footsteps", "send": 2}]}"#);
    world.use_audio_mix(&steps).unwrap();
    let clip = loaded(&mut world, "long.wav");
    let options = PlayOptions { bus: 3, looped: true, ..PlayOptions::default() };
    let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    let levels = heard_over_a_frame(&mut world);
    assert!([3, 2, 0].iter().all(|&bus| level(&levels, bus) > 0.1), "{levels:?}");
    assert_eq!(level(&levels, 1), 0.0);

    world
        .use_audio_mix(&steps.replace(r#""name": "SFX","#, r#""name": "SFX", "mute": true,"#))
        .unwrap();
    frame(&mut world);
    let levels = heard_over_a_frame(&mut world);
    assert!(level(&levels, 3) > 0.1, "{levels:?}");
    assert_eq!((level(&levels, 2), level(&levels, 0)), (0.0, 0.0), "{levels:?}");
}

/// Music with a Low Pass at 50 Hz, which the tests' 440 Hz tone is mostly above.
const MUFFLED: &str = r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Music", "send": 0, "effects": [{"kind": "lowPass", "cutoff": 50, "resonance": 0}]}]}"#;

/// A bus's effect is heard: a Low Pass far under the tone takes most of it away; ticked off, its
/// bus bypassed, or its cutoff raised from code, the tone comes through again; and play's end puts
/// the project's effect back.
#[test]
fn a_buses_effect_is_heard_and_changed_from_code() {
    let root = project("bus-effect");
    let mut world = world(&root);
    world.use_audio_mix(MUFFLED).unwrap();
    let clip = loaded(&mut world, "long.wav");

    for case in 0..3 {
        // Each time from play's start, which stops what played before.
        world.set_game_mode(GameMode::Playing).unwrap();
        let options = PlayOptions { bus: 1, looped: true, ..PlayOptions::default() };
        let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
        until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);
        for _ in 0..3 {
            frame(&mut world);
        }
        let muffled = level(&heard_over_a_frame(&mut world), 1);
        assert!(muffled < 0.05, "{muffled}");

        world
            .bevy_world_mut()
            .run_system_once(move |audio: GameAudio| match case {
                0 => audio.set_bus_effect_enabled("Music", 0, false),
                1 => audio.set_bus_bypass("Music", true),
                _ => audio.set_bus_effect("Music", 0, effect::EffectValue::Cutoff, 20_000.0, 0.0),
            })
            .unwrap();
        for _ in 0..3 {
            frame(&mut world);
        }
        let through = level(&heard_over_a_frame(&mut world), 1);
        assert!(through > 0.1, "case {case}: {through}");

        // Play's end puts the project's effect back.
        world.set_game_mode(GameMode::Editing).unwrap();
        frame(&mut world);
        let bus = output(&mut world).mix().buses()[1].clone();
        let effect = &bus.effects[0];
        assert_eq!(
            (bus.bypass, effect.on, effect.get(effect::EffectValue::Cutoff)),
            (false, true, Some(50.0))
        );
    }
}

/// An effect off, or its bus bypassed, in the project's mix is dry from the start, and on again it
/// is heard; a setting the editor changes is heard with what plays going on - for a Low Pass, and
/// for an EQ whose low shelf takes the tone away.
#[test]
fn the_projects_mix_says_its_effects_off_and_their_settings() {
    let eq = MUFFLED.replace(
        r#"{"kind": "lowPass", "cutoff": 50, "resonance": 0}"#,
        r#"{"kind": "eq", "lowGain": -24, "lowFrequency": 1000}"#,
    );
    for mix in [MUFFLED.to_owned(), eq] {
        let root = project("bus-effect-built");
        let mut world = world(&root);
        let off = mix.replace(r#""kind": "#, r#""on": false, "kind": "#);
        world.use_audio_mix(&off).unwrap();
        let clip = loaded(&mut world, "long.wav");
        let options = PlayOptions { bus: 1, looped: true, ..PlayOptions::default() };
        let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
        until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

        let heard = |world: &mut AbyssWorld, json: &str| {
            world.use_audio_mix(json).unwrap();
            for _ in 0..3 {
                frame(world);
            }
            level(&heard_over_a_frame(world), 1)
        };
        assert!(heard(&mut world, &off) > 0.1);
        assert!(heard(&mut world, &mix) < 0.05);
        assert!(
            heard(&mut world, &mix.replace(r#""send": 0,"#, r#""send": 0, "bypass": true,"#)) > 0.1
        );
        assert!(heard(&mut world, &mix) < 0.05);
        let open = mix
            .replace(r#""cutoff": 50"#, r#""cutoff": 20000"#)
            .replace(r#""lowGain": -24"#, r#""lowGain": 0"#);
        assert!(heard(&mut world, &open) > 0.1);
        assert_eq!(world.sound_state(sound), SoundState::Playing);
    }
}

/// What a game's code asks of an effect that is not there, or cannot be changed, changes nothing.
#[test]
fn what_an_effect_cannot_be_changes_nothing() {
    let root = project("bus-effect-refused");
    let mut world = world(&root);
    let delay = r#"{"buses": [{"id": 0, "name": "Master", "effects": [{"kind": "delay"}]}]}"#;
    world.use_audio_mix(delay).unwrap();
    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    world
        .bevy_world_mut()
        .run_system_once(|audio: GameAudio| {
            audio.set_bus_effect("Master", 0, effect::EffectValue::Time, 50.0, 0.0);
            audio.set_bus_effect("Master", 0, effect::EffectValue::Cutoff, 50.0, 0.0);
            audio.set_bus_effect("Master", 3, effect::EffectValue::Mix, 0.1, 0.0);
            audio.set_bus_effect_enabled("Master", 1, false);
            audio.set_bus_effect("Master", 0, effect::EffectValue::Feedback, -30.0, 0.5);
        })
        .unwrap();
    frame(&mut world);
    let effect = output(&mut world).mix().buses()[0].effects[0].clone();
    assert_eq!(effect.get(effect::EffectValue::Time), Some(500.0));
    assert_eq!(effect.get(effect::EffectValue::Feedback), Some(-30.0));
    assert!(effect.on);
}

/// A game's code turns and mutes a bus by its name until play ends, which puts the project's mix
/// back; a bus is found by its name, and one there is not is none.
#[test]
fn a_games_code_changes_a_bus_until_play_ends() {
    let root = project("bus-code");
    let mut world = world(&root);
    world.use_audio_mix(MIX).unwrap();
    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    assert_eq!((world.audio_bus_named("SFX"), world.audio_bus_named("Voice")), (Some(2), None));

    world
        .bevy_world_mut()
        .run_system_once(|audio: GameAudio| {
            assert_eq!(audio.bus("Music"), Some(1));
            audio.set_bus_volume_linear("Master", 0.5);
            audio.set_bus_volume("Music", -12.0);
            audio.set_bus_mute("SFX", true);
            audio.set_bus_volume("Voice", -3.0);
        })
        .unwrap();
    frame(&mut world);
    let live = output(&mut world).mix().clone();
    assert_eq!((live.buses()[1].volume, live.buses()[2].mute), (-12.0, true));
    assert!((live.buses()[0].volume + 6.0206).abs() < 1e-3, "{}", live.buses()[0].volume);

    world.change_audio_bus(1, bus::BusChange::Mute(true));
    frame(&mut world);
    assert!(output(&mut world).mix().buses()[1].mute);

    world.set_game_mode(GameMode::Editing).unwrap();
    frame(&mut world);
    let back = output(&mut world).mix().clone();
    assert_eq!(
        (back.buses()[1].volume, back.buses()[1].mute, back.buses()[2].mute),
        (0.0, false, false)
    );
}

/// A mix changed only in its volumes keeps what plays on its buses; one whose buses send elsewhere
/// is made again, what played on them stopping.
#[test]
fn a_mix_reshaped_is_made_again() {
    let root = project("bus-shape");
    let mut world = world(&root);
    world.use_audio_mix(MIX).unwrap();
    let clip = loaded(&mut world, "long.wav");
    let options = PlayOptions { bus: 1, looped: true, ..PlayOptions::default() };
    let sound = world.play_audio(clip, Place::Nowhere, options).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    world
        .use_audio_mix(&MIX.replace(r#""name": "Music","#, r#""name": "Music", "volume": -3,"#))
        .unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(world.sound_state(sound), SoundState::Playing);

    // A bus added after the others: what plays goes on, and the new one is heard through.
    let added = MIX.replace("]}", r#", {"id": 3, "name": "Voice", "send": 1}]}"#);
    world.use_audio_mix(&added).unwrap();
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(world.sound_state(sound), SoundState::Playing);
    let voice = PlayOptions { bus: 3, looped: true, ..PlayOptions::default() };
    let voice = world.play_audio(clip, Place::Nowhere, voice).unwrap();
    until(&mut world, |world| world.sound_state(voice) == SoundState::Playing);
    let levels = heard_over_a_frame(&mut world);
    assert!(level(&levels, 3) > 0.1, "{levels:?}");

    let moved = MIX.replace(
        r#"{"id": 1, "name": "Music", "send": 0}, {"id": 2, "name": "SFX", "send": 0}"#,
        r#"{"id": 2, "name": "SFX", "send": 0}, {"id": 1, "name": "Music", "send": 2}"#,
    );
    world.use_audio_mix(&moved).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Stopped);
    assert!(world.use_audio_mix("not a mix").is_err());
}

/// How long a loaded clip plays, in seconds; zero while it has not landed.
fn seconds(world: &mut AbyssWorld, clip: u64) -> f64 {
    world.audio_info(clip).unwrap().map_or(0.0, |(duration, _)| duration)
}

/// A clip told its import is read again from it, into the same id, and from its file again once it
/// has none; one told before it is loaded is read from its import as it is. An ADPCM import plays
/// as long as it says it is, not to the end of its last block.
#[test]
fn a_clip_is_read_from_its_import_in_place_of_its_file() {
    let root = project("imported");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    assert!((seconds(&mut world, clip) - 3.0).abs() < 1e-3);

    let settings = import::AudioImportSettings {
        compression: import::AudioCompression::Adpcm as u32,
        ..Default::default()
    };
    let (made, adpcm) = import::import_bytes(&wav(0.3), &settings).unwrap();
    assert_eq!(made.frames, 2_400);
    let artifact = root.join("cache").join("long.wav");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    std::fs::write(&artifact, &adpcm).unwrap();

    world.use_imported_audio("long.wav", Some(&artifact)).unwrap();
    until(&mut world, |world| (seconds(world, clip) - 0.3).abs() < 1e-9);
    world.use_imported_audio("long.wav", None).unwrap();
    until(&mut world, |world| (seconds(world, clip) - 3.0).abs() < 1e-3);

    world.use_imported_audio("beep.wav", Some(&artifact)).unwrap();
    let beep = loaded(&mut world, "beep.wav");
    assert!((seconds(&mut world, beep) - 0.3).abs() < 1e-9);
    assert!(world.use_imported_audio("../out.wav", None).is_err());
}

/// The identity of `long.wav` in [`indexed`], as its text and as the two numbers a field holds: C#'s
/// layout of the same `Guid`, its first three parts little-endian.
const LONG: &str = "00112233445566778899aabbccddeeff";
const LONG_FIELD: [u64; 2] = [0x6677_4455_0011_2233, 0xffee_ddcc_bbaa_9988];

/// [`world`], its index naming `long.wav` by [`LONG`].
fn indexed(root: &Path) -> AbyssWorld {
    let mut world = world(root);
    world.use_asset_index(
        crate::asset::index::AssetIndex::parse(&format!("{LONG}\tlong.wav\n")).unwrap(),
    );
    world
}

/// A source naming `long.wav`, where `transform` puts it.
fn source(world: &mut AbyssWorld, source: AudioSource) -> Entity {
    world
        .bevy_world_mut()
        .spawn((
            AudioSource { clip: LONG_FIELD, ..source },
            Transform::default(),
            GlobalTransform::IDENTITY,
        ))
        .id()
}

/// A field's two numbers are a file's identity the way round its text has it.
#[test]
fn a_fields_two_numbers_are_a_files_identity() {
    let file = file_of(LONG_FIELD);
    assert_eq!(crate::asset::index::FileId(file).text(), LONG);
    assert_eq!(file_of([0; 2]), [0; 16]);
}

/// A new source names no clip and plays on awake, once, whole, at its pitch, centered, a 2D sound,
/// falling off logarithmically from 1 to 500; and what it plays is what it says, muted to zero.
#[test]
fn a_new_source_and_what_it_plays() {
    let new = AudioSource::default();
    assert_eq!(new.clip, [0; 2]);
    assert!(new.play_on_awake && !new.looping && !new.mute);
    assert_eq!((new.volume, new.pitch, new.stereo_pan, new.spatial_blend), (1.0, 1.0, 0.0, 0.0));
    assert_eq!(
        (new.volume_rolloff, new.min_distance, new.max_distance),
        (Rolloff::Logarithmic, 1.0, 500.0)
    );

    let said = AudioSource {
        volume: 0.5,
        pitch: 2.0,
        stereo_pan: -1.0,
        looping: true,
        spatial_blend: 0.25,
        min_distance: 3.0,
        max_distance: 9.0,
        volume_rolloff: Rolloff::Linear,
        ..new
    };
    let options = options_of(&said);
    assert_eq!(
        (options.volume, options.pitch, options.pan, options.looped),
        (0.5, 2.0, -1.0, true)
    );
    assert_eq!(
        (options.spatial_blend, options.min_distance, options.max_distance, options.rolloff),
        (0.25, 3.0, 9.0, Rolloff::Linear)
    );
    assert_eq!(options.fade_in, 0.0);
    assert_eq!(options_of(&AudioSource { mute: true, ..said }).volume, 0.0);
}

/// A source plays on awake as play starts, and not before, its clip found by its file's identity;
/// one that does not play on awake plays when asked, and asked again stops what it played; a source
/// with no clip plays nothing. Stopped, what each played is forgotten, and played again, the one on
/// awake plays again.
#[test]
fn a_source_plays_on_awake_as_play_starts_and_when_asked() {
    let root = project("source");
    let mut world = indexed(&root);
    world.set_game_mode(GameMode::Editing).unwrap();
    let awake = source(&mut world, AudioSource { looping: true, ..AudioSource::default() });
    let asleep = source(&mut world, AudioSource { play_on_awake: false, ..AudioSource::default() });
    let empty =
        world.bevy_world_mut().spawn((AudioSource::default(), GlobalTransform::IDENTITY)).id();
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(output(&mut world).playing(), 0, "nothing plays before play starts");

    world.set_game_mode(GameMode::Playing).unwrap();
    let requests =
        |world: &mut AbyssWorld| world.bevy_world().resource::<AudioRequests>().sound_of(awake);
    until(&mut world, |world| {
        let sound = requests(world);
        world.sound_state(sound) == SoundState::Playing
    });
    assert_eq!(world.sound_of(asleep.to_bits()).unwrap(), Sound(0));
    assert_eq!(world.sound_of(empty.to_bits()).unwrap(), Sound(0));

    let first = world.play_source(asleep.to_bits()).unwrap();
    until(&mut world, |world| world.sound_state(first) == SoundState::Playing);
    assert_eq!(world.sound_of(asleep.to_bits()).unwrap(), first);

    let second = world.play_source(asleep.to_bits()).unwrap();
    until(&mut world, |world| world.sound_state(second) == SoundState::Playing);
    assert_eq!(world.sound_state(first), SoundState::Stopped);

    let none = world.play_source(empty.to_bits()).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_state(none), SoundState::Stopped);

    let (playing, woke) = (output(&mut world).playing(), requests(&mut world));
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(output(&mut world).playing(), playing, "a source plays on awake once a play");
    assert_eq!(requests(&mut world), woke, "a source plays on awake once a play");

    world.set_game_mode(GameMode::Editing).unwrap();
    frame(&mut world);
    assert_eq!(world.sound_of(awake.to_bits()).unwrap(), Sound(0));
    assert_eq!(world.sound_of(asleep.to_bits()).unwrap(), Sound(0));

    world.set_game_mode(GameMode::Playing).unwrap();
    until(&mut world, |world| {
        let sound = requests(world);
        world.sound_state(sound) == SoundState::Playing
    });
    assert_eq!(world.sound_of(asleep.to_bits()).unwrap(), Sound(0));
}

/// A source played again before its clip has landed gives up the sound it was waiting to play: one
/// sound of it plays, the last asked for.
#[test]
fn a_source_played_again_while_its_clip_loads_plays_once() {
    let root = project("again");
    let mut world = indexed(&root);
    let entity = source(&mut world, AudioSource { play_on_awake: false, ..AudioSource::default() });
    let first = world.play_source(entity.to_bits()).unwrap();
    frame(&mut world);
    let second = world.play_source(entity.to_bits()).unwrap();
    until(&mut world, |world| world.sound_state(second) == SoundState::Playing);
    assert_eq!(world.sound_state(first), SoundState::Stopped);
    for _ in 0..3 {
        frame(&mut world);
    }
    assert_eq!(output(&mut world).playing(), 1);
}

/// What a source says as it changes is what its sound plays: its volume, zero muted, its pitch,
/// its pan, whether it loops and its distances.
#[test]
fn a_sources_sound_follows_what_it_says() {
    let root = project("follows-source");
    let mut world = indexed(&root);
    let entity = source(&mut world, AudioSource { play_on_awake: false, ..AudioSource::default() });
    let sound = world.play_source(entity.to_bits()).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    let mut changed = *world.bevy_world().get::<AudioSource>(entity).unwrap();
    changed.volume = 0.25;
    changed.pitch = 1.5;
    changed.looping = true;
    changed.max_distance = 30.0;
    *world.bevy_world_mut().get_mut::<AudioSource>(entity).unwrap() = changed;
    frame(&mut world);
    assert_eq!(output(&mut world).sounds[&sound].options, options_of(&changed));

    world.bevy_world_mut().get_mut::<AudioSource>(entity).unwrap().mute = true;
    frame(&mut world);
    assert_eq!(output(&mut world).sounds[&sound].options.volume, 0.0);
}

/// A source naming a file no file is plays nothing, its sound given up.
#[test]
fn a_source_naming_no_file_plays_nothing() {
    let root = project("no-file");
    let mut world = indexed(&root);
    let entity = world
        .bevy_world_mut()
        .spawn((AudioSource { clip: [7, 7], ..AudioSource::default() }, GlobalTransform::IDENTITY))
        .id();
    let sound = world.play_source(entity.to_bits()).unwrap();
    until(&mut world, |world| world.sound_state(sound) != SoundState::Waiting);
    assert_eq!(world.sound_state(sound), SoundState::Stopped);
}

/// Muted, the game's sounds are silent and go on; the mute lifted, they are heard again.
#[test]
fn the_games_sounds_are_muted_together() {
    let root = project("muted");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    frame(&mut world);

    assert!(!world.audio_muted());
    world.mute_audio(true);
    assert!(world.audio_muted());
    frame(&mut world);
    assert!(output(&mut world).muted);
    assert_eq!(world.sound_state(sound), SoundState::Playing);

    world.mute_audio(false);
    assert!(!world.audio_muted());
    frame(&mut world);
    assert!(!output(&mut world).muted);

    let mut silent = AbyssWorld::new();
    silent.mute_audio(true);
    assert!(!silent.audio_muted());
}

/// A source is marked in the Scene panel with the distances it is heard over.
#[test]
fn a_source_is_marked_with_its_distances() {
    let root = project("marked");
    let mut world = world(&root);
    let entity = world
        .bevy_world_mut()
        .spawn((
            AudioSource { min_distance: 2.0, max_distance: 12.0, ..AudioSource::default() },
            GlobalTransform::from_xyz(1.0, 2.0, 3.0),
        ))
        .id();

    let markers = crate::gizmo::scene_markers(world.bevy_world_mut());
    let [marker] = markers[..] else { panic!("one marker, not {markers:?}") };
    assert_eq!(Entity::from_bits(marker.entity), entity);
    assert_eq!(marker.kind, crate::gizmo::MARKER_AUDIO_SOURCE);
    assert_eq!((marker.near, marker.far, marker.position), (2.0, 12.0, [1.0, 2.0, 3.0]));
}

/// A source's clip field says it names a sound clip, for the inspector and a scene.
#[test]
fn a_sources_clip_says_it_names_a_sound_clip() {
    let root = project("hinted");
    let mut world = world(&root);
    let id = world.bevy_world_mut().register_component::<AudioSource>();
    let hints = crate::hint::hints_of(world.bevy_world(), id);
    let clip = hints.iter().find(|hint| hint.field == "clip").unwrap();
    assert_eq!(clip.asset, Some("audio"));
    assert!(hints.iter().filter(|hint| hint.field != "clip").all(|hint| hint.asset.is_none()));
}

/// A clip in a package is read from its package by its path there, as one of the game's is.
#[test]
fn a_packages_clip_is_read_from_its_package() {
    let root = project("package");
    let package = root.join("acme.demo");
    std::fs::create_dir_all(package.join("assets")).unwrap();
    std::fs::write(package.join("assets").join("chime.wav"), wav(0.25)).unwrap();
    let mut world = world(&root);
    world.put_package("acme.demo", &package).unwrap();

    let clip = loaded(&mut world, "acme.demo://chime.wav");
    assert_eq!(world.asset_state(clip).unwrap(), AssetState::Loaded);
}

/// How far each sound moved through its three-second clip over one frame, round its loop.
fn moved(world: &mut AbyssWorld, sounds: &[Sound]) -> Vec<f64> {
    let before: Vec<f64> = sounds.iter().map(|sound| world.sound_position(*sound)).collect();
    frame(world);
    sounds
        .iter()
        .zip(before)
        .map(|(sound, before)| (world.sound_position(*sound) - before).rem_euclid(3.0))
        .collect()
}

/// A sound on a bus that follows the game's time scale plays at its pitch times the scale, as does
/// one on a bus that sends to it; one on a bus that does not plays on as it did. At zero the
/// followers are held, a sound started then too, and the game's pause or their own does not let
/// them go when the scale does: each lets go only what it held.
#[test]
fn a_bus_that_follows_the_time_scale_plays_its_sounds_at_it() {
    let root = project("time-scale");
    let mut world = world(&root);
    world
        .use_audio_mix(
            r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Music", "send": 0}, {"id": 2, "name": "SFX", "send": 0, "followsTimeScale": true}, {"id": 3, "name": "Steps", "send": 2}]}"#,
        )
        .unwrap();
    let clip = loaded(&mut world, "long.wav");
    let play = |world: &mut AbyssWorld, bus: u64| {
        let options = PlayOptions { bus, looped: true, ..PlayOptions::default() };
        world.play_audio(clip, Place::Nowhere, options).unwrap()
    };
    let sounds = [play(&mut world, 1), play(&mut world, 2), play(&mut world, 3)];
    until(&mut world, |world| {
        sounds.iter().all(|sound| world.sound_state(*sound) == SoundState::Playing)
    });
    let near_all = |got: &[f64], want: &[f64]| {
        assert!(
            got.len() == want.len()
                && got.iter().zip(want).all(|(got, want)| {
                    // Held is held: not crept on at the least rate a sound can play at.
                    (got - want).abs() < if *want == 0.0 { 1e-9 } else { 0.02 }
                }),
            "{got:?}"
        );
    };
    near_all(&moved(&mut world, &sounds), &[0.1, 0.1, 0.1]);

    world.set_time_scale(0.5).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds), &[0.1, 0.05, 0.05]);

    world.set_time_scale(0.0).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds), &[0.1, 0.0, 0.0]);
    assert!(output(&mut world).sounds[&sounds[1]].held_by_time);
    assert_eq!(world.sound_state(sounds[1]), SoundState::Playing, "held by time, not paused");
    let late = play(&mut world, 2);
    until(&mut world, |world| world.sound_state(late) == SoundState::Playing);
    near_all(&moved(&mut world, &[late]), &[0.0]);

    // Its own pause and the game's outlast the scale's.
    world.control_audio(sounds[2], Control::Pause(0.0)).unwrap();
    world.set_game_mode(GameMode::Paused).unwrap();
    world.set_time_scale(1.0).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds), &[0.0, 0.0, 0.0]);
    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &[sounds[0], sounds[1], sounds[2], late]), &[0.1, 0.1, 0.0, 0.1]);
    assert!(!output(&mut world).sounds[&sounds[1]].held_by_time);

    // Held by the scale, it stays held through the game's pause coming and going, and through its
    // code resuming it.
    world.set_time_scale(0.0).unwrap();
    frame(&mut world);
    world.set_game_mode(GameMode::Paused).unwrap();
    frame(&mut world);
    world.set_game_mode(GameMode::Playing).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..2]), &[0.1, 0.0]);
    world.control_audio(sounds[1], Control::Pause(0.0)).unwrap();
    frame(&mut world);
    world.control_audio(sounds[1], Control::Resume(0.0)).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..2]), &[0.1, 0.0]);

    // Paused by its code while held, it stays paused as the scale lets go, until its code resumes it.
    world.control_audio(sounds[1], Control::Pause(0.0)).unwrap();
    frame(&mut world);
    world.set_time_scale(1.0).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..2]), &[0.1, 0.0]);
    world.control_audio(sounds[1], Control::Resume(0.0)).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..2]), &[0.1, 0.1]);

    // A bus made to follow the scale as its sounds play: they follow it at once.
    world.set_time_scale(0.5).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..1]), &[0.1]);
    world
        .use_audio_mix(
            r#"{"buses": [{"id": 0, "name": "Master"}, {"id": 1, "name": "Music", "send": 0, "followsTimeScale": true}, {"id": 2, "name": "SFX", "send": 0, "followsTimeScale": true}, {"id": 3, "name": "Steps", "send": 2}]}"#,
        )
        .unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..1]), &[0.05]);
    world.set_time_scale(1.0).unwrap();
    frame(&mut world);

    // Its pitch, set from code, is scaled as the time is; Music follows it now too.
    world.set_time_scale(0.5).unwrap();
    world.control_audio(sounds[1], Control::Pitch(2.0, 0.0)).unwrap();
    frame(&mut world);
    near_all(&moved(&mut world, &sounds[..2]), &[0.05, 0.1]);
}

/// A video hears the game's sound while it listens, and only then: stepped, the sound is made a
/// pass at a time and nothing between, every frame of it heard and the game's tone in it, muted or
/// not - Mute Audio is what the editor plays, not what the game makes.
#[cfg(feature = "editor")]
#[test]
fn a_video_hears_the_games_sound_a_pass_at_a_time() {
    let root = project("heard");
    let mut world = world(&root);
    let clip = loaded(&mut world, "long.wav");
    let sound = world.play_audio(clip, Place::Nowhere, PlayOptions::default()).unwrap();
    until(&mut world, |world| world.sound_state(sound) == SoundState::Playing);

    let mut heard = Vec::new();
    frame(&mut world);
    assert_eq!(output(&mut world).take_heard(&mut heard), 0, "nothing before it listens");

    output(&mut world).set_stepped(true, false);
    output(&mut world).listen(true);
    frame(&mut world);
    frame(&mut world);
    assert_eq!(output(&mut world).take_heard(&mut heard), 0, "no sound made between steps");

    let made: usize = (0..40).map(|_| output(&mut world).step()).sum();
    assert_eq!(made, 40 * BUFFER_FRAMES);
    assert_eq!(output(&mut world).take_heard(&mut heard), made);
    let loudest = heard.iter().map(|frame| frame[0].abs()).fold(0.0, f32::max);
    assert!(loudest > 0.1, "the tone, as loud as {loudest}");

    world.mute_audio(true);
    frame(&mut world);
    heard.clear();
    let made: usize = (0..40).map(|_| output(&mut world).step()).sum();
    assert_eq!(output(&mut world).take_heard(&mut heard), made);
    let loudest = heard.iter().map(|frame| frame[0].abs()).fold(0.0, f32::max);
    assert!(loudest > 0.1, "muted, still heard, as loud as {loudest}");

    output(&mut world).listen(false);
    output(&mut world).step();
    assert_eq!(output(&mut world).take_heard(&mut heard), 0, "not listening");
    output(&mut world).set_stepped(false, false);
    let _ = std::fs::remove_dir_all(&root);
}

/// The editor's own output opens on the platform's, stepped from the start so nothing is heard:
/// the engine makes its sound a pass at a time, a tone played on it there in what it makes, and it
/// lets go of its stream as it goes. Nothing to test where the platform has no output.
#[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
#[test]
fn the_editors_output_makes_its_sound_when_stepped() {
    use kira::sound::static_sound::StaticSoundSettings;

    let settings = AudioManagerSettings::<output::DeviceOutput>::default();
    let Ok(mut manager) = AudioManager::<output::DeviceOutput>::new(settings) else {
        return;
    };
    manager.backend_mut().set_stepped(true, false);
    let rate = manager.backend_mut().rate();
    assert!(rate >= 8_000, "a rate of {rate}");

    let frames: Vec<kira::Frame> = (0..rate)
        .map(|at| kira::Frame::from_mono((at as f32 * 440.0 * TAU / rate as f32).sin() * 0.5))
        .collect();
    let tone = StaticSoundData {
        sample_rate: rate,
        frames: frames.into(),
        settings: StaticSoundSettings::default(),
        slice: None,
    };
    manager.play(tone).unwrap();

    let mut made = vec![0.0; BUFFER_FRAMES * 2];
    let mut loudest = 0.0f32;
    for _ in 0..20 {
        manager.backend_mut().render(&mut made);
        loudest = made.iter().fold(loudest, |most, value| most.max(value.abs()));
    }
    assert!(loudest > 0.2, "the tone, as loud as {loudest}");
    drop(manager);
}

/// What the editor's output plays while a steady video steps it: nothing until a twentieth of a
/// second is queued, then each frame in order - both channels made one for one channel, the rest of
/// six silent - silence and waiting for a twentieth again where it runs dry, and, more than a
/// quarter of a second queued, only the newest twentieth kept.
#[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
#[test]
fn the_editors_output_plays_what_the_engine_made_a_little_behind() {
    use super::output::play_ahead;

    let rate = 48_000;
    let (mut made, mut queue) = rtrb::RingBuffer::<[f32; 2]>::new(1 << 15);
    let frame = |at: usize| [at as f32, -(at as f32)];
    let mut pushed = 0;
    let mut push = |count: usize, made: &mut rtrb::Producer<[f32; 2]>| {
        for _ in 0..count {
            made.push(frame(pushed)).unwrap();
            pushed += 1;
        }
    };
    let mut primed = false;
    let mut out = vec![9.0; 128 * 2];

    push(2_000, &mut made);
    out.fill(0.0);
    play_ahead(&mut queue, &mut primed, &mut out, 2, rate);
    assert!(!primed && out.iter().all(|&value| value == 0.0), "not a twentieth yet");

    push(400, &mut made);
    play_ahead(&mut queue, &mut primed, &mut out, 2, rate);
    assert!(primed);
    assert_eq!(&out[..6], &[0.0, -0.0, 1.0, -1.0, 2.0, -2.0], "in order, from the first");

    let mut one = vec![0.0; 4];
    play_ahead(&mut queue, &mut primed, &mut one, 1, rate);
    assert_eq!(one, [0.0; 4], "both channels of 128 to 131 made one");
    let mut six = vec![9.0; 6];
    six.fill(0.0);
    play_ahead(&mut queue, &mut primed, &mut six, 6, rate);
    assert_eq!(six, [132.0, -132.0, 0.0, 0.0, 0.0, 0.0]);

    // Run dry: what there is, then silence, and a twentieth again before it plays.
    let left = queue.slots();
    let mut long = vec![0.0; (left + 10) * 2];
    play_ahead(&mut queue, &mut primed, &mut long, 2, rate);
    assert!(!primed);
    assert_eq!(long[(left - 1) * 2], (2_399) as f32);
    assert!(long[left * 2..].iter().all(|&value| value == 0.0));
    push(100, &mut made);
    out.fill(0.0);
    play_ahead(&mut queue, &mut primed, &mut out, 2, rate);
    assert!(!primed && out.iter().all(|&value| value == 0.0), "waiting to be primed again");

    // Far ahead: the newest twentieth kept, the rest let go of.
    push(20_000, &mut made);
    play_ahead(&mut queue, &mut primed, &mut out, 2, rate);
    assert!(primed);
    let newest_twentieth = pushed - rate as usize / 20;
    assert_eq!(out[0], newest_twentieth as f32);
}

/// Stepped and heard, the editor's output plays what the engine made: silence made here, nothing
/// being played, so nothing is heard, and the platform's stream takes it from the queue within a
/// fraction of a second. Nothing to test where the platform has no output.
#[cfg(all(feature = "editor", not(target_arch = "wasm32")))]
#[test]
fn the_editors_output_plays_what_the_engine_makes_when_heard() {
    let settings = AudioManagerSettings::<output::DeviceOutput>::default();
    let Ok(mut manager) = AudioManager::<output::DeviceOutput>::new(settings) else {
        return;
    };
    let backend = manager.backend_mut();
    backend.set_stepped(true, true);
    let mut made = vec![0.0; BUFFER_FRAMES * 2];
    for _ in 0..40 {
        backend.render(&mut made);
    }
    assert!(made.iter().all(|&value| value == 0.0), "silence made");
    let queued = backend.queued();
    assert!(queued >= 40 * BUFFER_FRAMES - 4_096, "{queued} frames queued");

    let deadline = std::time::Instant::now() + Duration::from_secs(3);
    while backend.queued() > 0 && std::time::Instant::now() < deadline {
        std::thread::sleep(Duration::from_millis(20));
    }
    assert_eq!(backend.queued(), 0, "the stream played what was queued");

    backend.set_stepped(true, false);
    for _ in 0..40 {
        backend.render(&mut made);
    }
    assert_eq!(backend.queued(), 0, "not heard, nothing queued");
}

/// A watched sound keeps where it is, as each frame says, waits while its clip is on its way, and
/// is let go of once it is over: what a sound played along with a video is kept in step by
/// (`crate::video`).
#[test]
fn a_watched_sound_keeps_where_it_is_until_it_is_over() {
    let requests = AudioRequests::default();
    let sound =
        requests.play(ClipRef::Path("music.ogg".into()), Place::Nowhere, PlayOptions::default());
    assert_eq!(requests.position(sound), None);
    requests.watch(sound);
    assert_eq!(requests.position(sound), Some(0.0));

    // Waiting for its clip, it is said nothing of and kept.
    requests.keep_watched(|_| None);
    assert_eq!(requests.position(sound), Some(0.0));

    requests.set(sound, SoundState::Playing);
    requests.keep_watched(|heard| (heard == sound).then_some(2.5));
    assert_eq!(requests.position(sound), Some(2.5));

    // Over: let go of.
    requests.set(sound, SoundState::Stopped);
    requests.keep_watched(|_| None);
    assert_eq!(requests.position(sound), None);
}
