//! Audio: sounds loaded and played, their settings, the mix and its buses and effects.

use super::*;

/// How a sound is played, as C# says it: see `abyss_core::audio::PlayOptions`. `#[repr(C)]`, 40
/// bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct AbyssPlayOptions {
    /// How loud, from zero to one.
    pub volume: f32,
    /// How fast and high, one as the clip is.
    pub pitch: f32,
    /// Where between the speakers, from -1, the left, to 1, the right.
    pub pan: f32,
    /// How many seconds it comes up from silence over.
    pub fade_in: f32,
    /// Played in the world, how much of a 3D sound it is, from zero to one.
    pub spatial_blend: f32,
    /// Played in the world, how near it is heard whole.
    pub min_distance: f32,
    /// Played in the world, how far it falls off to.
    pub max_distance: f32,
    /// Played in the world, how it falls off: an `abyss_core::audio::Rolloff`.
    pub rolloff: u32,
    /// Whether it loops: zero or one.
    pub looped: u32,
    /// How many seconds into its clip it starts.
    pub start: f32,
    /// The bus it plays on, by its identity: zero for Master.
    pub bus: u64,
}

/// [`abyss_audio_play`]'s `place`: a 2D sound, played nowhere.
pub const ABYSS_AUDIO_NOWHERE: u32 = 0;
/// [`abyss_audio_play`]'s `place`: at `position`.
pub const ABYSS_AUDIO_AT: u32 = 1;
/// [`abyss_audio_play`]'s `place`: on `entity`, following it.
pub const ABYSS_AUDIO_ON: u32 = 2;

/// Where a sound is played from, as `place` says it (`ABYSS_AUDIO_NOWHERE` and on): at `position`,
/// or on `entity`.
///
/// # Safety
///
/// `position` must be null or valid for reading three `f32`s, and must be for `ABYSS_AUDIO_AT`.
// Only the audio and video modules' entry points read it: a game built without both has none.
#[cfg(any(feature = "audio", feature = "video"))]
pub(crate) unsafe fn place_of(
    place: u32,
    position: *const [f32; 3],
    entity: u64,
) -> AbyssResult<abyss_core::audio::Place> {
    Ok(match place {
        ABYSS_AUDIO_NOWHERE => abyss_core::audio::Place::Nowhere,
        ABYSS_AUDIO_AT if !position.is_null() => {
            // SAFETY: the caller guarantees `position` is valid for reading three.
            abyss_core::audio::Place::at(unsafe { *position })
        }
        ABYSS_AUDIO_AT => return Err(AbyssError::NullArgument("position")),
        ABYSS_AUDIO_ON => abyss_core::audio::Place::on(entity)?,
        _ => return Err(AbyssError::InvalidAudio(format!("{place} is no place to play from"))),
    })
}

/// How a sound is played, as `options` says: as a sound plays by default where it is null.
///
/// # Safety
///
/// `options` must be null or valid for reading an [`AbyssPlayOptions`].
#[cfg(any(feature = "audio", feature = "video"))]
pub(crate) unsafe fn options_of(
    options: *const AbyssPlayOptions,
) -> AbyssResult<abyss_core::audio::PlayOptions> {
    if options.is_null() {
        return Ok(abyss_core::audio::PlayOptions::default());
    }
    // SAFETY: the caller guarantees `options` is valid for reading one.
    let given = unsafe { *options };
    Ok(abyss_core::audio::PlayOptions {
        volume: given.volume,
        pitch: given.pitch,
        pan: given.pan,
        looped: given.looped != 0,
        fade_in: given.fade_in,
        spatial_blend: given.spatial_blend,
        min_distance: given.min_distance,
        max_distance: given.max_distance,
        rolloff: abyss_core::audio::Rolloff::from_code(given.rolloff)
            .ok_or_else(|| AbyssError::InvalidAudio(format!("{} is no rolloff", given.rolloff)))?,
        start: given.start,
        bus: given.bus,
    })
}

/// [`abyss_audio_control`]'s `control`: stop, fading out over `fade` seconds.
pub const ABYSS_AUDIO_STOP: u32 = 0;
/// [`abyss_audio_control`]'s `control`: pause, fading out over `fade` seconds.
pub const ABYSS_AUDIO_PAUSE: u32 = 1;
/// [`abyss_audio_control`]'s `control`: resume, fading in over `fade` seconds.
pub const ABYSS_AUDIO_RESUME: u32 = 2;
/// [`abyss_audio_control`]'s `control`: be `value` loud, over `fade` seconds.
pub const ABYSS_AUDIO_VOLUME: u32 = 3;
/// [`abyss_audio_control`]'s `control`: be `value` fast and high, over `fade` seconds.
pub const ABYSS_AUDIO_PITCH: u32 = 4;
/// [`abyss_audio_control`]'s `control`: loop from now on for a `value` that is not zero, or end
/// where its clip does.
pub const ABYSS_AUDIO_LOOP: u32 = 5;

/// Starts loading the sound clip at `path` and writes the id it is known by to `out_clip`: an asset
/// id like any other, released with `abyss_asset_release` and asked after with
/// `abyss_asset_state`. See `abyss_core::asset::AssetRegistry::load_audio`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `out_clip` valid
/// for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_load(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_clip: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let id = handle.world.load_audio(path)?;
        // SAFETY: forwarded to the caller's obligation on `out_clip`.
        unsafe { write_out(out_clip, id, "out_clip") }
    })
}

/// Starts loading the sound in the file at `path`, a whole path anywhere, and writes a new id for
/// it to `out_clip`: a sound the editor plays that is no file of the project's, streamed from its
/// file. Released and asked after as [`abyss_audio_load`]'s. See
/// `abyss_core::asset::AssetRegistry::load_audio_file`.
///
/// # Safety
///
/// As [`abyss_audio_load`].
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_load_file(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    out_clip: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        let id = handle.world.load_audio_file(std::path::Path::new(path))?;
        // SAFETY: forwarded to the caller's obligation on `out_clip`.
        unsafe { write_out(out_clip, id, "out_clip") }
    })
}

/// Says what the project's clip at `path` is played with, as its import settings say: a clip
/// loaded already is read again with them. See
/// `abyss_core::asset::AssetRegistry::use_audio_settings`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string and `settings` valid
/// for reading an `abyss_core::audio::AudioSettings`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_use_settings(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    settings: *const abyss_core::audio::AudioSettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        if settings.is_null() {
            return Err(AbyssError::NullArgument("settings"));
        }
        // SAFETY: the caller guarantees `settings` is valid for reading one.
        let settings = unsafe { *settings };
        handle.world.use_audio_settings(path, settings)
    })
}

/// Plays the project's mix `json` says - the text of `settings/audio.json` - from the next frame,
/// what a game's code changed in it forgotten. See `abyss_core::audio::bus`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `json` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_use_mix(
    world: *mut AbyssWorldHandle,
    json: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let json = unsafe { text_arg(json, "json") }?;
        handle.world.use_audio_mix(json)
    })
}

/// Writes the identity of the bus called `name` to `out_bus`, and one to `out_found` where there is
/// one, zero where there is not.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, and `out_bus` and
/// `out_found` valid for writing a `u64` and a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_bus_named(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_bus: *mut u64,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let name = unsafe { text_arg(name, "name") }?;
        let found = handle.world.audio_bus_named(name);
        // SAFETY: forwarded to the caller's obligation on `out_bus`.
        unsafe { write_out(out_bus, found.unwrap_or(0), "out_bus") }?;
        // SAFETY: forwarded to the caller's obligation on `out_found`.
        unsafe { write_out(out_found, u32::from(found.is_some()), "out_found") }
    })
}

/// [`abyss_audio_change_bus`]'s `change`: be `value` decibels.
pub const ABYSS_BUS_VOLUME: u32 = 0;
/// [`abyss_audio_change_bus`]'s `change`: be muted for a `value` that is not zero.
pub const ABYSS_BUS_MUTE: u32 = 1;
/// [`abyss_audio_change_bus`]'s `change`: have its effects bypassed for a `value` that is not
/// zero.
pub const ABYSS_BUS_BYPASS: u32 = 2;

/// Asks the bus `bus` to change as `change` says (`ABYSS_BUS_VOLUME` or `ABYSS_BUS_MUTE`) until play
/// ends: what a game's code changes in the mix.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_change_bus(
    world: *mut AbyssWorldHandle,
    bus: u64,
    change: u32,
    value: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let change = match change {
            ABYSS_BUS_VOLUME => abyss_core::audio::bus::BusChange::Volume(value),
            ABYSS_BUS_MUTE => abyss_core::audio::bus::BusChange::Mute(value != 0.0),
            ABYSS_BUS_BYPASS => abyss_core::audio::bus::BusChange::Bypass(value != 0.0),
            _ => return Err(AbyssError::InvalidAudio(format!("{change} asks a bus nothing"))),
        };
        handle.world.change_audio_bus(bus, change);
        Ok(())
    })
}

/// [`abyss_audio_change_bus_effect`]'s `value` that ticks the effect on, for an `amount` that is
/// not zero, or off.
pub const ABYSS_EFFECT_ON: u32 = u32::MAX;

/// Asks the effect `index` of the bus `bus`, the first zero, to change until play ends: its
/// setting `value` - an `abyss_core::audio::effect::EffectValue`'s number - to `amount`, in the
/// setting's own unit, over `fade` seconds; or, for [`ABYSS_EFFECT_ON`], ticked on or off. What
/// the bus has not, or cannot change, is said in the log as the frame takes it.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_change_bus_effect(
    world: *mut AbyssWorldHandle,
    bus: u64,
    index: u32,
    value: u32,
    amount: f32,
    fade: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let index = index as usize;
        let change = if value == ABYSS_EFFECT_ON {
            abyss_core::audio::bus::BusChange::EffectOn { index, on: amount != 0.0 }
        } else {
            let value =
                abyss_core::audio::effect::EffectValue::from_number(value).ok_or_else(|| {
                    AbyssError::InvalidAudio(format!("{value} is no setting of an effect"))
                })?;
            abyss_core::audio::bus::BusChange::Effect { index, value, amount, fade }
        };
        handle.world.change_audio_bus(bus, change);
        Ok(())
    })
}

/// Writes every kind of bus effect and its settings into `out`, as JSON: see
/// `abyss_core::audio::effect::table_json`. No world; any thread.
///
/// # Safety
///
/// `out` must be valid for writing `capacity` bytes, or null with a `capacity` of zero, and
/// `out_written` for a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_effects(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        let text = abyss_core::audio::effect::table_json();
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// One bus's level, as [`abyss_audio_bus_levels`] writes it. `#[repr(C)]`, 16 bytes.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct AbyssBusLevel {
    /// The bus.
    pub bus: u64,
    /// The loudest of its left channel since its level was last asked, from zero.
    pub left: f32,
    /// The loudest of its right.
    pub right: f32,
}

/// Writes each bus's loudest sample of each channel since this was last asked, as it leaves its
/// fader, to `out_levels`, as many as `capacity` holds, and how many buses there are to
/// `out_count`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_levels` must be valid for writing `capacity` levels, and
/// `out_count` for a `u32`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_bus_levels(
    world: *mut AbyssWorldHandle,
    out_levels: *mut AbyssBusLevel,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let levels = handle.world.audio_bus_levels();
        if capacity > 0 && out_levels.is_null() {
            return Err(AbyssError::NullArgument("out_levels"));
        }
        for (at, (bus, [left, right])) in levels.iter().take(capacity as usize).enumerate() {
            // SAFETY: the caller guarantees `out_levels` holds `capacity` levels, and `at` is fewer.
            unsafe {
                out_levels.add(at).write(AbyssBusLevel { bus: *bus, left: *left, right: *right })
            };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, levels.len() as u32, "out_count") }
    })
}

/// Writes how many seconds into its clip the sound `sound` is to `out_seconds`: zero for one that
/// has not started or is over.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_seconds` must be valid for writing an `f64`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_position(
    world: *mut AbyssWorldHandle,
    sound: u64,
    out_seconds: *mut f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let seconds = handle.world.sound_position(abyss_core::audio::Sound(sound));
        // SAFETY: forwarded to the caller's obligation on `out_seconds`.
        unsafe { write_out(out_seconds, seconds, "out_seconds") }
    })
}

/// Reads the sound file `file` whole and writes what it holds to `out_shape` and its waveform,
/// `columns` wide, to `out_peaks`: for each channel in turn, the lowest and highest sample of each
/// column's share, two floats a column. `capacity` floats are what `out_peaks` holds; two channels'
/// worth, `4 x columns`, always suffices. Takes no world. See `abyss_core::audio::import::peaks`.
///
/// # Safety
///
/// `file` must be a null-terminated UTF-8 string, `out_peaks` valid for writing `capacity` floats,
/// and `out_shape` valid for writing an `AudioShape`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_peaks(
    file: *const c_char,
    columns: u32,
    out_peaks: *mut f32,
    capacity: u32,
    out_shape: *mut abyss_core::audio::import::AudioShape,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let file = unsafe { text_arg(file, "file") }?;
        if out_peaks.is_null() {
            return Err(AbyssError::NullArgument("out_peaks"));
        }
        let bytes = std::fs::read(file).map_err(|why| {
            AbyssError::InvalidAudio(format!("`{file}` could not be read: {why}"))
        })?;
        let (shape, peaks) =
            abyss_core::audio::import::peaks(&bytes, columns as usize).map_err(|why| {
                AbyssError::InvalidAudio(format!("`{file}` could not be read: {why}"))
            })?;
        if peaks.len() > capacity as usize {
            return Err(AbyssError::InvalidAudio(format!(
                "`{file}`'s waveform is {} floats, more than the {capacity} given",
                peaks.len()
            )));
        }
        // SAFETY: the caller guarantees `out_peaks` holds `capacity` floats, which `peaks` fits in.
        unsafe { std::ptr::copy_nonoverlapping(peaks.as_ptr(), out_peaks, peaks.len()) };
        // SAFETY: forwarded to the caller's obligation on `out_shape`.
        unsafe { write_out(out_shape, shape, "out_shape") }
    })
}

/// Writes the sound clip importer's version to `out_version`: a cache holding a clip imported by
/// any other imports it again. See `abyss_core::audio::import::IMPORTER_VERSION`.
///
/// # Safety
///
/// `out_version` must be valid for writing a `u32`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_importer_version(out_version: *mut u32) -> i32 {
    // SAFETY: forwarded to the caller's obligation on `out_version`.
    guard(|| unsafe {
        write_out(out_version, abyss_core::audio::import::IMPORTER_VERSION, "out_version")
    })
}

/// Imports the sound file `source` as `settings` say into the file `artifact` - Ogg Vorbis, or a
/// WAV of IMA ADPCM or 16-bit PCM - and writes what it made to `out`. Takes no world, so it may
/// be called from any thread, as many at once as there are threads. See
/// `abyss_core::audio::import`.
///
/// # Safety
///
/// `source` and `artifact` must be null-terminated UTF-8 strings, `settings` valid for reading an
/// `AudioImportSettings`, and `out` valid for writing an `ImportedAudio`.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_import(
    source: *const c_char,
    settings: *const abyss_core::audio::import::AudioImportSettings,
    artifact: *const c_char,
    out: *mut abyss_core::audio::import::ImportedAudio,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let source = unsafe { text_arg(source, "source") }?;
        // SAFETY: as above.
        let artifact = unsafe { text_arg(artifact, "artifact") }?;
        if settings.is_null() {
            return Err(AbyssError::NullArgument("settings"));
        }
        // SAFETY: the caller guarantees `settings` is valid for reading one.
        let settings = unsafe { *settings };

        let made = abyss_core::audio::import::import(
            std::path::Path::new(source),
            &settings,
            std::path::Path::new(artifact),
        )?;
        // SAFETY: forwarded to the caller's obligation on `out`.
        unsafe { write_out(out, made, "out") }
    })
}

/// Says the project's clip at `path` is read from its import at `artifact`, in place of its
/// file, or from its file again for a null or empty `artifact`; a clip loaded already is read
/// again. See `abyss_core::asset::AssetRegistry::use_imported_audio`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string, and `artifact` null
/// or one.
///
/// In every build, with or without the engine's sound: what starts every game names it as it
/// reads the project's imports (`Abyss.Core/Player.cs`), and a game with no clips calls it for none.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_use_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    artifact: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let artifact = unsafe { optional_text(artifact) }?;
        let artifact = (!artifact.is_empty()).then(|| std::path::Path::new(artifact));
        handle.world.use_imported_audio(path, artifact)
    })
}

/// Asks for the clip `clip` names to be played, and writes the sound it will be to `out_sound`:
/// nowhere, a 2D sound, at `position`, or on `entity` as `place` says (`ABYSS_AUDIO_*`), with
/// `options`, or the default ones for null. It starts once its clip has landed. See
/// `abyss_core::audio`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `position` must be null or valid for reading three `f32`s, and must
/// be for `ABYSS_AUDIO_AT`; `options` null or valid for reading an [`AbyssPlayOptions`]; and
/// `out_sound` valid for writing a `u64`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_play(
    world: *mut AbyssWorldHandle,
    clip: u64,
    place: u32,
    position: *const [f32; 3],
    entity: u64,
    options: *const AbyssPlayOptions,
    out_sound: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on `position` and `options`.
        let (place, options) =
            unsafe { (place_of(place, position, entity)?, options_of(options)?) };
        let sound = handle.world.play_audio(clip, place, options)?;
        // SAFETY: forwarded to the caller's obligation on `out_sound`.
        unsafe { write_out(out_sound, sound.0, "out_sound") }
    })
}

/// Asks the sound `sound` to stop, pause, resume, or be `value` loud or fast, as `control` says
/// (`ABYSS_AUDIO_STOP` and on), over `fade` seconds. A sound that is over is asked nothing.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_control(
    world: *mut AbyssWorldHandle,
    sound: u64,
    control: u32,
    value: f32,
    fade: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let control = match control {
            ABYSS_AUDIO_STOP => abyss_core::audio::Control::Stop(fade),
            ABYSS_AUDIO_PAUSE => abyss_core::audio::Control::Pause(fade),
            ABYSS_AUDIO_RESUME => abyss_core::audio::Control::Resume(fade),
            ABYSS_AUDIO_VOLUME => abyss_core::audio::Control::Volume(value, fade),
            ABYSS_AUDIO_PITCH => abyss_core::audio::Control::Pitch(value, fade),
            ABYSS_AUDIO_LOOP => abyss_core::audio::Control::Loop(value != 0.0),
            _ => return Err(AbyssError::InvalidAudio(format!("{control} asks a sound nothing"))),
        };
        handle.world.control_audio(abyss_core::audio::Sound(sound), control)
    })
}

/// How long a clip plays and how it is kept, as `abyss_audio_clip_info` writes it. `#[repr(C)]`, 16
/// bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct AbyssAudioClipInfo {
    /// How long it plays, in seconds, at its own pitch.
    pub duration: f64,
    /// How it is kept: an `abyss_core::audio::AudioLoadType`, or `u32::MAX` for a clip that could
    /// not be read.
    pub kept: u32,
    /// Whether it has landed: zero while it is on its way, when nothing else is written.
    pub landed: u32,
}

/// Writes how long the clip `clip` names plays and how it is kept to `out_info`, once it has
/// landed; see `abyss_core::audio::AudioClip`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_info` must be valid for writing an [`AbyssAudioClipInfo`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_clip_info(
    world: *mut AbyssWorldHandle,
    clip: u64,
    out_info: *mut AbyssAudioClipInfo,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let info = match handle.world.audio_info(clip)? {
            Some((duration, kept)) => AbyssAudioClipInfo {
                duration,
                kept: kept.map_or(u32::MAX, |kept| kept as u32),
                landed: 1,
            },
            None => AbyssAudioClipInfo::default(),
        };
        // SAFETY: forwarded to the caller's obligation on `out_info`.
        unsafe { write_out(out_info, info, "out_info") }
    })
}

/// Asks the source on `entity` to play, what it was playing stopped, and writes the sound it will be
/// to `out_sound`; see `abyss_core::audio::AudioSource`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_sound` must be valid for writing a `u64`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_play_source(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_sound: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sound = handle.world.play_source(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_sound`.
        unsafe { write_out(out_sound, sound.0, "out_sound") }
    })
}

/// Writes the sound the source on `entity` plays, or played last, to `out_sound`: zero for none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_sound` must be valid for writing a `u64`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_sound_of(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_sound: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let sound = handle.world.sound_of(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_sound`.
        unsafe { write_out(out_sound, sound.0, "out_sound") }
    })
}

/// Mutes every sound a game plays, for a `muted` that is not zero, or lifts the mute: the editor's
/// Mute Audio.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_mute(world: *mut AbyssWorldHandle, muted: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.mute_audio(muted != 0);
        Ok(())
    })
}

/// Writes whether every sound a game plays is muted to `out_muted`: one for muted, zero for not;
/// see [`abyss_audio_mute`].
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_muted` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_muted(
    world: *mut AbyssWorldHandle,
    out_muted: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let muted = u32::from(handle.world.audio_muted());
        // SAFETY: forwarded to the caller's obligation on `out_muted`.
        unsafe { write_out(out_muted, muted, "out_muted") }
    })
}

/// Writes how far along the sound `sound` is to `out_state`: an `abyss_core::audio::SoundState`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing a `u32`.
#[module("audio")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_audio_sound_state(
    world: *mut AbyssWorldHandle,
    sound: u64,
    out_state: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let state = handle.world.sound_state(abyss_core::audio::Sound(sound)) as u32;
        // SAFETY: forwarded to the caller's obligation on `out_state`.
        unsafe { write_out(out_state, state, "out_state") }
    })
}
