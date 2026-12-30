//! Input: text, keys and dropped files; the game's actions, their maps and overrides; the cursor;
//! and input put in by the editor.

use super::*;

/// Reports everything typed for the game since the last call: nothing in an editor while its
/// Game panel does not have the keyboard; see `abyss_core::world::AbyssWorld::read_text`.
/// [`abyss_input_text_window`] is what an editor's own fields are typed into.
///
/// On success `out_characters` points at `out_count` Unicode scalar values owned by the world and
/// valid until the next call or the world's destruction.
///
/// This is not the snapshot and does not overlap it. A shortcut asks [`abyss_input_read`] whether
/// Control and S are down; a text field asks this what was typed. Neither can answer the other's
/// question; see `abyss_core::input::TextStream` for why typing needs an order and what is left
/// out of it on purpose.
///
/// Every character is reported exactly once: the stream keeps a position rather than a buffer, so
/// a second call in a frame returns nothing rather than everything twice.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_text(
    world: *mut AbyssWorldHandle,
    out_characters: *mut *const u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let typed = handle.world.read_text();
        let (pointer, count) = (typed.as_ptr(), typed.len() as u32);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_characters, pointer, "out_characters")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// Points `out_events` at every key that went down or came up for the game since the last call, in
/// order: none in an editor while its Game panel does not have the keyboard.
/// [`abyss_input_keys_window`] is what an editor's shortcuts read.
///
/// The memory is the world's and stays valid until the next call or until the world is destroyed.
/// **Not the snapshot**: [`abyss_input_read`] says which keys moved during a frame, and this says
/// in what order - which a shortcut needs; see `abyss_core::input::KeyStream`.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_keys(
    world: *mut AbyssWorldHandle,
    out_events: *mut *const abyss_core::input::KeyEvent,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let events = handle.world.read_keys();
        let (pointer, count) = (events.as_ptr(), events.len() as u32);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_events, pointer, "out_events")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// [`abyss_input_text`], of everything typed into the primary window, whoever it is for: what an
/// editor's own fields read, with a position of its own.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_text_window(
    world: *mut AbyssWorldHandle,
    out_characters: *mut *const u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let typed = handle.world.read_window_text();
        let (pointer, count) = (typed.as_ptr(), typed.len() as u32);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_characters, pointer, "out_characters")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// [`abyss_input_keys`], of every key in the primary window, whoever it is for: what an editor's
/// shortcuts read, with a position of its own.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_keys_window(
    world: *mut AbyssWorldHandle,
    out_events: *mut *const abyss_core::input::KeyEvent,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let events = handle.world.read_window_keys();
        let (pointer, count) = (events.as_ptr(), events.len() as u32);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_events, pointer, "out_events")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// Points `out_drops` at every file dragged over a window or dropped on it since the last call, in
/// order, and `out_paths` at the UTF-8 their paths are in.
///
/// Each entry's path is `path_len` bytes of `out_paths` from `path_start`; a cancel has none. Both
/// blocks are the world's and stay valid until the next call or until the world is destroyed. See
/// `abyss_core::input::FileDropStream` for what the platform says of a drag and what it does not.
///
/// # Safety
///
/// See [`abyss_world_create`]; every out pointer must be valid for writing its type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_file_drops(
    world: *mut AbyssWorldHandle,
    out_drops: *mut *const abyss_core::input::FileDrop,
    out_count: *mut u32,
    out_paths: *mut *const u8,
    out_paths_len: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (drops, paths) = handle.world.read_file_drops();

        // Both fit: the stream refuses a path that would take the block past `u32::MAX`.
        let (drop_pointer, count) = (drops.as_ptr(), drops.len() as u32);
        let (path_pointer, length) = (paths.as_ptr(), paths.len() as u32);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_drops, drop_pointer, "out_drops")?;
            write_out(out_count, count, "out_count")?;
            write_out(out_paths, path_pointer, "out_paths")?;
            write_out(out_paths_len, length, "out_paths_len")
        }
    })
}

/// Writes the keyboard and mouse state, as the game has them, into `out_state`: in an editor,
/// nothing of them while its Game panel does not have them, the cursor in the game's picture; see
/// `abyss_core::input::capture_for_game`. [`abyss_input_read_window`] is the window's own.
///
/// One crossing for every question a frame will ask: the snapshot is a `#[repr(C)]` struct of
/// bitsets and floats that C# mirrors and reads as ordinary fields. See `abyss_core::input`.
///
/// Everything is zero on a world with no window, which is the truth rather than an error.
///
/// With `in_step` non-zero, as a fixed step reads it: what went down and up, and how far the mouse
/// moved, since the step before began; see `abyss_core::input::capture_for_step`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing an
/// [`abyss_core::input::InputState`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_read(
    world: *mut AbyssWorldHandle,
    in_step: u32,
    out_state: *mut abyss_core::input::InputState,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if out_state.is_null() {
            return Err(AbyssError::NullArgument("out_state"));
        }

        let state = handle.world.input(in_step != 0);

        // SAFETY: forwarded to the caller's obligation on `out_state`, checked non-null above.
        unsafe { out_state.write(state) };
        Ok(())
    })
}

/// Begins a fixed step no engine's clock takes - a test's, a world's with no frame loop - for what
/// [`abyss_input_read`] and [`abyss_input_action_states`] read in it: what went down and up since
/// the step before began; see `abyss_core::input::begin_step`. Bevy's fixed clock begins its own.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_begin_step(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.begin_input_step();
        Ok(())
    })
}

/// [`abyss_input_read`], of the primary window's keyboard and mouse, whoever they are for: what an
/// editor drawing its own interface reads.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing an
/// [`abyss_core::input::InputState`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_read_window(
    world: *mut AbyssWorldHandle,
    out_state: *mut abyss_core::input::InputState,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if out_state.is_null() {
            return Err(AbyssError::NullArgument("out_state"));
        }

        let state = handle.world.window_input();

        // SAFETY: forwarded to the caller's obligation on `out_state`, checked non-null above.
        unsafe { out_state.write(state) };
        Ok(())
    })
}

/// Reports the shape of `abyss_core::input::actions::ActionState` and how many gamepad buttons and
/// axes there are, so a caller can check its mirror; needs no world.
///
/// # Safety
///
/// Each out pointer must be null or valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_action_layout(
    out_size: *mut u32,
    out_pad_buttons: *mut u32,
    out_pad_axes: *mut u32,
) -> i32 {
    use abyss_core::input::actions::{ActionState, PAD_AXIS_COUNT, PAD_BUTTON_COUNT};
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_size, size_of::<ActionState>() as u32, "out_size")?;
            write_out(out_pad_buttons, PAD_BUTTON_COUNT as u32, "out_pad_buttons")?;
            write_out(out_pad_axes, PAD_AXIS_COUNT as u32, "out_pad_axes")
        }
    })
}

/// Uses the game's input actions `json` says - the text of `settings/input.json` - from the next
/// frame, and writes how many actions there are into `out_count`. With `keep` zero every player
/// starts again; otherwise each keeps its maps and what it holds, as a game playing in an editor
/// whose actions are changed does. See `abyss_core::input::actions`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `json` must be a null-terminated UTF-8 string and `out_count` null
/// or valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_use_actions(
    world: *mut AbyssWorldHandle,
    json: *const c_char,
    keep: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let json = unsafe { text_arg(json, "json") }?;
        let count = if keep == 0 {
            handle.world.use_input_actions(json)?
        } else {
            handle.world.change_input_actions(json)?
        };
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count, "out_count") }
    })
}

/// Copies `player`'s actions this frame into `out_states`, as many as `capacity` holds, in the
/// order the actions are written - every map's one after another's - writes how many there are
/// into `out_count`, and the device the player last used into `out_device`. One crossing for every
/// action a frame asks about. With `in_step` non-zero, as a fixed step reads them: pressed and
/// released since the step before began; see
/// `abyss_core::input::actions::InputActions::step_states`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_states` must be valid for writing `capacity` states, or null
/// with `capacity` zero, `out_count` valid for writing a `u32`, and `out_device` null or valid
/// for writing an `abyss_core::input::actions::DeviceState`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_action_states(
    world: *mut AbyssWorldHandle,
    player: u32,
    in_step: u32,
    out_states: *mut abyss_core::input::actions::ActionState,
    capacity: u32,
    out_count: *mut u32,
    out_device: *mut abyss_core::input::actions::DeviceState,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let actions = handle.world.input_actions()?;
        let device = actions.device(player);
        if !out_device.is_null() {
            // SAFETY: the caller guarantees a non-null `out_device` is valid for a write.
            unsafe { out_device.write(device) };
        }
        let states =
            if in_step != 0 { actions.step_states(player)? } else { actions.states(player)? };
        let copied = states.len().min(capacity as usize);
        if copied > 0 {
            if out_states.is_null() {
                return Err(AbyssError::NullArgument("out_states"));
            }
            // SAFETY: the caller guarantees `out_states` holds `capacity` states, and `copied` is
            // no more; the world's states are not the caller's memory, so the two cannot overlap.
            unsafe { core::ptr::copy_nonoverlapping(states.as_ptr(), out_states, copied) };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, states.len() as u32, "out_count") }
    })
}

/// Writes where the mouse's cursor is over the game's picture for `player`, in the game's logical
/// pixels, to `out_at`, and 1 to `out_on` where it is over it, 0 where it is not; see
/// `abyss_core::input::actions::InputActions::pointer`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_at` must be valid for writing two `f32`s, and `out_on` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_pointer(
    world: *mut AbyssWorldHandle,
    player: u32,
    out_at: *mut [f32; 2],
    out_on: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let at = handle.world.input_actions()?.pointer(player);
        // SAFETY: the caller guarantees both are valid for a write.
        unsafe {
            write_out(out_at, at.map_or([0.0; 2], |at| [at.x, at.y]), "out_at")?;
            write_out(out_on, u32::from(at.is_some()), "out_on")
        }
    })
}

/// Copies the fingers on the game's picture this frame, and those that lifted, into `out_touches`,
/// `capacity` of them at most, and writes how many there are to `out_count`: in a fixed step
/// (`in_step` not zero) as it reads them; see `abyss_core::input::touch`. A count above
/// `capacity` asks again with room for them all.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_touches` must be valid for writing `capacity` touches, or
/// null for none, and `out_count` a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_touches(
    world: *mut AbyssWorldHandle,
    in_step: u32,
    out_touches: *mut abyss_core::input::touch::TouchReading,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let touches = handle.world.touches(in_step != 0)?;
        let copied = touches.len().min(capacity as usize);
        if copied > 0 {
            if out_touches.is_null() {
                return Err(AbyssError::NullArgument("out_touches"));
            }
            // SAFETY: the caller guarantees `out_touches` holds `capacity` touches, and `copied`
            // is no more; the world's are not the caller's memory, so the two cannot overlap.
            unsafe { core::ptr::copy_nonoverlapping(touches.as_ptr(), out_touches, copied) };
        }
        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, touches.len() as u32, "out_count") }
    })
}

/// Shakes `player`'s gamepads at `strong` and `weak`, zero to one, for `seconds` of real time;
/// see `abyss_core::world::AbyssWorld::rumble`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_rumble(
    world: *mut AbyssWorldHandle,
    player: u32,
    strong: f32,
    weak: f32,
    seconds: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.rumble(player, strong, weak, seconds)
    })
}

/// Stops `player`'s gamepads shaking.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_stop_rumble(world: *mut AbyssWorldHandle, player: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.stop_rumble(player)
    })
}

/// Writes whether `player` has the map numbered `map`, in the order the maps are written, on.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_enabled` must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_map_enabled(
    world: *mut AbyssWorldHandle,
    player: u32,
    map: u32,
    out_enabled: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let enabled = handle.world.input_actions()?.map_enabled(player, map)?;
        // SAFETY: forwarded to the caller's obligation on `out_enabled`.
        unsafe { write_out(out_enabled, u32::from(enabled), "out_enabled") }
    })
}

/// Switches the map numbered `map` on (`enabled` not zero) or off for `player` from the next
/// frame; switched off, its actions read zero, and one held comes up.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_set_map_enabled(
    world: *mut AbyssWorldHandle,
    player: u32,
    map: u32,
    enabled: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.input_actions()?.set_map_enabled(player, map, enabled != 0)
    })
}

/// Puts `player`'s own bindings in place of the game's from the next frame, as `json` says them;
/// see `abyss_core::input::actions::InputActions::set_overrides`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `json` must be a null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_set_overrides(
    world: *mut AbyssWorldHandle,
    player: u32,
    json: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let json = unsafe { text_arg(json, "json") }?;
        handle.world.input_actions()?.set_overrides(player, json)
    })
}

/// Says what of the devices the game has - the keyboard and mouse, gamepads - whether the engine
/// puts the game's cursor on the primary window itself (`cursor`), and, with `has_picture` not
/// zero, where the game's picture is: `window` (zero for the primary), the rectangle `x`, `y`,
/// `width`, `height` of it in its logical pixels, and the size of the game it shows,
/// `game_width` by `game_height`, which a cursor over it is measured in - the picture's own where
/// either is not above zero, and another where the game is drawn at a size of its own and scaled to
/// fit. See `abyss_core::input::actions::InputGate`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "a rectangle and what goes with it, as numbers")]
pub unsafe extern "C" fn abyss_input_set_gate(
    world: *mut AbyssWorldHandle,
    keyboard_mouse: u32,
    pads: u32,
    cursor: u32,
    has_picture: u32,
    window: u64,
    x: f32,
    y: f32,
    width: f32,
    height: f32,
    game_width: f32,
    game_height: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let picture =
            (has_picture != 0).then_some((window, [x, y, width, height, game_width, game_height]));
        handle.world.set_input_gate(keyboard_mouse != 0, pads != 0, cursor != 0, picture)
    })
}

/// Starts listening for the next key, mouse button of those `mouse` has the bits of
/// (`abyss_core::input::mouse_button`), gamepad button or stick pushed past halfway (`on` not
/// zero), forgetting what was heard before, or stops.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_listen(
    world: *mut AbyssWorldHandle,
    on: u32,
    mouse: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.input_actions()?.listen(on != 0, mouse);
        Ok(())
    })
}

/// Writes what has been heard since listening began: `out_kind` zero for nothing yet, one for a
/// key (`out_number` its number), two for a mouse button (its bit), three for a gamepad button
/// (its number) and four for a stick's direction (the axis's number, `out_sign` one or negative
/// one).
///
/// # Safety
///
/// See [`abyss_world_create`]; every out pointer must be valid for writing its type.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_listened(
    world: *mut AbyssWorldHandle,
    out_kind: *mut u32,
    out_number: *mut u32,
    out_sign: *mut i32,
) -> i32 {
    use abyss_core::input::actions::Listened;
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (kind, number, sign) = match handle.world.input_actions()?.listened() {
            None => (0, 0, 0),
            Some(Listened::Key(key)) => (1, key as u32, 0),
            Some(Listened::Mouse(bit)) => (2, bit, 0),
            Some(Listened::Button(button)) => (3, button as u32, 0),
            Some(Listened::Axis(axis, sign)) => (4, axis as u32, sign),
        };
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_kind, kind, "out_kind")?;
            write_out(out_number, number, "out_number")?;
            write_out(out_sign, sign, "out_sign")
        }
    })
}

/// Says what the game asks of the cursor: held where it is (`locked` not zero) and hidden.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_set_cursor(
    world: *mut AbyssWorldHandle,
    locked: u32,
    hidden: u32,
) -> i32 {
    use abyss_core::input::actions::GameCursor;
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let cursor = GameCursor { locked: locked != 0, hidden: hidden != 0 };
        handle.world.input_actions()?.set_cursor(cursor);
        Ok(())
    })
}

/// Writes what the game asks of the cursor.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_cursor(
    world: *mut AbyssWorldHandle,
    out_locked: *mut u32,
    out_hidden: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let cursor = handle.world.input_actions()?.cursor();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_locked, u32::from(cursor.locked), "out_locked")?;
            write_out(out_hidden, u32::from(cursor.hidden), "out_hidden")
        }
    })
}

/// Writes the key numbered `key` going down (`down` not zero) or up, as a keyboard would: Bevy
/// reads it on the next frame. For a test of a game's input.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_key(
    world: *mut AbyssWorldHandle,
    key: u32,
    down: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_key(key, down != 0)
    })
}

/// Writes a finger, `finger` its number, coming down (`phase` 0), moving (1), lifting (2) or
/// taken by the system (3) at `x` and `y` in the primary window's logical pixels; see
/// `abyss_core::world::AbyssWorld::inject_touch`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_touch(
    world: *mut AbyssWorldHandle,
    finger: u64,
    phase: u32,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_touch(finger, phase, x, y)
    })
}

/// Writes a mouse button, by its bit in `abyss_core::input::mouse_button`, going down or up.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_mouse_button(
    world: *mut AbyssWorldHandle,
    button: u32,
    down: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_mouse_button(button, down != 0)
    })
}

/// Writes the mouse moving by `x` and `y`, down positive as the screen's pixels are.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_mouse_motion(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_mouse_motion(x, y)
    })
}

/// Writes the mouse's wheel turning by `x` and `y` lines.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_scroll(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_scroll(x, y)
    })
}

/// Plays the key numbered `key` going down (`down` not zero) or up into the game alone: read as
/// the next frame begins, whatever has the keyboard, and by nothing else in the world; see
/// `abyss_core::input::PlayedInput`. What an editor plays for an AI agent.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_play_key(
    world: *mut AbyssWorldHandle,
    key: u32,
    down: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.play_key(key, down != 0)
    })
}

/// Plays a mouse button, by its bit in `abyss_core::input::mouse_button`, going down or up into
/// the game alone.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_play_mouse_button(
    world: *mut AbyssWorldHandle,
    button: u32,
    down: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.play_mouse_button(button, down != 0)
    })
}

/// Plays the mouse moving by `x` and `y` pixels into the game alone, down positive.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_play_mouse_motion(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.play_mouse_motion(x, y)
    })
}

/// Plays the wheel turning by `x` and `y` lines into the game alone.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_play_scroll(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.play_scroll(x, y)
    })
}

/// Lets go of every key and mouse button played into the game.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_play_let_go(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.let_go_of_played()
    })
}

/// Connects a gamepad that is not there, a pad from the next frame made by `vendor` - its maker's
/// number as USB numbers them, zero for none - and writes its entity's bits into `out_pad`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_pad` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_pad(
    world: *mut AbyssWorldHandle,
    vendor: u32,
    out_pad: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let vendor = u16::try_from(vendor).ok().filter(|vendor| *vendor != 0);
        let pad = handle.world.inject_pad(vendor)?;
        // SAFETY: forwarded to the caller's obligation on `out_pad`.
        unsafe { write_out(out_pad, pad, "out_pad") }
    })
}

/// Disconnects the gamepad `pad`, as one unplugged would be.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_pad_gone(
    world: *mut AbyssWorldHandle,
    pad: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_pad_gone(pad)
    })
}

/// Writes the gamepad `pad`'s button numbered `button` at `value`, zero to one.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_pad_button(
    world: *mut AbyssWorldHandle,
    pad: u64,
    button: u32,
    value: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_pad_button(pad, button, value)
    })
}

/// Writes the gamepad `pad`'s axis numbered `axis` at `value`, negative one to one.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_input_inject_pad_axis(
    world: *mut AbyssWorldHandle,
    pad: u64,
    axis: u32,
    value: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.inject_pad_axis(pad, axis, value)
    })
}
