//! A game's data encrypted, so a player can neither read it nor change it unseen: a save, a file of
//! its own, a score it sends.
//!
//! # How
//!
//! XChaCha20-Poly1305 (RustCrypto's `chacha20poly1305`): ChaCha20 encrypts, keyed by [`KEY`] bytes
//! and a nonce of [`NONCE`] bytes drawn at random for each encryption, and Poly1305 signs what it
//! encrypted, so data changed by a byte, cut short, or decrypted with another key is refused rather
//! than read as nonsense. Its nonce is wide enough to be drawn at random every time with no two ever
//! the same, and it runs as fast with no instructions of the processor's own, as in a browser.
//!
//! # What is written
//!
//! [`FORMAT`], the nonce, the data encrypted, and the tag that signs it: [`OVERHEAD`] bytes more
//! than the data. The format byte is signed too, so data of another format is refused, never read
//! as this one; and data encrypted by this version is read by every later one (`tests.rs` holds
//! some).
//!
//! # The key
//!
//! The game's. Kept in its code, it is read by anyone who takes the game apart: it stops a player
//! opening or editing a save, not someone set on breaking it.

use chacha20poly1305::aead::{AeadInPlace, KeyInit};
use chacha20poly1305::{Tag, XChaCha20Poly1305, XNonce};

use crate::error::{AbyssError, AbyssResult};

/// How long a key is, in bytes.
pub const KEY: usize = 32;

/// How long a nonce is, in bytes.
pub const NONCE: usize = 24;

/// How long the tag that signs what is encrypted is, in bytes.
pub const TAG: usize = 16;

/// The first byte of what this version writes: its format.
pub const FORMAT: u8 = 1;

/// How many bytes data encrypted is longer than the data: its format, its nonce and its tag.
pub const OVERHEAD: usize = 1 + NONCE + TAG;

/// Encrypts `data` with `key` into `out`, which is [`OVERHEAD`] bytes longer than `data`, with a
/// nonce drawn at random.
///
/// # Errors
///
/// [`AbyssError::InvalidEncryption`] for a key not [`KEY`] bytes long, an `out` of another length,
/// or no random bytes from the platform.
pub fn encrypt(key: &[u8], data: &[u8], out: &mut [u8]) -> AbyssResult<()> {
    let mut nonce = [0; NONCE];
    fill_random(&mut nonce)?;
    encrypt_with(key, &nonce, data, out)
}

/// Encrypts `data` with `key` and `nonce` into `out`: [`encrypt`] with the nonce given.
///
/// # Errors
///
/// As [`encrypt`].
pub(crate) fn encrypt_with(
    key: &[u8],
    nonce: &[u8; NONCE],
    data: &[u8],
    out: &mut [u8],
) -> AbyssResult<()> {
    let cipher = cipher(key)?;
    if out.len() != data.len() + OVERHEAD {
        return Err(AbyssError::InvalidEncryption(format!(
            "{} bytes encrypted are {} bytes long, not {}",
            data.len(),
            data.len() + OVERHEAD,
            out.len()
        )));
    }
    let (head, rest) = out.split_at_mut(1 + NONCE);
    let (body, tag) = rest.split_at_mut(data.len());
    head[0] = FORMAT;
    head[1..].copy_from_slice(nonce);
    body.copy_from_slice(data);
    let signed = cipher
        .encrypt_in_place_detached(XNonce::from_slice(nonce), &[FORMAT], body)
        .map_err(|_| {
            AbyssError::InvalidEncryption(format!(
                "{} bytes are more than can be encrypted at once",
                data.len()
            ))
        })?;
    tag.copy_from_slice(&signed);
    Ok(())
}

/// Decrypts `encrypted`, written by [`encrypt`], with `key` into `out`, which is [`OVERHEAD`] bytes
/// shorter than `encrypted` (none for what is shorter than that): whether it could. What was changed
/// or cut short, what is of another format and what was encrypted with another key cannot, and
/// leaves `out` zeroed.
///
/// # Errors
///
/// [`AbyssError::InvalidEncryption`] for a key not [`KEY`] bytes long, or an `out` of another
/// length.
pub fn decrypt(key: &[u8], encrypted: &[u8], out: &mut [u8]) -> AbyssResult<bool> {
    let cipher = cipher(key)?;
    let length = encrypted.len().saturating_sub(OVERHEAD);
    if out.len() != length {
        return Err(AbyssError::InvalidEncryption(format!(
            "{} bytes encrypted are {length} bytes decrypted, not {}",
            encrypted.len(),
            out.len()
        )));
    }
    if encrypted.len() < OVERHEAD || encrypted[0] != FORMAT {
        out.fill(0);
        return Ok(false);
    }
    let (head, rest) = encrypted.split_at(1 + NONCE);
    let (body, tag) = rest.split_at(length);
    out.copy_from_slice(body);
    // Poly1305's tag is checked before anything is decrypted, so `out` holds what was encrypted
    // where it fails, which is cleared rather than handed back.
    let opened = cipher
        .decrypt_in_place_detached(
            XNonce::from_slice(&head[1..]),
            &[FORMAT],
            out,
            Tag::from_slice(tag),
        )
        .is_ok();
    if !opened {
        out.fill(0);
    }
    Ok(opened)
}

/// Fills `bytes` with random ones from the platform, as unguessable as it makes them: a nonce, or
/// a new key. In a browser, from the page (`crate::web::fill_random`).
///
/// # Errors
///
/// [`AbyssError::InvalidEncryption`] where the platform gives none.
pub fn fill_random(bytes: &mut [u8]) -> AbyssResult<()> {
    #[cfg(target_arch = "wasm32")]
    let filled = crate::web::fill_random(bytes).map_err(|error| error.to_string());
    #[cfg(not(target_arch = "wasm32"))]
    let filled = getrandom::fill(bytes).map_err(|error| error.to_string());
    filled.map_err(|why| {
        AbyssError::InvalidEncryption(format!("the platform gave no random bytes: {why}"))
    })
}

/// The cipher of `key`.
fn cipher(key: &[u8]) -> AbyssResult<XChaCha20Poly1305> {
    XChaCha20Poly1305::new_from_slice(key).map_err(|_| {
        AbyssError::InvalidEncryption(format!("a key is {KEY} bytes long, not {}", key.len()))
    })
}

#[cfg(test)]
mod tests;
