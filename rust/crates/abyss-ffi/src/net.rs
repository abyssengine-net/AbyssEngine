//! A game's network: serving, joining, and the two batches a frame. See `abyss_core::net`.

use super::*;

/// [`abyss_net_serve`]'s `how`: a host's own player plays on it.
pub const ABYSS_NET_HOSTS: u32 = 1;

/// [`abyss_net_serve`]'s `how`: it serves on this computer's own address alone, so only players on
/// this computer join, and a firewall asks nothing.
pub const ABYSS_NET_HERE_ONLY: u32 = 2;

/// [`abyss_net_serve`]'s `how`: it hosts through a relay too, whose code its players join by.
pub const ABYSS_NET_RELAYS: u32 = 4;

/// What the network is doing, as one record: its mode (`abyss_core::net::NetMode`), the port a
/// server listens on, this player's own number (0 for none), how many players a server has and
/// what its relay is doing for it.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default)]
pub struct AbyssNetState {
    /// `abyss_core::net::NetMode` as its number.
    pub mode: u32,
    /// The port a server listens on; 0 for a player.
    pub port: u32,
    /// This player's own number: a host's, or a player's its server took; 0 for none.
    pub player: u64,
    /// How many players a server has, a host's own among them.
    pub players: u32,
    /// What a server's relay is doing for it, `NetRelayStatus`'s number
    /// (`abyss_core::net::relay_status`); 0 for none.
    pub relay: u32,
}

/// How a connection is doing, as one record: all zero where there is no connection.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct AbyssNetStats {
    /// Seconds from a packet sent to its being answered, smoothed.
    pub round_trip: f32,
    /// The share of packets lost, 0 to 1.
    pub packet_loss: f32,
    /// Bytes sent a second, lately.
    pub sent_per_second: f32,
    /// Bytes received a second, lately.
    pub received_per_second: f32,
    /// How many times the player put right the copies it predicts, over the last second.
    pub corrections: u32,
}

/// Serves on `port` for up to `max_players`, a host's own player among them where `how` has
/// [`ABYSS_NET_HOSTS`], on this computer's own address alone where it has [`ABYSS_NET_HERE_ONLY`],
/// taking players of `protocol` alone; and only those with a connect token made with the
/// `key_length` bytes at `key`, 32 of them, where there are any. Through the relay at `relay`,
/// null-terminated UTF-8, too where it has [`ABYSS_NET_RELAYS`], and in a browser always: the
/// engine's own for null or empty. It hosts there as a game of the online project whose UUID's 16 bytes, in
/// the order it is written, are at `project`, of none for null. Whatever the network did before is stopped first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `key` must be null with `key_length` zero, or valid for that many
/// bytes; `relay` null or a valid null-terminated string; `project` null or valid for 16 bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_serve(
    world: *mut AbyssWorldHandle,
    port: u32,
    max_players: u32,
    protocol: u64,
    how: u32,
    key: *const u8,
    key_length: u32,
    relay: *const c_char,
    project: *const u8,
) -> i32 {
    guard(|| {
        let Ok(port) = u16::try_from(port) else {
            return Err(AbyssError::InvalidChoice(format!("a port is 0 to 65535, not {port}")));
        };
        // SAFETY: forwarded to the caller's obligations.
        let key = unsafe { slice_from(key, key_length, "key") }?;
        let key = match key.len() {
            0 => None,
            _ => Some(key.try_into().map_err(|_| {
                AbyssError::InvalidChoice(format!("a key is 32 bytes long, not {}", key.len()))
            })?),
        };
        // SAFETY: as above.
        let relay = unsafe { optional_text(relay) }?;
        // A page cannot listen: in a browser it serves through the relay named, whatever it asked.
        let relays = how & ABYSS_NET_RELAYS != 0 || cfg!(target_arch = "wasm32");
        let relay = relays.then_some(relay);
        // SAFETY: as above.
        let project =
            unsafe { slice_from(project, if project.is_null() { 0 } else { 16 }, "project") }?;
        let project = abyss_core::net::Project(project.try_into().unwrap_or_default());
        let mut random = [0u8; 32];
        abyss_core::encryption::fill_random(&mut random)?;
        // SAFETY: as above.
        let handle = unsafe { world_mut(world) }?;
        let mut network = handle.world.network()?;
        network.serve_here_only(how & ABYSS_NET_HERE_ONLY != 0);
        let hosts = how & ABYSS_NET_HOSTS != 0;
        network.serve(port, max_players, protocol, hosts, key, relay, project, &random)
    })
}

/// Joins the server at `address`, null-terminated UTF-8 - a machine and a port, the default port
/// where it names none - as a player of `protocol`, with the connect token of `token_length` bytes
/// at `token` where there are any. Whatever the network did before is stopped first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `address` must be a valid null-terminated string, and `token` null
/// with `token_length` zero, or valid for that many bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_join(
    world: *mut AbyssWorldHandle,
    address: *const c_char,
    protocol: u64,
    token: *const u8,
    token_length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let address = unsafe { text_arg(address, "address") }?;
        // SAFETY: as above.
        let token = unsafe { slice_from(token, token_length, "token") }?;
        let mut random = [0u8; 32];
        abyss_core::encryption::fill_random(&mut random)?;
        let token = (!token.is_empty()).then_some(token);
        handle.world.network()?.join(address, protocol, token, &random)
    })
}

/// Joins the game of `code`, null-terminated UTF-8, six letters and digits, through the relay at
/// `relay`, null-terminated UTF-8 - the engine's own for null or empty - as a player of
/// `protocol`, with the connect token of `token_length` bytes at `token` where there are any.
/// Whatever the network did before is stopped first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `code` must be a valid null-terminated string, `relay` null or one,
/// and `token` null with `token_length` zero, or valid for that many bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_join_code(
    world: *mut AbyssWorldHandle,
    code: *const c_char,
    relay: *const c_char,
    protocol: u64,
    token: *const u8,
    token_length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let code = unsafe { text_arg(code, "code") }?;
        // SAFETY: as above.
        let relay = unsafe { optional_text(relay) }?;
        // SAFETY: as above.
        let token = unsafe { slice_from(token, token_length, "token") }?;
        let token = (!token.is_empty()).then_some(token);
        let mut random = [0u8; 32];
        abyss_core::encryption::fill_random(&mut random)?;
        handle.world.network()?.join_code(code, Some(relay), protocol, token, &random)
    })
}

/// Makes a connect token for a server with the `key_length` bytes at `key`, 32 of them, letting in
/// the player whose `account` the game's backend names, carrying the `data_length` bytes at `data`
/// to the server, good until `expires` (seconds since 1970 began, UTC), into the `out_length`
/// bytes at `out`, which are `abyss_core::net::TOKEN_BYTES`. No world needed.
///
/// # Safety
///
/// `key`, `data` and `out` must each be null with its length zero, or valid for that many bytes,
/// `out` for writing; `out` must not overlap `key` or `data`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_make_token(
    key: *const u8,
    key_length: u32,
    account: u64,
    data: *const u8,
    data_length: u32,
    expires: u64,
    out: *mut u8,
    out_length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let key = unsafe { slice_from(key, key_length, "key") }?;
        // SAFETY: as above.
        let data = unsafe { slice_from(data, data_length, "data") }?;
        // SAFETY: as above.
        let out = unsafe { super::encryption::slice_out(out, out_length, "out") }?;
        if out.len() != abyss_core::net::TOKEN_BYTES {
            return Err(AbyssError::InvalidChoice(format!(
                "a token is {} bytes long, not {}",
                abyss_core::net::TOKEN_BYTES,
                out.len()
            )));
        }
        let mut random = [0u8; 32];
        abyss_core::encryption::fill_random(&mut random)?;
        let token = abyss_core::net::make_token(key, account, data, expires, &random)?;
        out.copy_from_slice(&token);
        Ok(())
    })
}

/// Stops serving or playing, telling the other side.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_stop(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.network()?.stop();
        Ok(())
    })
}

/// Lets `player` go from the server, telling it so.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_kick(world: *mut AbyssWorldHandle, player: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.network()?.kick(player);
        Ok(())
    })
}

/// Writes what the network is doing to `out_state`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_state` must be valid for writing an [`AbyssNetState`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_state(
    world: *mut AbyssWorldHandle,
    out_state: *mut AbyssNetState,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut network = handle.world.network()?;
        let state = AbyssNetState {
            mode: network.mode() as u32,
            port: u32::from(network.port()),
            player: network.player(),
            players: network.player_count(),
            relay: u32::from(network.relay()),
        };
        // SAFETY: as above.
        unsafe { write_out(out_state, state, "out_state") }
    })
}

/// Writes how a connection is doing to `out_stats`: a server's to `player`, or a player's to its
/// server, whatever `player` is; all zero where there is no such connection, as for a host's own
/// player.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_stats` must be valid for writing an [`AbyssNetStats`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_stats(
    world: *mut AbyssWorldHandle,
    player: u64,
    out_stats: *mut AbyssNetStats,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let mut network = handle.world.network()?;
        // A server corrects nothing, so its players' records say none.
        let corrections = network.corrections();
        let stats =
            network.stats(player).map_or_else(AbyssNetStats::default, |info| AbyssNetStats {
                round_trip: info.rtt as f32,
                packet_loss: info.packet_loss as f32,
                sent_per_second: info.bytes_sent_per_second as f32,
                received_per_second: info.bytes_received_per_second as f32,
                corrections,
            });
        // SAFETY: as above.
        unsafe { write_out(out_stats, stats, "out_stats") }
    })
}

/// Reads what arrived since the last frame, and writes where its batch is and how long to
/// `out_bytes` and `out_len`: valid until the next call, or until the network stops. See
/// `abyss_core::net` for the batch.
///
/// # Safety
///
/// See [`abyss_world_create`]; the out pointers must be valid for writing.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_receive(
    world: *mut AbyssWorldHandle,
    out_bytes: *mut *const u8,
    out_len: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let batch = handle.world.net_receive()?;
        let (pointer, len) = (batch.as_ptr(), batch.len() as u32);
        // SAFETY: as above.
        unsafe {
            write_out(out_bytes, pointer, "out_bytes")?;
            write_out(out_len, len, "out_len")
        }
    })
}

/// Sends the `len` bytes at `bytes`, one batch of what the game sent this frame (see
/// `abyss_core::net`), and what the connections have to say besides.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be null with `len` zero, or valid for `len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_send(
    world: *mut AbyssWorldHandle,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let batch = unsafe { slice_from(bytes, len, "bytes") }?;
        handle.world.net_send(batch)
    })
}

/// Copies the component numbered `component` of each networked entity from a server to its
/// players, under `key`, the same in every copy of the game; with a `key` of 0, no longer. The
/// `entities_len` byte offsets at `entities` are its fields naming an entity, which cross as the
/// entity. Where `prediction_only` is not 0, only the player that predicts an entity is sent it,
/// and its prediction is never checked by it. See `abyss_core::net::replication`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `entities` must be null with `entities_len` zero, or valid for
/// `entities_len` offsets.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_replicate(
    world: *mut AbyssWorldHandle,
    component: u32,
    key: u64,
    entities: *const u32,
    entities_len: u32,
    prediction_only: u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let entities = unsafe { slice_from(entities, entities_len, "entities") }?;
        handle.world.net_replicate(component, key, entities, prediction_only != 0)
    })
}

/// Makes the component numbered `component` an input, a player's controls, under `key`, the same
/// in every copy of the game; with a `key` of 0, no longer. The `entities_len` byte offsets at
/// `entities` are its fields naming an entity, which cross to the server as the entity. See
/// `abyss_core::net::inputs`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `entities` must be null with `entities_len` zero, or valid for
/// `entities_len` offsets.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_input_kind(
    world: *mut AbyssWorldHandle,
    component: u32,
    key: u64,
    entities: *const u32,
    entities_len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let entities = unsafe { slice_from(entities, entities_len, "entities") }?;
        handle.world.net_input_kind(component, key, entities)
    })
}

/// Commits fixed step `step`'s inputs, the `len` bytes at `bytes` as
/// `abyss_core::net::inputs` lays them out, into the entities this player controls: once a step,
/// after the game's input systems and before its other fixed systems.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be null with `len` zero, or valid for `len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_commit_inputs(
    world: *mut AbyssWorldHandle,
    step: u64,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let batch = unsafe { slice_from(bytes, len, "bytes") }?;
        handle.world.net_commit_inputs(step, batch)
    })
}

/// Begins fixed step `step`, before the game's input systems, and writes the steps a replay is to
/// run again to `out_first` and `out_count`: on a player with a correction due, the server's values
/// are written into the copies it predicts first. A `out_count` of zero is no replay. See
/// `abyss_core::net::prediction`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_first` and `out_count` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_step_begin(
    world: *mut AbyssWorldHandle,
    step: u64,
    out_first: *mut u64,
    out_count: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (first, count) = handle.world.net_step_begin(step)?;
        // SAFETY: as above.
        unsafe {
            write_out(out_first, first, "out_first")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// Writes the inputs step `step` was taken with into the copies a player predicts, as a replay
/// takes the step again, before its predicted systems run.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_replay_inputs(world: *mut AbyssWorldHandle, step: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_replay_inputs(step)
    })
}

/// Ends fixed step `step`, or a replay's of it, after the game's fixed systems.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_step_taken(world: *mut AbyssWorldHandle, step: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_step_taken(step)
    })
}

/// Ends a replay, after its last step, and writes where the entities to despawn are and how many
/// to `out_entities` and `out_count`: the stand-ins it did not spawn again, valid until the next
/// call. See `abyss_core::net::replication::ahead`.
///
/// # Safety
///
/// See [`abyss_world_create`]; the out pointers must be valid for writing.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_replay_end(
    world: *mut AbyssWorldHandle,
    out_entities: *mut *const u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let unspawned = handle.world.net_replay_end()?;
        let (pointer, count) = (unspawned.as_ptr(), unspawned.len() as u32);
        // SAFETY: as above.
        unsafe {
            write_out(out_entities, pointer, "out_entities")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// What a predicted system's spawn of an instance of the prefab whose identity is `low` and `high`,
/// for the player `owner`, does in this copy of the game, written to `out_what`: 0 nothing, 1 make
/// the instance and say which entity with [`abyss_net_spawn_made`], 2 make nothing new, as a replay
/// spawns again the stand-in written to `out_entity`. See `abyss_core::net::replication::ahead`.
///
/// # Safety
///
/// See [`abyss_world_create`]; the out pointers must be valid for writing.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_spawn(
    world: *mut AbyssWorldHandle,
    low: u64,
    high: u64,
    owner: u64,
    out_what: *mut u32,
    out_entity: *mut u64,
) -> i32 {
    use abyss_core::net::replication::ahead::Spawn;
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (what, entity) = match handle.world.net_spawn([low, high], owner)? {
            Spawn::Nothing => (0, 0),
            Spawn::Make => (1, 0),
            Spawn::Again(entity) => (2, entity.to_bits()),
        };
        // SAFETY: as above.
        unsafe {
            write_out(out_what, what, "out_what")?;
            write_out(out_entity, entity, "out_entity")
        }
    })
}

/// Says which entity the C# made for the last spawn [`abyss_net_spawn`] said to make: the instance's
/// top, reserved.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_spawn_made(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_spawn_made(entity)
    })
}

/// Marks `entity`, just built as an instance of the prefab whose identity is `low` and `high`, as
/// one a server copies to its players where its top is networked.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_instance_built(
    world: *mut AbyssWorldHandle,
    entity: u64,
    low: u64,
    high: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.instance_built(entity, [low, high])
    })
}

/// Says which entity a player made for the server's entity `id`, which a batch's spawn entry
/// asked for: what the server copied of it is written on it as it is built.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_bind(world: *mut AbyssWorldHandle, id: u64, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_bind(id, entity)
    })
}

/// Makes the network worse than it is, on purpose: each datagram this side sends held `delay`
/// seconds, 0 to 10, and a `loss` share of them, 0 to 1, lost; 0 and 0 for the network as it is.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_simulate(
    world: *mut AbyssWorldHandle,
    delay: f32,
    loss: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_simulate(delay, loss)
    })
}

/// Where the player `player` saw the server's entities as it set its inputs for the step last
/// begun, and writes where the answer is and how long to `out_bytes` and `out_len`: valid until the
/// next call, or until the network stops. Empty elsewhere than on a server, and for a player that
/// saw them where they are. See `abyss_core::net::rewind` for the answer.
///
/// # Safety
///
/// See [`abyss_world_create`]; the out pointers must be valid for writing.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_seen_by(
    world: *mut AbyssWorldHandle,
    player: u64,
    out_bytes: *mut *const u8,
    out_len: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let answer = handle.world.net_seen_by(player)?;
        let (pointer, len) = (answer.as_ptr(), answer.len() as u32);
        // SAFETY: as above.
        unsafe {
            write_out(out_bytes, pointer, "out_bytes")?;
            write_out(out_len, len, "out_len")
        }
    })
}

/// Has a server check where players saw its entities no further back than `seconds`, 0 to 2,
/// whether it serves now or later. See `abyss_core::net::rewind`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_rewind_limit(world: *mut AbyssWorldHandle, seconds: f32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_rewind_limit(seconds)
    })
}

/// Gives a server's `entity` to the player `owner`, as the server next sends what changed.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_own(
    world: *mut AbyssWorldHandle,
    entity: u64,
    owner: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.net_own(entity, owner)
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The records C# reads are laid out as its own are (`NetworkTests` in Abyss.Core.Tests).
    #[test]
    fn the_records_are_laid_out_as_c_sharp_reads_them() {
        assert_eq!(core::mem::size_of::<AbyssNetState>(), 24);
        assert_eq!(core::mem::offset_of!(AbyssNetState, player), 8);
        assert_eq!(core::mem::offset_of!(AbyssNetState, players), 16);
        assert_eq!(core::mem::offset_of!(AbyssNetState, relay), 20);
        assert_eq!(core::mem::size_of::<AbyssNetStats>(), 20);
        assert_eq!(core::mem::offset_of!(AbyssNetStats, received_per_second), 12);
        assert_eq!(core::mem::offset_of!(AbyssNetStats, corrections), 16);
    }
}
