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
        let mut network = handle.world.network()?;
        let batch = network.receive()?;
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
        handle.world.network()?.send(batch)
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The record C# reads is laid out as its own is (`NetworkTests` in Abyss.Core.Tests).
    #[test]
    fn the_state_is_laid_out_as_c_sharp_reads_it() {
        assert_eq!(core::mem::size_of::<AbyssNetState>(), 24);
        assert_eq!(core::mem::offset_of!(AbyssNetState, player), 8);
        assert_eq!(core::mem::offset_of!(AbyssNetState, players), 16);
    }
}
