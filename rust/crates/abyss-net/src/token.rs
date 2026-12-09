//! Connect tokens: who may join a server that takes only the players its game's backend lets in.
//!
//! # How a player joins with one
//!
//! The server is given a key, which the backend has too and nobody else. The backend, having
//! signed the player in, makes a token with it ([`make_token`]) and hands it to the player, who
//! joins with it. Part of a token is sealed with the key, so only a server with the key reads it,
//! and nobody changes it unseen: the player's account, data of the backend's own, and the keys the
//! connection is sealed with ([`crate::secure`]), which the player has from the rest of the token.
//! A token is good until it expires, and for one seat: once it took one, it is spent until then,
//! though its player leaves.
//!
//! # A token
//!
//! | Bytes | What |
//! | --- | --- |
//! | 4 | [`TOKEN_FORMAT`] |
//! | 8 | when it expires, in seconds since 1970 began (UTC) |
//! | 32 | the player's key to the server |
//! | 32 | the server's key to the player |
//! | 24 | the nonce its sealed part is sealed with |
//! | [`SEALED_PART`] | its sealed part |
//!
//! Its sealed part is XChaCha20-Poly1305's with the server's key, signing the format and when it
//! expires: the account (8 bytes), the two keys again, the data's length (2) and the data, zeros
//! after it to [`MOST_TOKEN_DATA`] bytes, and the tag. Numbers are written most significant byte
//! first. A backend in another language makes one from this table with any XChaCha20-Poly1305:
//! libsodium's, for one.

use chacha20poly1305::aead::{AeadInPlace, KeyInit};
use chacha20poly1305::{Tag, XChaCha20Poly1305, XNonce};

use crate::secure::{Key, TAG, derive};

/// What a token begins with: that it is one, and its format.
pub const TOKEN_FORMAT: [u8; 4] = *b"ABT1";

/// The most bytes of the backend's own a token carries to the server.
pub const MOST_TOKEN_DATA: usize = 256;

/// How long a token's sealed part is before it is sealed.
const PART: usize = 8 + 32 + 32 + 2 + MOST_TOKEN_DATA;

/// How long a token's sealed part is, its tag with it.
pub const SEALED_PART: usize = PART + TAG;

/// How long a token's nonce is.
pub const TOKEN_NONCE: usize = 24;

/// How long a token is.
pub const TOKEN_BYTES: usize = TOKEN_FORMAT.len() + 8 + 32 + 32 + TOKEN_NONCE + SEALED_PART;

/// A token as a player holds it: what it tells the server, and the connection's keys.
#[derive(Clone)]
pub struct ConnectToken {
    pub(crate) expires: u64,
    pub(crate) to_server: Key,
    pub(crate) to_client: Key,
    pub(crate) nonce: [u8; TOKEN_NONCE],
    pub(crate) sealed: [u8; SEALED_PART],
}

impl std::fmt::Debug for ConnectToken {
    /// Its keys left out: written in a log, a token is not to be one anybody could use.
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        f.debug_struct("ConnectToken").field("expires", &self.expires).finish_non_exhaustive()
    }
}

impl ConnectToken {
    /// The token `bytes` are; nothing for bytes of another length or format. Whether it is good -
    /// made with the server's key, unexpired, unspent - only the server knows.
    #[must_use]
    pub fn read(bytes: &[u8]) -> Option<Self> {
        if bytes.len() != TOKEN_BYTES || !bytes.starts_with(&TOKEN_FORMAT) {
            return None;
        }
        let mut at = TOKEN_FORMAT.len();
        let mut take = |count: usize| {
            let taken = &bytes[at..at + count];
            at += count;
            taken
        };
        Some(Self {
            expires: u64::from_be_bytes(take(8).try_into().ok()?),
            to_server: take(32).try_into().ok()?,
            to_client: take(32).try_into().ok()?,
            nonce: take(TOKEN_NONCE).try_into().ok()?,
            sealed: take(SEALED_PART).try_into().ok()?,
        })
    }

    /// When it expires, in seconds since 1970 began (UTC).
    #[must_use]
    pub fn expires(&self) -> u64 {
        self.expires
    }
}

/// A token for the player whose `account` the backend names, carrying `data` of its own to the
/// server, good until `expires` (seconds since 1970 began, UTC), for a server with `key`; the
/// connection's keys and the nonce drawn from `random`, 32 bytes the caller drew at random for
/// this token alone. Nothing for more than [`MOST_TOKEN_DATA`] bytes of data.
#[must_use]
pub fn make_token(
    key: &Key,
    account: u64,
    data: &[u8],
    expires: u64,
    random: &[u8; 32],
) -> Option<Vec<u8>> {
    if data.len() > MOST_TOKEN_DATA {
        return None;
    }
    let drawn: [u8; 64 + TOKEN_NONCE] = derive("abyss-net 1 connect token", &[random]);
    let (keys, nonce) = drawn.split_at(64);

    let mut part = [0u8; PART];
    part[..8].copy_from_slice(&account.to_be_bytes());
    part[8..72].copy_from_slice(keys);
    part[72..74].copy_from_slice(&(data.len() as u16).to_be_bytes());
    part[74..74 + data.len()].copy_from_slice(data);
    let tag = XChaCha20Poly1305::new(chacha20poly1305::Key::from_slice(key))
        .encrypt_in_place_detached(XNonce::from_slice(nonce), &signed(expires), &mut part)
        .ok()?;

    let mut token = Vec::with_capacity(TOKEN_BYTES);
    token.extend_from_slice(&TOKEN_FORMAT);
    token.extend_from_slice(&expires.to_be_bytes());
    token.extend_from_slice(keys);
    token.extend_from_slice(nonce);
    token.extend_from_slice(&part);
    token.extend_from_slice(&tag);
    Some(token)
}

/// What a token's sealed part signs besides itself.
fn signed(expires: u64) -> [u8; 12] {
    let mut signed = [0u8; 12];
    signed[..4].copy_from_slice(&TOKEN_FORMAT);
    signed[4..].copy_from_slice(&expires.to_be_bytes());
    signed
}

/// What a server read of a token: who the player is, and the connection's keys.
pub(crate) struct Admitted {
    pub account: u64,
    pub to_server: Key,
    pub to_client: Key,
    pub data: Vec<u8>,
    /// The tag of its sealed part: the token, to the server that remembers it spent.
    pub tag: [u8; TAG],
}

/// What a token that expires at `expires`, its sealed part `sealed` with `nonce`, tells a server
/// with `key`; nothing where it was made with another key, or changed.
pub(crate) fn admit(key: &Key, expires: u64, nonce: &[u8], sealed: &[u8]) -> Option<Admitted> {
    if nonce.len() != TOKEN_NONCE || sealed.len() != SEALED_PART {
        return None;
    }
    let (sealed, tag) = sealed.split_at(PART);
    let mut part = [0u8; PART];
    part.copy_from_slice(sealed);
    XChaCha20Poly1305::new(chacha20poly1305::Key::from_slice(key))
        .decrypt_in_place_detached(
            XNonce::from_slice(nonce),
            &signed(expires),
            &mut part,
            Tag::from_slice(tag),
        )
        .ok()?;

    let length = usize::from(u16::from_be_bytes([part[72], part[73]]));
    if length > MOST_TOKEN_DATA {
        return None;
    }
    Some(Admitted {
        account: u64::from_be_bytes(part[..8].try_into().ok()?),
        to_server: part[8..40].try_into().ok()?,
        to_client: part[40..72].try_into().ok()?,
        data: part[74..74 + length].to_vec(),
        tag: tag.try_into().ok()?,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A token made with a key is read by a server with it, as the backend made it; with another
    /// key, changed by a byte, or with another expiry, it is not.
    #[test]
    fn a_token_is_read_with_its_key_alone() {
        let key = [9; 32];
        let bytes = make_token(&key, 42, b"blue team", 1_900_000_000, &[1; 32]).unwrap();
        assert_eq!(bytes.len(), TOKEN_BYTES);
        let token = ConnectToken::read(&bytes).unwrap();
        assert_eq!(token.expires(), 1_900_000_000);

        let admitted = admit(&key, token.expires, &token.nonce, &token.sealed).unwrap();
        assert_eq!((admitted.account, &admitted.data[..]), (42, &b"blue team"[..]));
        assert_eq!((admitted.to_server, admitted.to_client), (token.to_server, token.to_client));

        assert!(admit(&[8; 32], token.expires, &token.nonce, &token.sealed).is_none());
        assert!(admit(&key, token.expires + 1, &token.nonce, &token.sealed).is_none());
        let mut changed = token.sealed;
        changed[0] ^= 1;
        assert!(admit(&key, token.expires, &token.nonce, &changed).is_none());
    }

    /// Two tokens made with other random bytes share no key; data past the most is refused; bytes
    /// of another length or format are no token.
    #[test]
    fn tokens_differ_and_are_checked() {
        let one = ConnectToken::read(&make_token(&[9; 32], 1, &[], 1, &[1; 32]).unwrap()).unwrap();
        let two = ConnectToken::read(&make_token(&[9; 32], 1, &[], 1, &[2; 32]).unwrap()).unwrap();
        assert_ne!(one.to_server, two.to_server);
        assert_ne!(one.nonce, two.nonce);

        assert!(make_token(&[9; 32], 1, &[0; MOST_TOKEN_DATA], 1, &[1; 32]).is_some());
        assert!(make_token(&[9; 32], 1, &[0; MOST_TOKEN_DATA + 1], 1, &[1; 32]).is_none());
        let bytes = make_token(&[9; 32], 1, &[], 1, &[1; 32]).unwrap();
        assert!(ConnectToken::read(&bytes[1..]).is_none());
        let mut other = bytes.clone();
        other[0] = b'X';
        assert!(ConnectToken::read(&other).is_none());
        assert_eq!(format!("{one:?}"), "ConnectToken { expires: 1, .. }");
    }
}
