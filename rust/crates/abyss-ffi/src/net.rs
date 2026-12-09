//! A game's network: serving, joining, and the two batches a frame. See `abyss_core::net`.

use super::*;

/// What the network is doing, as one record: its mode (`abyss_core::net::NetMode`), the port a
/// server listens on, this player's own number (0 for none) and how many players a server has.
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
    /// Nothing: the record's size a whole number of eight bytes.
    pub reserved: u32,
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
}

/// Serves on `port` for up to `max_players`, a host's own player among them where `hosts` is
/// non-zero, taking players of `protocol` alone. Whatever the network did before is stopped first.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_serve(
    world: *mut AbyssWorldHandle,
    port: u32,
    max_players: u32,
    protocol: u64,
    hosts: u32,
) -> i32 {
    guard(|| {
        let Ok(port) = u16::try_from(port) else {
            return Err(AbyssError::InvalidChoice(format!("a port is 0 to 65535, not {port}")));
        };
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.network()?.serve(port, max_players, protocol, hosts != 0)
    })
}

/// Joins the server at `address`, null-terminated UTF-8 - a machine and a port, the default port
/// where it names none - as a player of `protocol`. Whatever the network did before is stopped
/// first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `address` must be a valid null-terminated string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_net_join(
    world: *mut AbyssWorldHandle,
    address: *const c_char,
    protocol: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let address = unsafe { text_arg(address, "address") }?;
        let mut nonce = [0u8; 8];
        abyss_core::encryption::fill_random(&mut nonce)?;
        handle.world.network()?.join(address, protocol, u64::from_le_bytes(nonce))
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
            reserved: 0,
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
        let stats =
            handle.world.network()?.stats(player).map_or_else(AbyssNetStats::default, |info| {
                AbyssNetStats {
                    round_trip: info.rtt as f32,
                    packet_loss: info.packet_loss as f32,
                    sent_per_second: info.bytes_sent_per_second as f32,
                    received_per_second: info.bytes_received_per_second as f32,
                }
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
/// entity. See `abyss_core::net::replication`.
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
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let entities = unsafe { slice_from(entities, entities_len, "entities") }?;
        handle.world.net_replicate(component, key, entities)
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
        assert_eq!(core::mem::size_of::<AbyssNetStats>(), 16);
        assert_eq!(core::mem::offset_of!(AbyssNetStats, received_per_second), 12);
    }
}
